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

	public async Task<GameActionResult> GachaInfo()
	{
		GachaInfoResponse response = new GachaInfoResponse();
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

	public async Task<GameActionResult> GachaBuy(GachaBuyRequest request, string uid)
	{
		return request.Id switch
		{
			100 => ResultUtil.CreateResult(await GachaBuyCostume(1, uid)), 
			101 => ResultUtil.CreateResult(await GachaBuyCostume(10, uid)), 
			200 => ResultUtil.CreateResult(await GachaBuyEquipment(1, uid)), 
			201 => ResultUtil.CreateResult(await GachaBuyEquipment(10, uid)), 
			_ => ResultUtil.CreateResult(await GachaBuyCostume(1, uid)), 
		};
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
			if (await _db.Queryable<CharInfoDao>().SingleAsync((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.Uid == userId && x.UniqueCharId == costumeDatas[i].UseUniqueCharId)) == null)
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
				charInfoDao.InvenIndex = await _db.Insertable<CharInfoDao>(newCharInfo).ExecuteReturnIdentityAsync();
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
				CostumeInfoDao newCostumeInfo = await _db.Queryable<CostumeInfoDao>().SingleAsync((Expression<Func<CostumeInfoDao, bool>>)((CostumeInfoDao x) => x.Uid == userId && x.Id == costumeDatas[i].Id));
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
		BuyGacha(uid, count);
		GachaBuyResponse gachaBuyResponse = new GachaBuyResponse();
		gachaBuyResponse.GetPoint = count;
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
		BuyGacha(uid, count);
		RewardDBInfoBundle rewardDBInfoBundle = new RewardDBInfoBundle();
		rewardDBInfoBundle.EquipInfo.AddRange((IEnumerable<EquipDBInfo>)equipDbInfos);
		rewardDBInfoBundle.ViewItemInfo.AddRange((IEnumerable<ItemDBInfo>)viewItemDbInfos);
		GachaBuyResponse gachaBuyResponse = new GachaBuyResponse();
		gachaBuyResponse.GetPoint = count;
		string text2 = "[{\"applySortId\":-1,\"count\":1,\"fixedId\":1},{\"applySortId\":-1,\"count\":90,\"fixedId\":1,\"type\":1},{\"applySortId\":-1,\"fixedId\":1,\"type\":2},{\"applySortId\":-1,\"fixedId\":1,\"type\":3}]";
		gachaBuyResponse.GachaFixedInfo.AddRange((IEnumerable<GachaFixedDBInfo>)JsonConvert.DeserializeObject<RepeatedField<GachaFixedDBInfo>>(text2));
		gachaBuyResponse.RewardInfoBundle = rewardDBInfoBundle;
		return gachaBuyResponse;
	}

	private void BuyGacha(string uid, int count)
	{
		UserInfoDao userInfoDao = _db.Queryable<UserInfoDao>().Single((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == long.Parse(uid)));
		int num = 200 * count;
		userInfoDao.FreeJewelry -= num;
		if (userInfoDao.FreeJewelry < 0)
		{
			userInfoDao.Jewelry += userInfoDao.FreeJewelry;
			userInfoDao.FreeJewelry = 0L;
		}
		_db.Updateable<UserInfoDao>(userInfoDao).ExecuteCommand();
	}
}
