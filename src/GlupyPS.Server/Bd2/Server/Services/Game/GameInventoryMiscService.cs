using D = Bd2.Server.Common.Proto.Design.common;
using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using Google.Protobuf;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Services.Game;

// Inventario, almacén de objetos, ajustes de usuario, chat, plataforma y utilidades (29 endpoints, 2.40.16).
public class GameInventoryMiscService : IGameInventoryMiscService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameInventoryMiscService> _logger;

	public GameInventoryMiscService(ISqlSugarClient db, ILogger<GameInventoryMiscService> logger)
	{
		_db = db;
		_logger = logger;
	}

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private UserMiscStateDao EnsureMisc(long uid)
	{
		UserMiscStateDao s = _db.Queryable<UserMiscStateDao>().First(x => x.Uid == uid);
		if (s == null)
		{
			s = new UserMiscStateDao { Uid = uid, ClaimedKeysJson = "[]" };
			s.Index = _db.Insertable(s).ExecuteReturnIdentity();
		}
		return s;
	}

	private bool ClaimOnce(long uid, string key)
	{
		UserMiscStateDao st = EnsureMisc(uid);
		HashSet<string> keys = new HashSet<string>();
		if (!string.IsNullOrWhiteSpace(st.ClaimedKeysJson))
		{
			try { keys = JsonConvert.DeserializeObject<HashSet<string>>(st.ClaimedKeysJson) ?? new HashSet<string>(); }
			catch { }
		}
		if (!keys.Add(key)) return false;
		st.ClaimedKeysJson = JsonConvert.SerializeObject(keys);
		_db.Updateable(st).UpdateColumns(x => new { x.ClaimedKeysJson }).ExecuteCommand();
		return true;
	}

	private static UserDBInfo ToUserDb(UserInfoDao u)
	{
		return new UserDBInfo
		{
			OwnerIndex = u.OwnerIndex,
			UserId = u.UserId ?? "",
			Gold = u.Gold,
			FreeJewelry = u.FreeJewelry,
			Jewelry = u.Jewelry,
			Exp = u.Exp,
			InvenSlot = u.InvenSlot,
			StorageSlot = u.StorageSlot,
			EquipSlot = u.EquipSlot,
			EquipStorageSlot = u.EquipStorageSlot,
			PortraitCostumeId = u.PortraitCostumeId,
			UnregDate = u.UnregDate
		};
	}

	[BatchEndpoint(null)]
	public GameActionResult InvenAddSlot(string data, string uid)
	{
		long self = long.Parse(uid);
		InvenAddSlotRequest req = Parse(data, InvenAddSlotRequest.Parser);
		if (req.AddSlot <= 0 || req.AddSlot > 500) return ResultUtil.CreateErrorResult(-1);
		long cost = Math.Max(50, (req.AddSlot / 10) * 50L);
		if (!InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, cost).Ok) return ResultUtil.CreateErrorResult(-1);
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		u.InvenSlot += req.AddSlot;
		_db.Updateable(u).UpdateColumns(x => new { x.InvenSlot }).ExecuteCommand();
		return ResultUtil.CreateResult(new InvenAddSlotResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult StorageAddSlot(string data, string uid)
	{
		long self = long.Parse(uid);
		StorageAddSlotRequest req = Parse(data, StorageAddSlotRequest.Parser);
		if (req.AddSlot <= 0 || req.AddSlot > 500) return ResultUtil.CreateErrorResult(-1);
		long cost = Math.Max(50, (req.AddSlot / 10) * 50L);
		if (!InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, cost).Ok) return ResultUtil.CreateErrorResult(-1);
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		u.StorageSlot += req.AddSlot;
		_db.Updateable(u).UpdateColumns(x => new { x.StorageSlot }).ExecuteCommand();
		return ResultUtil.CreateResult(new StorageAddSlotResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ItemDump(string data, string uid)
	{
		long self = long.Parse(uid);
		ItemDumpRequest req = Parse(data, ItemDumpRequest.Parser);
		if (req.ItemInfo == null || req.ItemInfo.Count <= 0) return ResultUtil.CreateErrorResult(-1);
		ItemInfoDao row = _db.Queryable<ItemInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.ItemInfo.InvenIndex);
		if (row == null || row.KeepFlag != 0 || row.Count < req.ItemInfo.Count) return ResultUtil.CreateErrorResult(-1);
		row.Count -= req.ItemInfo.Count;
		_db.Updateable(row).UpdateColumns(x => new { x.Count }).ExecuteCommand();
		return ResultUtil.CreateResult(new ItemDumpResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ItemLock(string data, string uid)
	{
		long self = long.Parse(uid);
		ItemLockRequest req = Parse(data, ItemLockRequest.Parser);
		foreach (ItemLockInfo li in req.ItemLockInfo)
		{
			ItemInfoDao row = _db.Queryable<ItemInfoDao>().First(x => x.Uid == self && x.InvenIndex == li.InvenIndex);
			if (row == null) continue;
			row.KeepFlag = li.KeepFlag;
			_db.Updateable(row).UpdateColumns(x => new { x.KeepFlag }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new ItemLockResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ItemStorageInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, ItemStorageInfoRequest.Parser);
		ItemStorageInfoResponse res = new ItemStorageInfoResponse();
		foreach (ItemStorageDao r in _db.Queryable<ItemStorageDao>().Where(x => x.Uid == self && x.Count > 0).ToList())
		{
			res.ItemInfo.Add(new ItemDBInfo { InvenIndex = r.Index, Type = r.Type, Id = r.Id, Count = r.Count });
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ItemStoragePut(string data, string uid)
	{
		long self = long.Parse(uid);
		ItemStoragePutRequest req = Parse(data, ItemStoragePutRequest.Parser);
		if (req.ItemInfo == null || req.ItemInfo.Count <= 0) return ResultUtil.CreateErrorResult(-1);
		ItemInfoDao src = _db.Queryable<ItemInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.ItemInfo.InvenIndex);
		if (src == null || src.Count < req.ItemInfo.Count) return ResultUtil.CreateErrorResult(-1);
		src.Count -= req.ItemInfo.Count;
		_db.Updateable(src).UpdateColumns(x => new { x.Count }).ExecuteCommand();

		ItemStorageDao dst = _db.Queryable<ItemStorageDao>().First(x => x.Uid == self && x.Type == src.Type && x.Id == src.Id);
		if (dst == null)
		{
			dst = new ItemStorageDao { Uid = self, Type = src.Type, Id = src.Id, Count = req.ItemInfo.Count };
			dst.Index = _db.Insertable(dst).ExecuteReturnIdentity();
		}
		else
		{
			dst.Count += req.ItemInfo.Count;
			_db.Updateable(dst).UpdateColumns(x => new { x.Count }).ExecuteCommand();
		}
		ItemStoragePutResponse res = new ItemStoragePutResponse();
		res.ItemInfo.Add(new ItemDBInfo { InvenIndex = dst.Index, Type = dst.Type, Id = dst.Id, Count = req.ItemInfo.Count });
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ItemStorageOut(string data, string uid)
	{
		long self = long.Parse(uid);
		ItemStorageOutRequest req = Parse(data, ItemStorageOutRequest.Parser);
		if (req.ItemInfo == null || req.ItemInfo.Count <= 0) return ResultUtil.CreateErrorResult(-1);
		ItemStorageDao src = _db.Queryable<ItemStorageDao>().First(x => x.Uid == self && x.Index == req.ItemInfo.InvenIndex);
		if (src == null || src.Count < req.ItemInfo.Count) return ResultUtil.CreateErrorResult(-1);
		src.Count -= req.ItemInfo.Count;
		_db.Updateable(src).UpdateColumns(x => new { x.Count }).ExecuteCommand();
		ItemDBInfo got = InventoryOps.Grant(_db, self, src.Type, src.Id, req.ItemInfo.Count);
		ItemStorageOutResponse res = new ItemStorageOutResponse();
		if (got != null) res.ItemInfo.Add(got);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ItemStorageUpdate(string data, string uid)
	{
		Parse(data, ItemStorageUpdateRequest.Parser);
		return ResultUtil.CreateResult(new ItemStorageUpdateResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult UseResourceItem(string data, string uid)
	{
		long self = long.Parse(uid);
		UseResourceItemRequest req = Parse(data, UseResourceItemRequest.Parser);
		if (req.UseCount <= 0) return ResultUtil.CreateErrorResult(-1);
		ItemInfoDao row = _db.Queryable<ItemInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.InvenIndex);
		// Recursos de uso (ResourceTable): tipo 2 = vale de traje, su magicValue es el traje que da.
		D.ResourceTable res0 = row == null ? null : TableReward.T("ResourceTable", D.ResourceTable.Parser).FirstOrDefault(x => x.Id == row.Id);
		if (row == null || row.Count < req.UseCount || res0 == null || res0.Type != 2 || res0.MagicValue == 0) return ResultUtil.CreateErrorResult(-1);
		row.Count -= req.UseCount;
		_db.Updateable(row).UpdateColumns(x => new { x.Count }).ExecuteCommand();

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		InventoryOps.GrantReward(_db, self, 11, res0.MagicValue, req.UseCount, bundle);
		return ResultUtil.CreateResult(new UseResourceItemResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult PingCheck(string data, string uid)
	{
		return ResultUtil.CreateResult(new PingCheckResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ClientCustomLog(string data, string uid)
	{
		return ResultUtil.CreateResult(new ClientCustomLogResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ChatSettingUpdate(string data, string uid)
	{
		long self = long.Parse(uid);
		ChatSettingUpdateRequest req = Parse(data, ChatSettingUpdateRequest.Parser);
		UserMiscStateDao st = EnsureMisc(self);
		st.ChatAutoTranslate = req.AutoTranslateFlag;
		st.ChatGlobalFlag = req.GlobalChatFlag;
		st.ChatVisualFlag = req.VisualFlag;
		_db.Updateable(st).UpdateColumns(x => new { x.ChatAutoTranslate, x.ChatGlobalFlag, x.ChatVisualFlag }).ExecuteCommand();
		return ResultUtil.CreateResult(new ChatSettingUpdateResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult RoomChatBlockAdd(string data, string uid)
	{
		long self = long.Parse(uid);
		RoomChatBlockAddRequest req = Parse(data, RoomChatBlockAddRequest.Parser);
		if (req.TargetOwnerIndex <= 0 || req.TargetOwnerIndex == self) return ResultUtil.CreateErrorResult(-1);
		if (!_db.Queryable<RoomChatBlockDao>().Any(x => x.Uid == self && x.TargetUid == req.TargetOwnerIndex))
			_db.Insertable(new RoomChatBlockDao { Uid = self, TargetUid = req.TargetOwnerIndex }).ExecuteCommand();
		return ResultUtil.CreateResult(new RoomChatBlockAddResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult RoomChatBlockRemove(string data, string uid)
	{
		long self = long.Parse(uid);
		RoomChatBlockRemoveRequest req = Parse(data, RoomChatBlockRemoveRequest.Parser);
		_db.Deleteable<RoomChatBlockDao>().Where(x => x.Uid == self && x.TargetUid == req.TargetOwnerIndex).ExecuteCommand();
		return ResultUtil.CreateResult(new RoomChatBlockRemoveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult RoomChatReport(string data, string uid)
	{
		Parse(data, RoomChatReportRequest.Parser);
		return ResultUtil.CreateResult(new RoomChatReportResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ReportUser(string data, string uid)
	{
		Parse(data, ReportUserRequest.Parser);
		return ResultUtil.CreateResult(new ReportUserResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult LikeUser(string data, string uid)
	{
		long self = long.Parse(uid);
		LikeUserRequest req = Parse(data, LikeUserRequest.Parser);
		if (req.TargetOwnerIndex <= 0 || req.TargetOwnerIndex == self) return ResultUtil.CreateErrorResult(-1);
		if (!ClaimOnce(self, $"likeuser:{req.TargetOwnerIndex}:{DateTime.UtcNow:yyyyMMdd}")) return ResultUtil.CreateErrorResult(-1);
		return ResultUtil.CreateResult(new LikeUserResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult JpUser(string data, string uid)
	{
		long self = long.Parse(uid);
		JpUserRequest req = Parse(data, JpUserRequest.Parser);
		UserMiscStateDao st = EnsureMisc(self);
		st.JpBirthDate = req.Year * 10000 + req.Month * 100 + req.Day;
		_db.Updateable(st).UpdateColumns(x => new { x.JpBirthDate }).ExecuteCommand();
		return ResultUtil.CreateResult(new JpUserResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult JpUserInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		UserMiscStateDao st = EnsureMisc(self);
		return ResultUtil.CreateResult(new JpUserInfoResponse { DateOfBirth = st.JpBirthDate, AccumulatedPaymentAmount = 0 });
	}

	[BatchEndpoint(null)]
	public GameActionResult LeaveUser(string data, string uid)
	{
		long self = long.Parse(uid);
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		long unreg = ResetTimes.NowMs() + 7L * 86400_000L;
		if (u != null)
		{
			u.UnregDate = unreg;
			_db.Updateable(u).UpdateColumns(x => new { x.UnregDate }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new LeaveUserResponse { UnregDate = unreg });
	}

	[BatchEndpoint(null)]
	public GameActionResult CancelLeaveUser(string data, string uid)
	{
		long self = long.Parse(uid);
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		if (u != null)
		{
			u.UnregDate = 0;
			_db.Updateable(u).UpdateColumns(x => new { x.UnregDate }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new CancelLeaveUserResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult LogoutUser(string data, string uid)
	{
		return ResultUtil.CreateResult(new LogoutUserResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult PlatformLogin(string data, string uid)
	{
		long self = long.Parse(uid);
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		return ResultUtil.CreateResult(new PlatformLoginResponse
		{
			UserInfo = (u != null) ? ToUserDb(u) : new UserDBInfo { OwnerIndex = self }
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult SelectPlatformOtherData(string data, string uid)
	{
		long self = long.Parse(uid);
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		UserDBInfo info = (u != null) ? ToUserDb(u) : new UserDBInfo { OwnerIndex = self };
		return ResultUtil.CreateResult(new SelectPlatformOtherDataResponse { PlatformUserInfo = info, GuestUserInfo = info });
	}

	[BatchEndpoint(null)]
	public GameActionResult UserLevelReward(string data, string uid)
	{
		long self = long.Parse(uid);
		UserLevelRewardRequest req = Parse(data, UserLevelRewardRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		int granted = 0;
		// Recompensas de nivel de cuenta: el nivel sale de la experiencia de los logros (AchievementLevelTable) y se cobran
		// en orden a partir del último cobrado (LevelReward), que es lo que mira el juego.
		UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		if (user == null) return ResultUtil.CreateErrorResult(-1);
		int myLevel = AchievementProgress.Level(user.Exp);
		foreach (int lvl in req.Id.Distinct().OrderBy(x => x))
		{
			D.AchievementLevelTable lv = TableReward.T("AchievementLevelTable", D.AchievementLevelTable.Parser).FirstOrDefault(x => x.Id == lvl);
			if (lv == null || lvl > myLevel || lvl != user.LevelReward + 1) continue;
			user.LevelReward = lvl;
			_db.Updateable(user).UpdateColumns(x => new { x.LevelReward }).ExecuteCommand();
			TableReward.Give(_db, self, lv.RewardType, lv.RewardId, lv.RewardCount, bundle);
			granted++;
		}
		if (granted == 0) return ResultUtil.CreateErrorResult(-1);
		return ResultUtil.CreateResult(new UserLevelRewardResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult UserRelayInfoUpdate(string data, string uid)
	{
		return ResultUtil.CreateResult(new UserRelayInfoUpdateResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult PrestigeSkinSet(string data, string uid)
	{
		long self = long.Parse(uid);
		PrestigeSkinSetRequest req = Parse(data, PrestigeSkinSetRequest.Parser);
		int cid = req.PrestigeSkinInfo?.CostumeId ?? 0;
		int did = req.PrestigeSkinInfo?.CostumeDesignId ?? 0;
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		if (u != null && cid > 0)
		{
			u.PortraitCostumeId = cid;
			_db.Updateable(u).UpdateColumns(x => new { x.PortraitCostumeId }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new PrestigeSkinSetResponse
		{
			PortraitCostumeId = u?.PortraitCostumeId ?? cid,
			PortraitCostumeDesignId = did
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult ContentOpen(string data, string uid)
	{
		long self = long.Parse(uid);
		ContentOpenRequest req = Parse(data, ContentOpenRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		ClaimOnce(self, $"contentopen:{req.Type}");
		int groupId = (int)req.Type;
		_logger.LogInformation("ContentOpen: uid={Uid} type={Type}", self, groupId);
		var rows = DesignCache.Get("ContentOpenTable", D.ContentOpenTable.Parser)
			.Where(x => x.GroupId == groupId && x.TicketId > 0)
			.ToList();
		foreach (var row in rows)
		{
			bool has = _db.Queryable<ItemSpecialInfoDao>().Any(x => x.Uid == self && x.Id == row.TicketId && x.Type == 19)
				|| _db.Queryable<ItemInfoDao>().Any(x => x.Uid == self && x.Id == row.TicketId && x.Type == 19);
			if (!has)
			{
				long idx = _db.Insertable(new ItemSpecialInfoDao
				{
					Uid = self,
					Id = row.TicketId,
					Type = 19,
					Count = 1,
					ExpiryTime = 0L
				}).ExecuteReturnIdentity();
				bundle.ItemInfo.Add(new ItemDBInfo
				{
					InvenIndex = idx + ItemSpecialInfoDao.InvenIndexOffset,
					Id = row.TicketId,
					Type = 19,
					Count = 1
				});
			}
		}
		return ResultUtil.CreateResult(new ContentOpenResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult StressCheat(string data, string uid)
	{
		return ResultUtil.CreateResult(new StressCheatResponse());
	}
}
