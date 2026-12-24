using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using AutoMapper;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using EasyTool;
using Google.Protobuf.Collections;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameUserService : IGameUserService, IBatchEndpointService
{
	private readonly ILogger<GameUserService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	private readonly IActionService _actionService;

	public GameUserService(ISqlSugarClient db, ILogger<GameUserService> logger, IMapper mapper, IActionService accountService)
	{
		_mapper = mapper;
		_db = db;
		_logger = logger;
		_actionService = accountService;
	}

	[BatchEndpoint(null)]
	public GameActionResult PersonalInfo(string data, string uid)
	{
		PersonalInfoResponse personalInfoResponse = new PersonalInfoResponse();
		PersonalInfoDao personalInfoDao = _db.Queryable<PersonalInfoDao>().First((Expression<Func<PersonalInfoDao, bool>>)((PersonalInfoDao x) => x.Uid == long.Parse(uid)));
		if (personalInfoDao != null)
		{
			personalInfoResponse.PersonalInfo.Add(new PersonalDBInfo
			{
				Id = personalInfoDao.TitleId,
				Title = (personalInfoDao.Introduce ?? "")
			});
		}
		return ResultUtil.CreateResult(personalInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult TutorialInfo(string data, string uid)
	{
		TutorialInfoResponse tutorialInfoResponse = new TutorialInfoResponse();
		List<TutorialClearInfoDao> list = _db.Queryable<TutorialClearInfoDao>().Where((Expression<Func<TutorialClearInfoDao, bool>>)((TutorialClearInfoDao x) => x.Uid == long.Parse(uid))).ToList();
		foreach (TutorialClearInfoDao item in list)
		{
			tutorialInfoResponse.TutorialClearId.Add(item.TutorialClearId);
		}
		return ResultUtil.CreateResult(tutorialInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult PresetInfo(string data, string uid)
	{
		List<PresetInfoDao> list = _db.Queryable<PresetInfoDao>().Where((Expression<Func<PresetInfoDao, bool>>)((PresetInfoDao x) => x.Uid == long.Parse(uid))).ToList();
		PresetInfoResponse presetInfoResponse = new PresetInfoResponse();
		foreach (PresetInfoDao item in list)
		{
			PresetDBInfo presetDBInfo = new PresetDBInfo
			{
				PresetName = item.PresetName,
				PresetResourceId = item.PresetResourceId,
				PresetResourceColor = item.PresetResourceColor,
				Slot = item.Slot
			};
			presetDBInfo.DeckInfo.AddRange((IEnumerable<PresetDeckDBInfo>)JsonConvert.DeserializeObject<RepeatedField<PresetDeckDBInfo>>(item.DeckInfo));
			presetInfoResponse.PresetInfo.Add(presetDBInfo);
		}
		return ResultUtil.CreateResult(presetInfoResponse);
	}

	private async void AddItem(string uid)
	{
		int[] array = new int[59]
		{
			3, 4, 5, 6, 7, 8, 9, 10, 11, 12,
			13, 14, 15, 16, 17, 101, 102, 103, 104, 105,
			106, 111, 112, 113, 114, 115, 116, 121, 122, 123,
			124, 125, 126, 127, 201, 202, 203, 204, 205, 211,
			212, 213, 214, 221, 222, 223, 224, 301, 311, 321,
			401, 411, 421, 501, 511, 521, 601, 602, 603
		};
		List<ItemInfoDao> list = new List<ItemInfoDao>();
		int[] array2 = array;
		int[] array3 = array2;
		foreach (int id in array3)
		{
			list.Add(new ItemInfoDao
			{
				Uid = int.Parse(uid),
				Id = id,
				Type = 8,
				Count = 9999,
				TimeValue = TimestampUtil.GetCurrentTimestamp()
			});
		}
		await _db.Insertable<ItemInfoDao>(list).ExecuteCommandAsync();
	}

	public async Task<GameActionResult> JoinUser(string uid)
	{
		UserInfoDao userInfoDao = new UserInfoDao
		{
			OwnerIndex = long.Parse(uid),
			UserId = "Guest_" + uid,
			InvenSlot = 500,
			StorageSlot = 100,
			EquipSlot = 2000,
			LevelReward = 1,
			EquipStorageSlot = 100,
			FreeHuntingAp = 60,
			BonusHuntingAp = 90000,
			FreeTorchLightAp = 60,
			TorchLightAp = 90000,
			Catalyst = 9999999L,
			Gold = 10000000L,
			Jewelry = 9000000L,
			FreeJewelry = 9000000L,
			PresetSlot = 5,
			ReturnStatusEndTime = -32400000L,
			MyRoomSlot = 3,
			IsFirstGacha = 1,
			EventApFree = 5,
			JoinTime = TimestampUtil.GetCurrentTimestamp(),
			LoginDate = TimestampUtil.GetCurrentTimestamp(),
			NewbiePassStep = 1,
			RogueLikeAp = 3,
			TotalWarPresetSlot = 5
		};
		await _db.Insertable<UserInfoDao>(userInfoDao).ExecuteCommandAsync();
		UserDBInfo userDbInfo = ((IMapperBase)_mapper).Map<UserDBInfo>((object)userInfoDao);
		userDbInfo.UserKey = "abcdefghijkrstuv024680wxyzlmnopq";
		Bd2.Server.Common.Managers.UserDbExtras.Fill(_db, userInfoDao.OwnerIndex, userDbInfo);
		RewardDBInfoBundle rewardDbInfoBundle = RewardDBInfoBundle.Parser.ParseFrom(Convert.FromBase64String("CgwQZRgHIAE6BAgEEAEKGgjX+tQLEBsYDSABMJion5aSMjoGCAUQxeoBChMI2+GUhQEQARgOIAEwmKiflpIyCgYQARgZIAEKBRgEIJBOEisI/b+jSxDGMhiIAiABOIql/1NAAVABWIC7xvD//////wFiBAgBEB9ovfkDEisI/r+jSxDQMhi1ASABOIul/1NAAVABWIC7xvD//////wFiBAgBECBoofoDEjEI/7+jSxDaMhikASABOIyl/1NAAVABWIC7xvD//////wFiBAgCEAFiBAgBECFohfsDEisIgMCjSxDkMhigASABOI2l/1NAAVABWIC7xvD//////wFiBAgBECJo6fsDEjAIgcCjSxD6LhgHIAE4jqX/U0ABUAFYgLvG8P//////AWIECAIQCWIECAEQI2jF1QMSLgiCwKNLEAoYpAEgATiPpf9TQAFQAViAu8bw//////8BYgQIAhACYgQIARABaGUaFAiKpf9TEL35AyD9v6NLKgQIBxA9GhQIi6X/UxCh+gMg/r+jSyoECAcQPhoUCIyl/1MQhfsDIP+/o0sqBAgHED8aFAiNpf9TEOn7AyCAwKNLKgQIBxBAGhQIjqX/UxDF1QMggcCjSyoECAcQHBoSCI+l/1MQZSCCwKNLKgQIBxABMggQvfkDGAsgATIHEMYyGAYgATIIEKH6AxgLIAEyBxDQMhgGIAEyCBCF+wMYCyABMgcQ2jIYBiABMggQ6fsDGAsgATIHEOQyGAYgATIIEMXVAxgLIAEyBxD6LhgGIAEyBhBlGAsgATIGEAoYBiABMgYQZRgHIAEyBhAbGA0gATIGEAEYDiABMgYQARgZIAE="));
		RepeatedField<CharDBInfo> charDbInfos = rewardDbInfoBundle.CharInfo;
		RepeatedField<CostumeDBInfo> costumeDbInfos = rewardDbInfoBundle.CostumeInfo;
		for (int i = 0; i < charDbInfos.Count; i++)
		{
			CharTable charData = CharManager.GetCharData(charDbInfos[i].Id);
			CharInfoDao charInfoDao = new CharInfoDao
			{
				Uid = int.Parse(uid),
				Id = charDbInfos[i].Id,
				Hp = charDbInfos[i].Hp,
				Level = charDbInfos[i].Level,
				SolidarityReward = 1,
				TalentLevel = 1,
				ExpiryTime = -32400000L,
				ConnectPotentialCostume = charDbInfos[i].ConnectPotentialCostume,
				UniqueCharId = charData.UniqueCharId
			};
			int index = await _db.Insertable<CharInfoDao>(charInfoDao).ExecuteReturnIdentityAsync();
			CostumeInfoDao costumeInfoDao = new CostumeInfoDao
			{
				Uid = int.Parse(uid),
				Id = costumeDbInfos[i].Id,
				UseChar = index
			};
			int executeReturnIdentity = await _db.Insertable<CostumeInfoDao>(costumeInfoDao).ExecuteReturnIdentityAsync();
			charInfoDao.InvenIndex = index;
			charInfoDao.UseCostume = executeReturnIdentity;
			await _db.Updateable<CharInfoDao>(charInfoDao).ExecuteCommandAsync();
			charDbInfos[i].InvenIndex = index;
			charDbInfos[i].UseCostume = executeReturnIdentity;
			costumeDbInfos[i].InvenIndex = executeReturnIdentity;
			costumeDbInfos[i].UseChar = index;
		}
		RepeatedField<ItemDBInfo> itemInfo = rewardDbInfoBundle.ItemInfo;
		foreach (ItemDBInfo item in itemInfo)
		{
			if (item.InvenIndex != 0L)
			{
				ItemInfoDao itemInfoDao = new ItemInfoDao
				{
					Uid = int.Parse(uid),
					Count = item.Count,
					Type = item.Type,
					Id = item.Id,
					TimeValue = TimestampUtil.GetCurrentTimestamp()
				};
				ItemDBInfo itemDBInfo = item;
				itemDBInfo.InvenIndex = await _db.Insertable<ItemInfoDao>(itemInfoDao).ExecuteReturnIdentityAsync();
				continue;
			}
			if (item.Type != 4)
			{
				ItemSpecialInfoDao itemSpecialInfoDao = new ItemSpecialInfoDao
				{
					Uid = int.Parse(uid),
					Id = item.Id,
					Type = item.Type,
					Count = item.Count
				};
				await _db.Insertable<ItemSpecialInfoDao>(itemSpecialInfoDao).ExecuteCommandAsync();
				continue;
			}
			break;
		}
		return ResultUtil.CreateResult(new JoinUserResponse
		{
			RewardInfoBundle = rewardDbInfoBundle,
			UserInfo = userDbInfo
		});
	}

	public async Task<GameActionResult> LoginUser(string uid)
	{
		UserInfoDao userInfoDao = await _db.Queryable<UserInfoDao>().FirstAsync((Expression<Func<UserInfoDao, bool>>)((UserInfoDao it) => it.OwnerIndex == long.Parse(uid)));
		if (userInfoDao == null)
		{
			return new GameActionResult
			{
				errorType = 1,
				packetCode = 3,
				data = ""
			};
		}
		if (await _db.Queryable<CharInfoDao>().Where((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.Uid == long.Parse(uid))).CountAsync() == 0)
		{
			_logger.LogWarning("LoginUser: uid={} has no characters, creating default chars", uid);
			await CreateDefaultChars(uid);
		}
		int fixedRefs = Bd2.Server.Common.Managers.CharRefFix.Clean(_db, userInfoDao.OwnerIndex)
			+ Bd2.Server.Common.Managers.CharCostumeFix.EnsureAll(_db, userInfoDao.OwnerIndex)
			+ Bd2.Server.Common.Managers.ContentTicketFix.Ensure(_db, userInfoDao.OwnerIndex);
		Bd2.Server.Common.Managers.CharHp.FillAll(_db, userInfoDao.OwnerIndex);
		if (fixedRefs > 0)
		{
			_logger.LogWarning("LoginUser: uid={} cleaned {} references to missing characters", uid, fixedRefs);
		}
		int openedPacks = Bd2.Server.Common.Managers.PackProgress.Repair(_db, userInfoDao.OwnerIndex);
		if (openedPacks > 0)
		{
			_logger.LogWarning("LoginUser: uid={} opened {} missing packs", uid, openedPacks);
		}
		Bd2.Server.Common.Managers.AchievementProgress.Repair(_db, userInfoDao.OwnerIndex);
		Bd2.Server.Common.Managers.InventoryCapacity.Ensure(_db, userInfoDao.OwnerIndex);
		long ownerIndex = userInfoDao.OwnerIndex;
		userInfoDao = await _db.Queryable<UserInfoDao>().FirstAsync(x => x.OwnerIndex == ownerIndex);
		Bd2.Server.Common.Managers.MissionTracker.Connect(_db, userInfoDao.OwnerIndex);
		UserDBInfo userDBInfo = ((IMapperBase)_mapper).Map<UserDBInfo>((object)userInfoDao);
		userDBInfo.UserKey = "abcdefghijkrstuv024680wxyzlmnopq";
		Bd2.Server.Common.Managers.UserDbExtras.Fill(_db, userInfoDao.OwnerIndex, userDBInfo);
		return ResultUtil.CreateResult(new LoginUserResponse
		{
			UserInfo = userDBInfo
		}, new Notify
		{
			NoticeLastSeq = 1
		});
	}

	private async Task CreateDefaultChars(string uid)
	{
		RewardDBInfoBundle rewardDBInfoBundle = RewardDBInfoBundle.Parser.ParseFrom(Convert.FromBase64String("CgwQZRgHIAE6BAgEEAEKGgjX+tQLEBsYDSABMJion5aSMjoGCAUQxeoBChMI2+GUhQEQARgOIAEwmKiflpIyCgYQARgZIAEKBRgEIJBOEisI/b+jSxDGMhiIAiABOIql/1NAAVABWIC7xvD//////wFiBAgBEB9ovfkDEisI/r+jSxDQMhi1ASABOIul/1NAAVABWIC7xvD//////wFiBAgBECBoofoDEjEI/7+jSxDaMhikASABOIyl/1NAAVABWIC7xvD//////wFiBAgCEAFiBAgBECFohfsDEisIgMCjSxDkMhigASABOI2l/1NAAVABWIC7xvD//////wFiBAgBECJo6fsDEjAIgcCjSxD6LhgHIAE4jqX/U0ABUAFYgLvG8P//////AWIECAIQCWIECAEQI2jF1QMSLgiCwKNLEAoYpAEgATiPpf9TQAFQAViAu8bw//////8BYgQIAhACYgQIARABaGUaFAiKpf9TEL35AyD9v6NLKgQIBxA9GhQIi6X/UxCh+gMg/r+jSyoECAcQPhoUCIyl/1MQhfsDIP+/o0sqBAgHED8aFAiNpf9TEOn7AyCAwKNLKgQIBxBAGhQIjqX/UxDF1QMggcCjSyoECAcQHBoSCI+l/1MQZSCCwKNLKgQIBxABMggQvfkDGAsgATIHEMYyGAYgATIIEKH6AxgLIAEyBxDQMhgGIAEyCBCF+wMYCyABMgcQ2jIYBiABMggQ6fsDGAsgATIHEOQyGAYgATIIEMXVAxgLIAEyBxD6LhgGIAEyBhBlGAsgATIGEAoYBiABMgYQZRgHIAEyBhAbGA0gATIGEAEYDiABMgYQARgZIAE="));
		RepeatedField<CharDBInfo> charDbInfos = rewardDBInfoBundle.CharInfo;
		RepeatedField<CostumeDBInfo> costumeDbInfos = rewardDBInfoBundle.CostumeInfo;
		for (int i = 0; i < charDbInfos.Count; i++)
		{
			CharTable charData = CharManager.GetCharData(charDbInfos[i].Id);
			if (charData != null)
			{
				CharInfoDao charInfoDao = new CharInfoDao
				{
					Uid = int.Parse(uid),
					Id = charDbInfos[i].Id,
					Hp = charDbInfos[i].Hp,
					Level = charDbInfos[i].Level,
					SolidarityReward = 1,
					TalentLevel = 1,
					ExpiryTime = -32400000L,
					ConnectPotentialCostume = charDbInfos[i].ConnectPotentialCostume,
					UniqueCharId = charData.UniqueCharId
				};
				int index = await _db.Insertable<CharInfoDao>(charInfoDao).ExecuteReturnIdentityAsync();
				CostumeInfoDao costumeInfoDao = new CostumeInfoDao
				{
					Uid = int.Parse(uid),
					Id = costumeDbInfos[i].Id,
					UseChar = index
				};
				int num = await _db.Insertable<CostumeInfoDao>(costumeInfoDao).ExecuteReturnIdentityAsync();
				charInfoDao.InvenIndex = index;
				charInfoDao.UseCostume = num;
				await _db.Updateable<CharInfoDao>(charInfoDao).ExecuteCommandAsync();
			}
		}
	}

	public async Task<GameActionResult> NoticeDetailInfo(int id)
	{
		NoticeInfoDao noticeInfoDao = await _db.Queryable<NoticeInfoDao>().FirstAsync((Expression<Func<NoticeInfoDao, bool>>)((NoticeInfoDao it) => it.Id == id));
		NoticeDetailInfoResponse noticeDetailInfoResponse = new NoticeDetailInfoResponse();
		NoticeContentsInfo noticeContentsInfo = new NoticeContentsInfo();
		if (noticeInfoDao.NoticeContent != null)
		{
			noticeContentsInfo.Value = noticeInfoDao.NoticeContent;
		}
		noticeDetailInfoResponse.NoticeInfo = ((IMapperBase)_mapper).Map<NoticeDBInfo>((object)noticeInfoDao);
		noticeDetailInfoResponse.NoticeInfo.NoticeContentsInfo.Add(noticeContentsInfo);
		return ResultUtil.CreateResult(noticeDetailInfoResponse);
	}

	public GameActionResult MailHistoryInfo(MailHistoryInfoRequest request, string uid)
	{
		long uidLong = long.Parse(uid);
		ISugarQueryable<MailInfoDao> val = _db.Queryable<MailInfoDao>().Where((Expression<Func<MailInfoDao, bool>>)((MailInfoDao x) => x.Uid == uidLong && x.InvenIndex > request.StartInvenIndex)).OrderBy((Expression<Func<MailInfoDao, object>>)((MailInfoDao x) => x.InvenIndex), (OrderByType)0);
		int totalCount = val.Clone().Count();
		List<MailInfoDao> list = val.Take((request.SelectCount > 0) ? request.SelectCount : 100).ToList();
		MailHistoryInfoResponse mailHistoryInfoResponse = new MailHistoryInfoResponse
		{
			TotalCount = totalCount
		};
		foreach (MailInfoDao item in list)
		{
			MailDBInfo mailDBInfo = new MailDBInfo
			{
				InvenIndex = item.InvenIndex,
				Type = item.Type,
				MailId = item.MailId,
				RewardExpireTime = item.RewardExpireTime,
				IsOpen = (item.IsOpen == 1),
				OpenTime = item.OpenTime,
				CreateTime = item.CreateTime,
				HistoryDeleteTime = item.HistoryDeleteTime,
				IsCash = (item.IsCash == 1)
			};
			if (item.SenderText != null)
			{
				mailDBInfo.SenderText = item.SenderText;
			}
			if (item.TitleText != null)
			{
				mailDBInfo.TitleText = item.TitleText;
			}
			if (item.MessageText != null)
			{
				mailDBInfo.MessageText = item.MessageText;
			}
			mailDBInfo.ItemId.Add(item.ItemId);
			mailDBInfo.ItemType.Add(item.ItemType);
			mailDBInfo.ItemCount.Add(item.ItemCount);
			mailHistoryInfoResponse.MailInfo.Add(mailDBInfo);
		}
		return ResultUtil.CreateResult(mailHistoryInfoResponse);
	}

	public async Task<GameActionResult> ActiveMap(ActiveMapRequest map, string uid)
	{
		MapActiveInfoDao mapActiveInfoDao = new MapActiveInfoDao
		{
			Uid = long.Parse(uid),
			PackId = map.PackId,
			MapId = map.MapId,
			Active = JsonConvert.SerializeObject((object)map.ActiveInfo)
		};
		await _db.Storageable<MapActiveInfoDao>(mapActiveInfoDao).WhereColumns((Expression<Func<MapActiveInfoDao, object>>)((MapActiveInfoDao it) => new { it.Uid, it.PackId, it.MapId })).ExecuteCommandAsync();
		return ResultUtil.CreateResult(new ActiveMapResponse());
	}

	public async Task<GameActionResult> SaveUserPosition(SaveUserPositionRequest position, string uid)
	{
		PositionInfoDao positionInfoDao = new PositionInfoDao
		{
			Uid = long.Parse(uid),
			PackId = position.PackId,
			Position = position.PackPosition
		};
		PositionInfoDao positionInfoDao2 = await _db.Queryable<PositionInfoDao>().FirstAsync((Expression<Func<PositionInfoDao, bool>>)((PositionInfoDao it) => it.Uid == long.Parse(uid) && it.PackId == position.PackId));
		if (positionInfoDao2 == null)
		{
			await _db.Insertable<PositionInfoDao>(positionInfoDao).ExecuteCommandAsync();
		}
		else
		{
			positionInfoDao2.Position = position.PackPosition;
			await _db.Updateable<PositionInfoDao>(positionInfoDao2).ExecuteCommandAsync();
		}
		return ResultUtil.CreateResult(new SaveUserPositionResponse());
	}

	public async Task<GameActionResult> DeckSave(DeckSaveRequest deck, string uid)
	{
		long uidLong = long.Parse(uid);
		HashSet<long> mine = (await _db.Queryable<CharInfoDao>().Where(x => x.Uid == uidLong).Select(x => x.InvenIndex).ToListAsync()).ToHashSet();
		List<DeckInfoDao> list = new List<DeckInfoDao>();
		foreach (DeckDBInfo d in deck.DeckInfo)
		{
			// Remove: cada personaje una sola vez, y solo los de esta cuenta.
			if (!mine.Remove(d.CharInvenIndex)) continue;
			list.Add(new DeckInfoDao { Uid = uidLong, Sequence = d.Sequence, CharInvenIndex = d.CharInvenIndex, Position = d.Position });
		}
		Bd2.Server.Common.Managers.DeckFix.AssignPositions(list);

		// DeckInfo y CharInfo solo se mandan si hubo que reponer una formación vacía: al recibir DeckInfo,
		// el juego sustituye TODA su formación por ese único personaje.
		DeckSaveResponse res = new DeckSaveResponse();
		if (list.Count == 0)
		{
			CharInfoDao first = await _db.Queryable<CharInfoDao>().Where(x => x.Uid == uidLong).OrderBy(x => x.InvenIndex).FirstAsync();
			if (first == null) return ResultUtil.CreateErrorResult(-1);
			DeckInfoDao row = new DeckInfoDao { Uid = uidLong, Sequence = 1, CharInvenIndex = first.InvenIndex, Position = 0 };
			list.Add(row);
			res.DeckInfo = ((IMapperBase)_mapper).Map<DeckDBInfo>((object)row);
			res.CharInfo = ((IMapperBase)_mapper).Map<CharDBInfo>((object)first);
		}
		await _db.Deleteable<DeckInfoDao>().Where(x => x.Uid == uidLong).ExecuteCommandAsync();
		await _db.Insertable<DeckInfoDao>(list).ExecuteCommandAsync();
		return ResultUtil.CreateResult(res);
	}

	public async Task<GameActionResult> TutorialClear(TutorialClearRequest tutorial, string uid)
	{
		long owner = long.Parse(uid);
		int clearId = tutorial.ClearTutorialId;
		if (await _db.Queryable<TutorialClearInfoDao>().Where(x => x.Uid == owner && x.TutorialClearId == clearId).AnyAsync())
		{
			return ResultUtil.CreateResult(new TutorialClearResponse());
		}
		TutorialClearInfoDao tutorialClearInfoDao = new TutorialClearInfoDao
		{
			Uid = long.Parse(uid),
			TutorialClearId = tutorial.ClearTutorialId
		};
		await _db.Insertable<TutorialClearInfoDao>(tutorialClearInfoDao).ExecuteCommandAsync();
		return ResultUtil.CreateResult(new TutorialClearResponse());
	}

	public async Task<GameActionResult> PresetSave(PresetSaveRequest req, string uid)
	{
		_logger.LogInformation("预设保存 {}", req);
		PresetInfoDao presetInfoDao = await _db.Queryable<PresetInfoDao>().FirstAsync((Expression<Func<PresetInfoDao, bool>>)((PresetInfoDao x) => x.Uid == long.Parse(uid) && x.Slot == req.PresetInfo.Slot));
		if (presetInfoDao == null)
		{
			PresetInfoDao presetInfoDao2 = new PresetInfoDao
			{
				Uid = long.Parse(uid),
				Slot = req.PresetInfo.Slot,
				PresetName = req.PresetInfo.PresetName,
				PresetResourceId = req.PresetInfo.PresetResourceId,
				PresetResourceColor = req.PresetInfo.PresetResourceColor,
				DeckInfo = JsonConvert.SerializeObject((object)req.PresetInfo.DeckInfo)
			};
			await _db.Insertable<PresetInfoDao>(presetInfoDao2).ExecuteCommandAsync();
		}
		else
		{
			presetInfoDao.PresetName = req.PresetInfo.PresetName;
			presetInfoDao.PresetResourceId = req.PresetInfo.PresetResourceId;
			presetInfoDao.PresetResourceColor = req.PresetInfo.PresetResourceColor;
			presetInfoDao.DeckInfo = JsonConvert.SerializeObject((object)req.PresetInfo.DeckInfo);
			await _db.Updateable<PresetInfoDao>(presetInfoDao).ExecuteCommandAsync();
		}
		return ResultUtil.CreateResult(new PresetSaveResponse());
	}

	public async Task<GameActionResult> PresetInfoChange(PresetInfoChangeRequest req, string uid)
	{
		_logger.LogInformation("预设修改 {}", req);
		await _db.Updateable<PresetInfoDao>().SetColumns((Expression<Func<PresetInfoDao, bool>>)((PresetInfoDao x) => x.PresetName == req.PresetName)).SetColumns((Expression<Func<PresetInfoDao, bool>>)((PresetInfoDao x) => x.PresetResourceId == req.PresetResourceId))
			.SetColumns((Expression<Func<PresetInfoDao, bool>>)((PresetInfoDao x) => x.PresetResourceColor == req.PresetResourceColor))
			.SetColumns((Expression<Func<PresetInfoDao, bool>>)((PresetInfoDao x) => x.Slot == req.Slot))
			.Where((Expression<Func<PresetInfoDao, bool>>)((PresetInfoDao x) => x.Uid == long.Parse(uid) && x.Slot == req.Slot))
			.ExecuteCommandAsync();
		return ResultUtil.CreateResult(new PresetInfoChangeResponse());
	}

	public async Task<GameActionResult> PresetDelete(PresetDeleteRequest req, string uid)
	{
		foreach (int slot in req.Slot)
		{
			await _db.Deleteable<PresetInfoDao>().Where((Expression<Func<PresetInfoDao, bool>>)((PresetInfoDao x) => x.Slot == slot && x.Uid == long.Parse(uid))).ExecuteCommandAsync();
		}
		return ResultUtil.CreateResult(new PresetDeleteResponse());
	}

	public async Task<GameActionResult> WaypointSave(WaypointSaveRequest req, string uid)
	{
		WayPointInfoDao wayPointInfoDao = await _db.Queryable<WayPointInfoDao>().FirstAsync((Expression<Func<WayPointInfoDao, bool>>)((WayPointInfoDao it) => it.Uid == long.Parse(uid) && it.PackId == req.PackId));
		if (wayPointInfoDao == null)
		{
			List<int> list = new List<int>();
			list.Add(req.WaypointId);
			WayPointInfoDao wayPointInfoDao2 = new WayPointInfoDao
			{
				Uid = long.Parse(uid),
				PackId = req.PackId,
				PointId = JsonConvert.SerializeObject((object)list)
			};
			await _db.Insertable<WayPointInfoDao>(wayPointInfoDao2).ExecuteCommandAsync();
		}
		else
		{
			List<int> list2 = JsonConvert.DeserializeObject<List<int>>(wayPointInfoDao.PointId);
			list2.Add(req.WaypointId);
			wayPointInfoDao.PointId = JsonConvert.SerializeObject((object)list2);
			await _db.Updateable<WayPointInfoDao>(wayPointInfoDao).ExecuteCommandAsync();
		}
		return ResultUtil.CreateResult(new WaypointSaveResponse());
	}

	public async Task<GameActionResult> PackPreviewInfo(PackPreviewInfoRequest req, string uid)
	{
		QuestInfoDao questInfoDao = await _db.Queryable<QuestInfoDao>().FirstAsync((Expression<Func<QuestInfoDao, bool>>)((QuestInfoDao x) => x.Uid == long.Parse(uid) && x.PackId == req.PackId));
		PackPreviewInfoResponse packPreviewInfoResponse = new PackPreviewInfoResponse();
		if (questInfoDao != null)
		{
			List<int> source = JsonConvert.DeserializeObject<List<int>>(questInfoDao.QuestClear);
			packPreviewInfoResponse.QuestInfo.Add(new QuestDBInfo
			{
				Id = questInfoDao.QuestId
			});
			packPreviewInfoResponse.QuestTitleInfo.Add(new QuestTitleDBInfo
			{
				TitleId = 1,
				MaxClearId = source.DefaultIfEmpty(0).Max()
			});
		}
		return ResultUtil.CreateResult(packPreviewInfoResponse);
	}

	public async Task<GameActionResult> MonsterInfo(MonsterInfoRequest req, string uid)
	{
		UserInfoDao userInfoDao = await _db.Queryable<UserInfoDao>().FirstAsync((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == long.Parse(uid)));
		MonsterInfoResponse monsterInfoResponse = new MonsterInfoResponse();
		if (userInfoDao.LastPlayPackId < 1010)
		{
			List<MonsterDBInfo> monsterInfoListByGroupIds = BattleDeckManager.GetMonsterInfoListByGroupIds(userInfoDao.LastPlayPackId, ((IEnumerable<int>)req.GroupId).ToArray());
			monsterInfoResponse.MonsterInfo.AddRange((IEnumerable<MonsterDBInfo>)monsterInfoListByGroupIds);
		}
		return ResultUtil.CreateResult(monsterInfoResponse);
	}

	public async Task<GameActionResult> UseRandomBox(UseRandomBoxRequest req, string uid)
	{
		long ownerId = long.Parse(uid);
		ItemInfoDao itemInfoDao = await _db.Queryable<ItemInfoDao>().FirstAsync(x => x.Uid == ownerId && x.InvenIndex == req.InvenIndex);
		RewardGroupTable rewardGroupTableByRandomBoxId = itemInfoDao == null ? null : RewardManager.GetRewardGroupTableByRandomBoxId(itemInfoDao.Id);
		if (rewardGroupTableByRandomBoxId == null || req.UseCount <= 0 || itemInfoDao.Count < req.UseCount)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		RewardDBInfoBundle rewardDbInfoBundle = new RewardDBInfoBundle();
		if (rewardGroupTableByRandomBoxId.ItemCount.Count != 0)
		{
			new List<ItemDBInfo>();
			List<ItemDBInfo> list = ((rewardGroupTableByRandomBoxId.DropType != 1) ? Bd2.Server.Common.Utils.RandomUtil.GetRollItemList(rewardGroupTableByRandomBoxId, req.UseCount) : Bd2.Server.Common.Utils.RandomUtil.GetAllItemList(rewardGroupTableByRandomBoxId, req.UseCount));
			foreach (ItemDBInfo item in list)
			{
				rewardDbInfoBundle.ViewItemInfo.Add(item);
				ItemDBInfo itemDBInfo = _actionService.SendItemToBag(item.Id, item.Type, item.Count, uid);
				rewardDbInfoBundle.ItemInfo.Add(itemDBInfo);
			}
		}
		itemInfoDao.Count -= req.UseCount;
		await _db.Updateable<ItemInfoDao>(itemInfoDao).ExecuteCommandAsync();
		return ResultUtil.CreateResult(new UseRandomBoxResponse
		{
			RewardInfoBundle = rewardDbInfoBundle
		});
	}

	public async Task<GameActionResult> HuntDispatch(HuntDispatchRequest req, string uid)
	{
		UserInfoDao apUser = await _db.Queryable<UserInfoDao>().FirstAsync(x => x.OwnerIndex == long.Parse(uid));
		var dispatchRow = Bd2.Server.Common.DB.DesignCache.Get("HuntDispatchTable", HuntDispatchTable.Parser).FirstOrDefault(x => x.GroupId == req.HuntDispatchGroupId && x.Id == req.HuntDispatchId);
		int apCost = (dispatchRow?.ApPerTime ?? 6) * req.Count;
		bool torch = req.HuntDispatchGroupId == 2 && req.HuntDispatchId >= 7;
		long apHave = apUser == null ? 0 : (torch ? (long)apUser.FreeTorchLightAp + apUser.TorchLightAp : (long)apUser.FreeHuntingAp + apUser.BonusHuntingAp);
		if (apUser == null || req.Count <= 0 || apHave < apCost)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		List<ItemDBInfo> rewardByHuntDispatch = HuntDispatchManager.GetRewardByHuntDispatch(req.HuntDispatchGroupId, req.HuntDispatchId, req.Count);
		RewardDBInfoBundle rewardDbInfoBundle = new RewardDBInfoBundle();
		foreach (ItemDBInfo item in rewardByHuntDispatch)
		{
			new ItemDBInfo();
			ItemDBInfo itemDBInfo = ((item.Type > 4) ? _actionService.SendItemToBag(item.Id, item.Type, item.Count, uid) : _actionService.SendItemToUser(item.Id, item.Type, item.Count, uid));
			rewardDbInfoBundle.ItemInfo.Add(itemDBInfo);
			rewardDbInfoBundle.ViewItemInfo.Add(item);
		}
		UserInfoDao userInfoDao = await _db.Queryable<UserInfoDao>().FirstAsync((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == long.Parse(uid)));
		int num = apCost;
		if (torch)
		{
			userInfoDao.FreeTorchLightAp -= num;
			if (userInfoDao.FreeTorchLightAp < 0)
			{
				userInfoDao.TorchLightAp += userInfoDao.FreeTorchLightAp;
				userInfoDao.FreeTorchLightAp = 0;
			}
		}
		else
		{
			userInfoDao.FreeHuntingAp -= num;
			if (userInfoDao.FreeHuntingAp < 0)
			{
				userInfoDao.BonusHuntingAp += userInfoDao.FreeHuntingAp;
				userInfoDao.FreeHuntingAp = 0;
			}
		}
		await _db.Updateable<UserInfoDao>(userInfoDao).ExecuteCommandAsync();
		// Misión "gasta energía": 32 = antorcha, 21 = energía de caza.
		Bd2.Server.Common.Managers.MissionTracker.Count(_db, long.Parse(uid), 11, apCost, torch ? 32 : 21);
		return ResultUtil.CreateResult(new HuntDispatchResponse
		{
			RewardInfoBundle = rewardDbInfoBundle
		});
	}

	public async Task<GameActionResult> ChargeCostInfo(string uid)
	{
		UserInfoDao userInfoDao = await _db.Queryable<UserInfoDao>().FirstAsync((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == long.Parse(uid)));
		ChargeCostInfoResponse chargeCostInfoResponse = new ChargeCostInfoResponse();
		chargeCostInfoResponse.CostTimeInfo.Add(new CostTimeDBInfo
		{
			LastChargeTime = 0L,
			CostItemInfo = new ItemDBInfo
			{
				Type = 21,
				Count = userInfoDao.FreeHuntingAp
			}
		});
		chargeCostInfoResponse.CostTimeInfo.Add(new CostTimeDBInfo
		{
			LastChargeTime = 0L,
			CostItemInfo = new ItemDBInfo
			{
				Type = 32,
				Count = userInfoDao.FreeTorchLightAp
			}
		});
		chargeCostInfoResponse.CostTimeInfo.Add(new CostTimeDBInfo
		{
			LastChargeTime = 0L,
			CostItemInfo = new ItemDBInfo
			{
				Type = 15,
				Count = userInfoDao.PvpTicket
			}
		});
		return ResultUtil.CreateResult(chargeCostInfoResponse);
	}

	public async Task<GameActionResult> MailOpen(MailOpenRequest req, string uid)
	{
		_logger.LogInformation("领取邮件 {}", req);
		long[] array = ((IEnumerable<long>)req.InvenIndex).ToArray();
		long mailOwner = long.Parse(uid);
		// Solo correos propios y sin abrir: un correo ya cobrado no se vuelve a cobrar.
		List<MailInfoDao> list = (await _db.Queryable<MailInfoDao>().Where(x => x.Uid == mailOwner && Enumerable.Contains(array, x.InvenIndex)).ToListAsync()).Where(x => x.IsOpen != 1).ToList();
		RewardDBInfoBundle rewardDbInfoBundle = new RewardDBInfoBundle();
		foreach (MailInfoDao item in list)
		{
			new ItemDBInfo();
			item.IsOpen = 1;
			int itemType = item.ItemType;
			ItemDBInfo itemDBInfo = (((itemType > 4 && itemType != 23 && itemType != 33) || 1 == 0) ? _actionService.SendItemToBag(item.ItemId, item.ItemType, item.ItemCount, item.Uid.ToString()) : _actionService.SendItemToUser(item.ItemId, item.ItemType, item.ItemCount, item.Uid.ToString()));
			rewardDbInfoBundle.ItemInfo.Add(itemDBInfo);
		}
		await _db.Updateable<MailInfoDao>(list).ExecuteCommandAsync();
		return ResultUtil.CreateResult(new MailOpenResponse
		{
			RewardInfoBundle = rewardDbInfoBundle
		});
	}

	public async Task<GameActionResult> UserPortraitChange(UserPortraitChangeRequest req, string uid)
	{
		long uidLong = long.Parse(uid);
		UserInfoDao userInfoDao = await _db.Queryable<UserInfoDao>().FirstAsync((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == uidLong));
		if (userInfoDao == null)
		{
			return ResultUtil.CreateResult(new UserPortraitChangeResponse());
		}
		userInfoDao.PortraitCostumeId = req.PortraitCostumeId;
		await _db.Updateable<UserInfoDao>(userInfoDao).ExecuteCommandAsync();
		return ResultUtil.CreateResult(new UserPortraitChangeResponse());
	}
}
