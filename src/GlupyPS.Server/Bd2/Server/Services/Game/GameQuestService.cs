using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using AutoMapper;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Enums;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using Google.Protobuf.Collections;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameQuestService : IGameQuestService
{
	private readonly ILogger<GameQuestService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	private readonly IActionService _actionService;

	private static readonly Dictionary<int, int[]> TempCharId = new Dictionary<int, int[]>
	{
		{
			2,
			new int[1] { 10030 }
		},
		{
			3,
			new int[2] { 10160, 10040 }
		},
		{
			4,
			new int[2] { 10050, 10060 }
		},
		{
			5,
			new int[2] { 10100, 10080 }
		},
		{
			6,
			new int[2] { 16040, 10070 }
		},
		{
			7,
			new int[1] { 10110 }
		},
		{
			8,
			new int[1] { 10120 }
		}
	};

	public GameQuestService(ILogger<GameQuestService> logger, ISqlSugarClient db, IMapper mapper, IActionService actionService)
	{
		_mapper = mapper;
		_db = db;
		_logger = logger;
		_actionService = actionService;
	}

	public async Task<GameActionResult> QuestUpdate(QuestUpdateRequest req, string uid)
	{
		await Task.Yield();
		_logger.LogInformation("QuestUpdate {}", req);
		return ResultUtil.CreateResult(new QuestUpdateResponse
		{
			UpdateQuestId = req.QuestId
		});
	}

	public async Task<GameActionResult> QuestClear(QuestClearRequest req, string uid)
	{
		_logger.LogInformation("QuestClear {}", req);
		QuestTable1 questTable = QuestManager.GetQuestTable(req.PackId, req.QuestId);
		QuestInfoDao questInfoDao = await _db.Queryable<QuestInfoDao>().FirstAsync((Expression<Func<QuestInfoDao, bool>>)((QuestInfoDao x) => x.Uid == long.Parse(uid) && x.PackId == req.PackId));
		if (questInfoDao != null && !string.IsNullOrEmpty(questInfoDao.QuestClear))
		{
			List<int> list = JsonConvert.DeserializeObject<List<int>>(questInfoDao.QuestClear) ?? new List<int>();
			if (list.Contains(req.QuestId))
			{
				_logger.LogWarning("QuestClear: duplicate clear ignored, uid={Uid}, packId={PackId}, questId={QuestId}", uid, req.PackId, req.QuestId);
				return ResultUtil.CreateErrorResult(1);
			}
		}
		if (questTable == null)
		{
			_logger.LogWarning("QuestClear: unknown quest, uid={Uid}, packId={PackId}, questId={QuestId}", uid, req.PackId, req.QuestId);
			return ResultUtil.CreateErrorResult(-1);
		}
		if (questInfoDao == null)
		{
			List<int> list2 = new List<int>();
			list2.Add(req.QuestId);
			questInfoDao = new QuestInfoDao
			{
				Uid = long.Parse(uid),
				PackId = req.PackId,
				QuestId = questTable.NextQuestId,
				QuestClear = JsonConvert.SerializeObject((object)list2)
			};
			await _db.Insertable<QuestInfoDao>(questInfoDao).ExecuteCommandAsync();
		}
		else
		{
			List<int> list3 = JsonConvert.DeserializeObject<List<int>>(questInfoDao.QuestClear);
			list3.Add(req.QuestId);
			questInfoDao.PackId = req.PackId;
			// Una secundaria no quita la misión principal en curso.
			if (questTable.Type == 0 || questInfoDao.IsPackComplete == 1) questInfoDao.QuestId = questTable.NextQuestId;
			questInfoDao.QuestClear = JsonConvert.SerializeObject((object)list3);
			await _db.Updateable<QuestInfoDao>(questInfoDao).ExecuteCommandAsync();
		}
		RewardDBInfoBundle rewardDbInfoBundle = GetRewardDbInfoBundle(questTable, uid);
		if (req.QuestId == 1 && TempCharId.ContainsKey(req.PackId))
		{
			int[] array = TempCharId[req.PackId];
			int[] array2 = array;
			foreach (int id in array2)
			{
				CharInfoDao charInfoDao = new CharInfoDao
				{
					Uid = long.Parse(uid),
					Id = id,
					Hp = 9999L,
					Level = 20,
					TalentLevel = 1,
					SolidarityReward = 1,
					ExpiryTime = -32400000L,
					UniqueCharId = id
				};
				CharInfoDao charInfoDao2 = charInfoDao;
				charInfoDao2.InvenIndex = await _db.Insertable<CharInfoDao>(charInfoDao).ExecuteReturnBigIdentityAsync();
				CharHp.Fill(_db, charInfoDao);
				rewardDbInfoBundle.CharInfo.Add(((IMapperBase)_mapper).Map<CharDBInfo>((object)charInfoDao));
				rewardDbInfoBundle.ViewItemInfo.Add(new ItemDBInfo
				{
					Id = id,
					Type = 6
				});
			}
		}
		QuestClearResponse questClearResponse = new QuestClearResponse
		{
			RewardInfoBundle = rewardDbInfoBundle,
			ClearQuestId = req.QuestId
		};
		if (questTable.NextQuestId != 0)
		{
			questClearResponse.QuestInfo = new QuestDBInfo
			{
				Id = questTable.NextQuestId
			};
		}
		else if (questTable.Type != 0)
		{
			// Final de una cadena secundaria: el capítulo ya estaba terminado (o sigue su misión principal).
			questClearResponse.QuestInfo = new QuestDBInfo();
		}
		else
		{
			questInfoDao.IsPackComplete = 1;
			await _db.Updateable<QuestInfoDao>(questInfoDao).ExecuteCommandAsync();
			int next = PackManager.Get(req.PackId)?.NextPackId ?? 0;
			if (next != 0)
			{
				PackProgress.Open(_db, long.Parse(uid), next, rewardDbInfoBundle);
				questClearResponse.PackInfo.Add(new PackDBInfo
				{
					Id = next
				});
				questClearResponse.QuestInfo = new QuestDBInfo
				{
					Id = 1
				};
			}
			else
			{
				questClearResponse.QuestInfo = new QuestDBInfo();
			}
		}
		foreach (DeckInfoDao item in await _db.Queryable<DeckInfoDao>().Where((Expression<Func<DeckInfoDao, bool>>)((DeckInfoDao it) => it.Uid == long.Parse(uid))).ToListAsync())
		{
			questClearResponse.DeckInfo.Add(((IMapperBase)_mapper).Map<DeckDBInfo>((object)item));
		}
		return ResultUtil.CreateResult(questClearResponse);
	}

	public async Task FastCompletePack(long uid, int packId)
	{
		QuestInfoDao questInfoDao = await _db.Queryable<QuestInfoDao>().FirstAsync((Expression<Func<QuestInfoDao, bool>>)((QuestInfoDao x) => x.Uid == uid && x.PackId == packId));
		if (questInfoDao == null)
		{
			return;
		}
		List<int> list = new List<int>();
		int questId = 1;
		for (int num = 0; num < 99; num++)
		{
			QuestTable1 questTable = QuestManager.GetQuestTable(packId, questId);
			if (questTable == null)
			{
				break;
			}
			list.Add(questTable.Id);
			if (questTable.NextQuestId == 0)
			{
				break;
			}
			questId = questTable.NextQuestId;
		}
		questInfoDao.QuestClear = JsonConvert.SerializeObject((object)list.Distinct().ToList());
		questInfoDao.IsPackComplete = 1;
		await _db.Updateable<QuestInfoDao>(questInfoDao).ExecuteCommandAsync();
		int next = PackManager.Get(packId)?.NextPackId ?? 0;
		if (next != 0) PackProgress.Open(_db, uid, next);
		if (packId == 1)
		{
			await EnsureContentTicket(uid, Define_ContentOpenType.ContentUnlockGacha, 1);
		}
	}

	private async Task EnsureContentTicket(long uid, Define_ContentOpenType type, int id)
	{
		ContentOpenTable open = DesignDbHelper.LoadFromCommon<ContentOpenTable>("ContentOpenTable", ContentOpenTable.Parser).FirstOrDefault((ContentOpenTable x) => x.GroupId == (int)type && x.Id == id);
		bool flag = open == null || open.TicketId == 0;
		bool flag2 = flag;
		if (!flag2)
		{
			flag2 = await _db.Queryable<ItemInfoDao>().AnyAsync((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.Uid == uid && x.Id == open.TicketId));
		}
		if (!flag2)
		{
			await _db.Insertable<ItemSpecialInfoDao>(new ItemSpecialInfoDao
			{
				Uid = uid,
				Id = open.TicketId,
				Type = 19,
				Count = 1,
				ExpiryTime = 0L
			}).ExecuteCommandAsync();
			_logger.LogInformation("FastCompletePack: added content ticket {TicketId} for {ContentType} {ContentId}", open.TicketId, type, id);
		}
	}

	private RewardDBInfoBundle GetRewardDbInfoBundle(QuestTable1 questTable, string uid)
	{
		long userId = long.Parse(uid);
		RewardDBInfoBundle rewardDBInfoBundle = new RewardDBInfoBundle();
		List<CharDBInfo> list = new List<CharDBInfo>();
		List<CostumeDBInfo> list2 = new List<CostumeDBInfo>();
		List<ItemDBInfo> list3 = new List<ItemDBInfo>();
		List<ItemDBInfo> list4 = new List<ItemDBInfo>();
		List<EquipDBInfo> list5 = new List<EquipDBInfo>();
		List<ItemAutoUpgradeInfo> list6 = new List<ItemAutoUpgradeInfo>();
		List<ItemAutoExchangeInfo> list7 = new List<ItemAutoExchangeInfo>();
		int num = Math.Min(questTable.RewardId.Count, Math.Min(questTable.RewardType.Count, questTable.RewardCount.Count));
		for (int i = 0; i < num; i++)
		{
			bool flag;
			switch ((ItemType)questTable.RewardType[i])
			{
			case ItemType.Equip:
			{
				EquipmentTable equipmentById = EquipmentManager.GetEquipmentById(questTable.RewardId[i]);
				EquipBaseInfo equipBaseInfo = new EquipBaseInfo();
				EquipInfoDao equipInfoDao = new EquipInfoDao
				{
					Uid = userId,
					Id = questTable.RewardId[i],
					Rank = "[0, 0, 0]",
					SlotType = equipmentById.SlotType
				};
				equipBaseInfo.Id = equipInfoDao.Id;
				equipBaseInfo.Rank.AddRange((IEnumerable<int>)new int[3]);
				RepeatedField<EquipOptionInfo> val = new RepeatedField<EquipOptionInfo>();
				foreach (int item4 in equipmentById.MainOptionGroupId)
				{
					EquipmentOptionTable randomEquipmentOptions = EquipmentManager.GetRandomEquipmentOptions(item4);
					EquipOptionInfo equipOptionInfo = new EquipOptionInfo
					{
						GroupId = randomEquipmentOptions.GroupId,
						Id = randomEquipmentOptions.Id
					};
					val.Add(equipOptionInfo);
				}
				equipBaseInfo.MainOption.AddRange((IEnumerable<EquipOptionInfo>)val);
				equipInfoDao.MainOption = JsonConvert.SerializeObject((object)val);
				foreach (int item5 in equipmentById.PrivateUniqueOptionGroupId)
				{
					EquipmentOptionTable randomEquipmentOptions2 = EquipmentManager.GetRandomEquipmentOptions(item5);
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
				int num2 = _db.Insertable<EquipInfoDao>(equipInfoDao).ExecuteReturnIdentity();
				list5.Add(new EquipDBInfo
				{
					InvenIndex = num2,
					BaseInfo = equipBaseInfo,
					SortId = i
				});
				list3.Add(new ItemDBInfo
				{
					Type = 10,
					Count = 1,
					Id = equipInfoDao.Id
				});
				continue;
			}
			case ItemType.Costume:
			{
				CostumeTable costumeTable = CostumeManager.GetCostume(questTable.RewardId[i]);
				if (_db.Queryable<CharInfoDao>().First((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.Uid == userId && x.UniqueCharId == costumeTable.UseUniqueCharId)) == null)
				{
					CostumeInfoDao costumeInfoDao = new CostumeInfoDao
					{
						Uid = userId,
						Id = costumeTable.Id
					};
					costumeInfoDao.InvenIndex = _db.Insertable<CostumeInfoDao>(costumeInfoDao).ExecuteReturnIdentity();
					CharTable baseCharData = CharManager.GetBaseCharData(costumeTable.UseUniqueCharId);
					CharInfoDao charInfoDao = new CharInfoDao
					{
						InvenIndex = 0L,
						Uid = userId,
						Id = baseCharData.Id,
						Hp = (long)Math.Round(baseCharData.HealthValue),
						Level = 1,
						SolidarityReward = 1,
						TalentLevel = 1,
						ExpiryTime = -32400000L,
						UseCostume = costumeInfoDao.InvenIndex,
						ConnectPotentialCostume = costumeTable.SkillGroupId,
						UniqueCharId = baseCharData.UniqueCharId
					};
					charInfoDao.InvenIndex = _db.Insertable<CharInfoDao>(charInfoDao).ExecuteReturnIdentity(); CharHp.Fill(_db, charInfoDao);
					costumeInfoDao.UseChar = charInfoDao.InvenIndex;
					_db.Updateable<CostumeInfoDao>(costumeInfoDao).ExecuteCommand();
					CostumeDBInfo item = ((IMapperBase)_mapper).Map<CostumeDBInfo>((object)costumeInfoDao);
					list2.Add(item);
					list.Add(((IMapperBase)_mapper).Map<CharDBInfo>((object)charInfoDao));
					list3.Add(new ItemDBInfo
					{
						Id = costumeInfoDao.Id,
						Type = 11,
						Count = 1
					});
					list3.Add(new ItemDBInfo
					{
						Id = charInfoDao.Id,
						Type = 6,
						Count = 1
					});
					continue;
				}
				CostumeInfoDao costumeInfoDao2 = _db.Queryable<CostumeInfoDao>().First((Expression<Func<CostumeInfoDao, bool>>)((CostumeInfoDao x) => x.Uid == userId && x.Id == costumeTable.Id));
				if (costumeInfoDao2 == null)
				{
					CostumeInfoDao costumeInfoDao3 = new CostumeInfoDao
					{
						Uid = userId,
						Id = costumeTable.Id
					};
					costumeInfoDao3.InvenIndex = _db.Insertable<CostumeInfoDao>(costumeInfoDao3).ExecuteReturnIdentity();
					CostumeDBInfo costumeDBInfo = ((IMapperBase)_mapper).Map<CostumeDBInfo>((object)costumeInfoDao3);
					costumeDBInfo.SortId = i;
					list2.Add(costumeDBInfo);
					list3.Add(new ItemDBInfo
					{
						Id = costumeInfoDao3.Id,
						Type = 11,
						Count = 1
					});
					list3.Add(new ItemDBInfo
					{
						Id = costumeTable.UseUniqueCharId,
						Type = 6,
						Count = 1
					});
				}
				else if (costumeInfoDao2.Level < costumeTable.MaxLevel)
				{
					costumeInfoDao2.Level++;
					_db.Updateable<CostumeInfoDao>(costumeInfoDao2).ExecuteCommand();
					list6.Add(new ItemAutoUpgradeInfo
					{
						InvenIndex = costumeInfoDao2.InvenIndex,
						ItemType = 11,
						ItemId = costumeInfoDao2.Id,
						BeforeLevel = costumeInfoDao2.Level - 1,
						AfterLevel = costumeInfoDao2.Level
					});
					list3.Add(new ItemDBInfo
					{
						Id = costumeInfoDao2.Id,
						Type = 11,
						Count = 1
					});
					list3.Add(new ItemDBInfo
					{
						Id = costumeTable.UseUniqueCharId,
						Type = 6,
						Count = 1
					});
				}
				else if (costumeInfoDao2.Level == costumeTable.MaxLevel)
				{
					ItemDBInfo itemDBInfo = new ItemDBInfo
					{
						Type = 20,
						Count = 1
					};
					list3.Add(itemDBInfo);
					list4.Add(itemDBInfo);
					ItemAutoExchangeInfo item2 = new ItemAutoExchangeInfo
					{
						OriginalItemType = 11,
						OriginalItemId = costumeInfoDao2.Id,
						OriginalItemCount = 1,
						ExchangeItemType = itemDBInfo.Type,
						ExchangeItemCount = itemDBInfo.Count
					};
					list7.Add(item2);
				}
				continue;
			}
			case ItemType.FreeJewelry:
			case ItemType.Gold:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				_actionService.SendItemToUser(questTable.RewardId[i], questTable.RewardType[i], questTable.RewardCount[i], uid);
				list4.Add(new ItemDBInfo
				{
					Type = questTable.RewardType[i],
					Count = questTable.RewardCount[i]
				});
			}
			else
			{
				ItemDBInfo item3 = _actionService.SendItemToBag(questTable.RewardId[i], questTable.RewardType[i], questTable.RewardCount[i], uid);
				list4.Add(item3);
				list3.Add(item3);
			}
		}
		rewardDBInfoBundle.EquipInfo.AddRange((IEnumerable<EquipDBInfo>)list5);
		rewardDBInfoBundle.ItemInfo.AddRange((IEnumerable<ItemDBInfo>)list4);
		rewardDBInfoBundle.ViewItemInfo.AddRange((IEnumerable<ItemDBInfo>)list3);
		rewardDBInfoBundle.CharInfo.AddRange((IEnumerable<CharDBInfo>)list);
		rewardDBInfoBundle.CostumeInfo.AddRange((IEnumerable<CostumeDBInfo>)list2);
		rewardDBInfoBundle.ItemAutoUpgradeInfo.AddRange((IEnumerable<ItemAutoUpgradeInfo>)list6);
		rewardDBInfoBundle.ItemAutoExchangeInfo.AddRange((IEnumerable<ItemAutoExchangeInfo>)list7);
		return rewardDBInfoBundle;
	}
}
