using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using AutoMapper;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices.Game;
using Google.Protobuf.Collections;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameGachaService : IGameGachaService
{
	private readonly ILogger<GameGachaService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameGachaService(ISqlSugarClient db, ILogger<GameGachaService> logger, IMapper mapper)
	{
		_mapper = mapper;
		_db = db;
		_logger = logger;
	}

	public async Task<GameActionResult> GachaInfo(string uid)
	{
		GachaInfoResponse response = new GachaInfoResponse();
		long userId = long.Parse(uid);
		foreach (GachaUserDao u in _db.Queryable<GachaUserDao>().Where(x => x.Uid == userId).ToList())
		{
			bool today = u.DayKey == TodayKey();
			response.GachaUserInfo.Add(new GachaUserDBInfo
			{
				GroupId = u.GroupId,
				Point = u.Point,
				TotalBuyCount = u.TotalBuyCount,
				OneFreePickCount = today ? u.OneFree : 0,
				OneCashPickCount = today ? u.OneCash : 0,
				TenFreePickCount = today ? u.TenFree : 0,
				TenCashPickCount = today ? u.TenCash : 0
			});
		}
		HashSet<int> gachaIds = GachaDesignManager.LoadGachaIds();
		List<GachaDesignManager.GachaGroup> groups = GachaDesignManager.LoadGroups();
		Dictionary<int, GachaScheduleConfigDao> scheduleByGroup = (from x in await _db.Queryable<GachaScheduleConfigDao>().ToListAsync()
			group x by x.GachaGroupRowId).ToDictionary((IGrouping<int, GachaScheduleConfigDao> x) => x.Key, (IGrouping<int, GachaScheduleConfigDao> x) => x.OrderByDescending((GachaScheduleConfigDao v) => v.UpdatedAt).First());
		long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		long num = now + 31536000000L;
		List<GachaDesignManager.GachaGroup> list = (from x in groups
			where x.RowId > 0 && (x.Type == 1 || x.Type == 2) && x.SortId > 0 && !string.IsNullOrWhiteSpace(x.BannerImage) && (gachaIds.Contains(x.OneTimeGachaId) || gachaIds.Contains(x.TenTimeGachaId)) && (x.ScheduleType == 0 || (scheduleByGroup.TryGetValue(x.RowId, out var value) && value.Enabled == 1 && value.StartTime <= now && now < value.EndTime))
			group x by x.RowId into x
			select x.First()).ToList();
		_logger.LogInformation("GachaInfo: designGroups={DesignGroups}, validGroups={ValidGroups}, skipped={Skipped}", groups.Count, list.Count, groups.Count - list.Count);
		foreach (GachaDesignManager.GachaGroup item in list)
		{
			response.ScheduleInfo.Add(new GachaScheduleDBInfo
			{
				GroupId = item.RowId,
				StartTime = ((item.ScheduleType == 0) ? 0 : now),
				EndTime = ((item.ScheduleType == 0) ? 0 : num)
			});
			if (item.PickUpItemId != 0)
			{
				response.GachaSelectionInfo.Add(new GachaSelectionDBInfo
				{
					GroupId = item.RowId,
					ItemId = item.PickUpItemId
				});
			}
		}
		foreach (GachaFixedTable item2 in DesignDbHelper.LoadFromCommon<GachaFixedTable>("GachaFixedTable", GachaFixedTable.Parser))
		{
			response.GachaFixedInfo.Add(new GachaFixedDBInfo
			{
				FixedId = item2.Id,
				Type = 0,
				Count = item2.G5CostumeFixedCount,
				ApplySortId = -1
			});
		}
		HashSet<int> shownGroups = list.Select((GachaDesignManager.GachaGroup x) => x.RowId).ToHashSet();
		HashSet<int> stepUpGroups = new HashSet<int>();
		foreach (GachaStepUpTable item3 in DesignDbHelper.LoadFromCommon<GachaStepUpTable>("GachaStepUpTable", GachaStepUpTable.Parser))
		{
			// Only announce step-up schedules for gacha groups that exist and are shown; the client
			// looks each one up in GachaGroupTable and crashes on a missing id (e.g. group 1).
			if (!shownGroups.Contains(item3.GroupId) || !stepUpGroups.Add(item3.GroupId))
			{
				continue;
			}
			response.StepUpScheduleInfo.Add(new GachaStepUpScheduleDBInfo
			{
				GroupId = item3.GroupId
			});
		}
		return await Task.FromResult(ResultUtil.CreateResult(response));
	}

	private static int TodayKey()
	{
		DateTime n = DateTime.UtcNow;
		return n.Year * 10000 + n.Month * 100 + n.Day;
	}

	public async Task<GameActionResult> GachaBuy(GachaBuyRequest request, string uid)
	{
		GachaBuyResponse res = await Pull(request, uid);
		return res == null ? ResultUtil.CreateErrorResult(-1) : ResultUtil.CreateResult(res);
	}

	// Botón "todas las gratis" del menú de gacha: el juego la usa solo para las tiradas gratuitas diarias.
	public async Task<GameActionResult> GachaMultiBuy(GachaMultiBuyRequest request, string uid)
	{
		GachaMultiBuyResponse res = new GachaMultiBuyResponse();
		foreach (int id in request.Id)
		{
			GachaBuyResponse r = await Pull(new GachaBuyRequest { Id = id, BuyType = 0 }, uid);
			if (r == null) continue;
			GachaMultiBuyResult one = new GachaMultiBuyResult { Id = id, RewardInfoBundle = r.RewardInfoBundle, GetPoint = r.GetPoint };
			one.GachaFixedInfo.AddRange(r.GachaFixedInfo);
			res.Results.Add(one);
		}
		return res.Results.Count == 0 ? ResultUtil.CreateErrorResult(-1) : ResultUtil.CreateResult(res);
	}

	// Una compra de gacha: cantidad, tipo y precio salen de GachaTable y GachaGroupTable. null = no se puede pagar.
	private async Task<GachaBuyResponse> Pull(GachaBuyRequest request, string uid)
	{
		long userId = long.Parse(uid);
		GachaTable gacha = TableReward.T("GachaTable", GachaTable.Parser).FirstOrDefault(x => x.Id == request.Id);
		if (gacha == null || gacha.GachaCount <= 0) return null;
		List<GachaGroupTable> groups = TableReward.T("GachaGroupTable", GachaGroupTable.Parser);
		GachaGroupTable group = groups.FirstOrDefault(x => x.OneTimeGachaId == gacha.Id || x.TenTimeGachaId == gacha.Id);
		if (group == null)
		{
			int stepGroup = TableReward.T("GachaStepUpTable", GachaStepUpTable.Parser).FirstOrDefault(x => x.GachaId == gacha.Id)?.GachaGroupId ?? 0;
			group = groups.FirstOrDefault(x => x.Id == stepGroup);
		}
		bool ten = group != null && group.TenTimeGachaId == gacha.Id;
		GachaUserDao state = null;
		if (group != null)
		{
			state = _db.Queryable<GachaUserDao>().First(x => x.Uid == userId && x.GroupId == group.Id)
				?? new GachaUserDao { Uid = userId, GroupId = group.Id };
			if (state.DayKey != TodayKey())
			{
				state.DayKey = TodayKey();
				state.OneFree = state.OneCash = state.TenFree = state.TenCash = 0;
			}
		}
		if (!Pay(userId, request, gacha, state, ten))
		{
			_logger.LogWarning("GachaBuy: uid={Uid} cannot pay gacha={Id} buyType={BuyType}", uid, gacha.Id, request.BuyType);
			return null;
		}
		GachaBuyResponse res = group?.GachaType == 2 ? await GachaBuyEquipment(gacha.GachaCount, uid) : await GachaBuyCostume(gacha.GachaCount, uid);
		res.GetPoint = (group?.PointCount ?? 0) * gacha.GachaCount;
		if (state != null)
		{
			state.Point += res.GetPoint;
			if (request.BuyType == 1 || request.BuyType == 3) state.TotalBuyCount++;
			if (state.Index == 0) _db.Insertable(state).ExecuteCommand();
			else _db.Updateable(state).ExecuteCommand();
		}
		MissionTracker.Count(_db, userId, 9, gacha.GachaCount);
		return res;
	}

	// Cobra lo mismo que el juego descuenta en pantalla (Define_GachaBuyType: 0 gratis, 1 normal, 2 oferta diaria de
	// pago, 3 ticket de contenido). Cada ticket vale una tirada y el resto se paga a PriceCount / GachaCount.
	private bool Pay(long uid, GachaBuyRequest request, GachaTable gacha, GachaUserDao state, bool ten)
	{
		bool noPrice = gacha.PriceType == 0 && gacha.GachaTicketId.All(x => x == 0);
		if (request.BuyType == 0)
		{
			if (noPrice) return true;
			if (state == null || (ten ? state.TenFree : state.OneFree) >= gacha.FreeCountDay) return false;
			if (ten) state.TenFree++; else state.OneFree++;
			return true;
		}
		if (request.BuyType == 2)
		{
			if (state == null || (ten ? state.TenCash : state.OneCash) >= gacha.DailyPayGachaCount) return false;
			if (!InventoryOps.Spend(_db, uid, 2, 0, gacha.DailyPayGachaPriceCount).Ok) return false;
			if (ten) state.TenCash++; else state.OneCash++;
			return true;
		}
		var tickets = request.UseGachaTicketInfo.Where(x => x.Count > 0).GroupBy(x => (x.Type, x.Id)).Select(g => (g.Key.Type, g.Key.Id, Count: g.Sum(x => (long)x.Count))).ToList();
		if (tickets.Any(t => t.Id == 0 || !gacha.GachaTicketId.Contains(t.Id))) return false;
		long used = tickets.Sum(t => t.Count);
		if (used > gacha.GachaCount) return false;
		long price = 0;
		if (used < gacha.GachaCount)
		{
			if (gacha.PriceType == 0) { if (!noPrice) return false; }
			else price = used == 0 ? gacha.PriceCount : gacha.PriceCount / gacha.GachaCount * (gacha.GachaCount - used);
		}
		if (tickets.Any(t => InventoryOps.GetBalance(_db, uid, t.Type, t.Id) < t.Count)) return false;
		if (!InventoryOps.Spend(_db, uid, gacha.PriceType, gacha.PriceId, price).Ok) return false;
		foreach (var t in tickets) InventoryOps.Spend(_db, uid, t.Type, t.Id, t.Count);
		return true;
	}

	private async Task<GachaBuyResponse> GachaBuyCostume(int count, string uid)
	{
		long userId = long.Parse(uid);
		List<CostumeTable> costumeDatas = CostumeManager.GetCostumeList(count);
		List<CharDBInfo> charDbInfos = new List<CharDBInfo>();
		List<CostumeDBInfo> costumeDbInfos = new List<CostumeDBInfo>();
		List<ItemDBInfo> viewItemDbInfos = new List<ItemDBInfo>();
		List<ItemDBInfo> itemDbInfos = new List<ItemDBInfo>();
		List<ItemAutoUpgradeInfo> itemAutoUpgradeInfos = new List<ItemAutoUpgradeInfo>();
		List<ItemAutoExchangeInfo> itemAutoExchangeInfos = new List<ItemAutoExchangeInfo>();
		int i = 0;
		while (true)
		{
			if (i >= costumeDatas.Count)
			{
				break;
			}
			if (await _db.Queryable<CharInfoDao>().FirstAsync((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.Uid == userId && x.UniqueCharId == costumeDatas[i].UseUniqueCharId)) == null)
			{
				CostumeTable baseCostume = CostumeManager.GetCostume(costumeDatas[i].Id);
				CostumeInfoDao newCostumeInfo = new CostumeInfoDao
				{
					Uid = userId,
					Id = costumeDatas[i].Id
				};
				CostumeInfoDao costumeInfoDao = newCostumeInfo;
				costumeInfoDao.InvenIndex = await _db.Insertable<CostumeInfoDao>(newCostumeInfo).ExecuteReturnIdentityAsync();
				CharTable baseCharData = CharManager.GetBaseCharData(costumeDatas[i].UseUniqueCharId);
				CharInfoDao newCharInfo = new CharInfoDao
				{
					InvenIndex = 0L,
					Uid = userId,
					Id = baseCharData.Id,
					Hp = (long)Math.Round(baseCharData.HealthValue),
					Level = 1,
					SolidarityReward = 1,
					TalentLevel = 1,
					ExpiryTime = -32400000L,
					UseCostume = newCostumeInfo.InvenIndex,
					ConnectPotentialCostume = baseCostume.SkillGroupId,
					UniqueCharId = baseCharData.UniqueCharId
				};
				CharInfoDao charInfoDao = newCharInfo;
				charInfoDao.InvenIndex = await _db.Insertable<CharInfoDao>(newCharInfo).ExecuteReturnIdentityAsync(); CharHp.Fill(_db, charInfoDao);
				newCostumeInfo.UseChar = newCharInfo.InvenIndex;
				await _db.Updateable<CostumeInfoDao>(newCostumeInfo).ExecuteCommandAsync();
				CostumeDBInfo costumeDBInfo = ((IMapperBase)_mapper).Map<CostumeDBInfo>((object)newCostumeInfo);
				costumeDBInfo.SortId = i;
				costumeDbInfos.Add(costumeDBInfo);
				charDbInfos.Add(((IMapperBase)_mapper).Map<CharDBInfo>((object)newCharInfo));
				viewItemDbInfos.Add(new ItemDBInfo
				{
					Id = newCostumeInfo.Id,
					Type = 11,
					Count = 1
				});
				viewItemDbInfos.Add(new ItemDBInfo
				{
					Id = newCharInfo.Id,
					Type = 6,
					Count = 1
				});
			}
			else
			{
				CostumeInfoDao newCostumeInfo = await _db.Queryable<CostumeInfoDao>().FirstAsync((Expression<Func<CostumeInfoDao, bool>>)((CostumeInfoDao x) => x.Uid == userId && x.Id == costumeDatas[i].Id));
				if (newCostumeInfo == null)
				{
					CostumeInfoDao costumeInfoDao = new CostumeInfoDao
					{
						Uid = userId,
						Id = costumeDatas[i].Id
					};
					CostumeInfoDao costumeInfoDao2 = costumeInfoDao;
					costumeInfoDao2.InvenIndex = await _db.Insertable<CostumeInfoDao>(costumeInfoDao).ExecuteReturnIdentityAsync();
					CostumeDBInfo costumeDBInfo2 = ((IMapperBase)_mapper).Map<CostumeDBInfo>((object)costumeInfoDao);
					costumeDBInfo2.SortId = i;
					costumeDbInfos.Add(costumeDBInfo2);
					viewItemDbInfos.Add(new ItemDBInfo
					{
						Id = costumeInfoDao.Id,
						Type = 11,
						Count = 1
					});
				}
				else if (newCostumeInfo.Level < costumeDatas[i].MaxLevel)
				{
					newCostumeInfo.Level++;
					await _db.Updateable<CostumeInfoDao>(newCostumeInfo).ExecuteCommandAsync();
					itemAutoUpgradeInfos.Add(new ItemAutoUpgradeInfo
					{
						InvenIndex = newCostumeInfo.InvenIndex,
						ItemType = 11,
						ItemId = newCostumeInfo.Id,
						BeforeLevel = newCostumeInfo.Level - 1,
						AfterLevel = newCostumeInfo.Level,
						SortId = i
					});
					viewItemDbInfos.Add(new ItemDBInfo
					{
						Id = newCostumeInfo.Id,
						Type = 11,
						Count = 1
					});
				}
				else if (newCostumeInfo.Level == costumeDatas[i].MaxLevel)
				{
					ItemDBInfo itemDBInfo = new ItemDBInfo
					{
						Type = 20,
						Count = 1
					};
					viewItemDbInfos.Add(itemDBInfo);
					itemDBInfo.SortId = i;
					itemDbInfos.Add(itemDBInfo);
					ItemAutoExchangeInfo item = new ItemAutoExchangeInfo
					{
						OriginalItemType = 11,
						OriginalItemId = newCostumeInfo.Id,
						OriginalItemCount = 1,
						ExchangeItemType = itemDBInfo.Type,
						ExchangeItemCount = itemDBInfo.Count,
						SortId = i
					};
					itemAutoExchangeInfos.Add(item);
				}
			}
			i++;
		}
		RewardDBInfoBundle rewardDBInfoBundle = new RewardDBInfoBundle();
		rewardDBInfoBundle.ItemInfo.AddRange((IEnumerable<ItemDBInfo>)itemDbInfos);
		rewardDBInfoBundle.ViewItemInfo.AddRange((IEnumerable<ItemDBInfo>)viewItemDbInfos);
		rewardDBInfoBundle.CharInfo.AddRange((IEnumerable<CharDBInfo>)charDbInfos);
		rewardDBInfoBundle.CostumeInfo.AddRange((IEnumerable<CostumeDBInfo>)costumeDbInfos);
		rewardDBInfoBundle.ItemAutoUpgradeInfo.AddRange((IEnumerable<ItemAutoUpgradeInfo>)itemAutoUpgradeInfos);
		rewardDBInfoBundle.ItemAutoExchangeInfo.AddRange((IEnumerable<ItemAutoExchangeInfo>)itemAutoExchangeInfos);
		GachaBuyResponse gachaBuyResponse = new GachaBuyResponse();
		string text = "[{\"fixedId\":1,\"count\":6,\"applySortId\":-1},{\"fixedId\":1,\"type\":1,\"count\":0,\"applySortId\":-1},{\"fixedId\":1,\"type\":2,\"count\":1,\"applySortId\":-1},{\"fixedId\":1,\"type\":3,\"count\":5,\"applySortId\":-1}]";
		gachaBuyResponse.GachaFixedInfo.AddRange((IEnumerable<GachaFixedDBInfo>)JsonConvert.DeserializeObject<RepeatedField<GachaFixedDBInfo>>(text));
		gachaBuyResponse.RewardInfoBundle = rewardDBInfoBundle;
		return gachaBuyResponse;
	}

	private async Task<GachaBuyResponse> GachaBuyEquipment(int count, string uid)
	{
		long userId = long.Parse(uid);
		List<EquipmentTable> randomEquipmentData = EquipmentManager.GetEquipmentRandomList(count);
		List<EquipDBInfo> equipDbInfos = new List<EquipDBInfo>();
		List<ItemDBInfo> viewItemDbInfos = new List<ItemDBInfo>();
		for (int i = 0; i < randomEquipmentData.Count; i++)
		{
			EquipBaseInfo equipBaseInfo = new EquipBaseInfo();
			EquipInfoDao equipInfoDao = new EquipInfoDao
			{
				Uid = userId,
				Id = randomEquipmentData[i].Id,
				Rank = "[0, 0, 0]",
				SlotType = randomEquipmentData[i].SlotType
			};
			equipBaseInfo.Id = equipInfoDao.Id;
			equipBaseInfo.Rank.AddRange((IEnumerable<int>)new int[3]);
			RepeatedField<EquipOptionInfo> val = new RepeatedField<EquipOptionInfo>();
			foreach (int item in randomEquipmentData[i].MainOptionGroupId)
			{
				EquipmentOptionTable randomEquipmentOptions = EquipmentManager.GetRandomEquipmentOptions(item);
				EquipOptionInfo equipOptionInfo = new EquipOptionInfo
				{
					GroupId = randomEquipmentOptions.GroupId,
					Id = randomEquipmentOptions.Id
				};
				val.Add(equipOptionInfo);
			}
			equipBaseInfo.MainOption.AddRange((IEnumerable<EquipOptionInfo>)val);
			equipInfoDao.MainOption = JsonConvert.SerializeObject((object)val);
			foreach (int item2 in randomEquipmentData[i].PrivateUniqueOptionGroupId)
			{
				EquipmentOptionTable randomEquipmentOptions2 = EquipmentManager.GetRandomEquipmentOptions(item2);
				EquipOptionInfo privateOption = new EquipOptionInfo
				{
					GroupId = randomEquipmentOptions2.GroupId,
					Id = randomEquipmentOptions2.Id
				};
				equipBaseInfo.PrivateOption = privateOption;
			}
			string text = JsonConvert.SerializeObject((object)equipBaseInfo.PrivateOption);
			if (text != "null")
			{
				equipInfoDao.PrivateOption = text;
			}
			int num = await _db.Insertable<EquipInfoDao>(equipInfoDao).ExecuteReturnIdentityAsync();
			equipDbInfos.Add(new EquipDBInfo
			{
				InvenIndex = num,
				BaseInfo = equipBaseInfo,
				SortId = i
			});
			viewItemDbInfos.Add(new ItemDBInfo
			{
				Type = 10,
				Count = 1,
				Id = equipInfoDao.Id
			});
		}
		RewardDBInfoBundle rewardDBInfoBundle = new RewardDBInfoBundle();
		rewardDBInfoBundle.EquipInfo.AddRange((IEnumerable<EquipDBInfo>)equipDbInfos);
		rewardDBInfoBundle.ViewItemInfo.AddRange((IEnumerable<ItemDBInfo>)viewItemDbInfos);
		GachaBuyResponse gachaBuyResponse = new GachaBuyResponse();
		string text2 = "[{\"applySortId\":-1,\"count\":1,\"fixedId\":1},{\"applySortId\":-1,\"count\":90,\"fixedId\":1,\"type\":1},{\"applySortId\":-1,\"fixedId\":1,\"type\":2},{\"applySortId\":-1,\"fixedId\":1,\"type\":3}]";
		gachaBuyResponse.GachaFixedInfo.AddRange((IEnumerable<GachaFixedDBInfo>)JsonConvert.DeserializeObject<RepeatedField<GachaFixedDBInfo>>(text2));
		gachaBuyResponse.RewardInfoBundle = rewardDBInfoBundle;
		return gachaBuyResponse;
	}
}
