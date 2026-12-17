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
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Services.Game;

// MyRoom (2.40.16): salas, expansión, decoración, presets, tienda, likes y búsqueda social.
public class GameMyRoomService : IGameMyRoomService, IBatchEndpointService
{
	private const int TypeMyRoomItem = 27;

	private readonly ISqlSugarClient _db;

	private readonly ILogger<GameMyRoomService> _logger;

	public GameMyRoomService(ISqlSugarClient db, ILogger<GameMyRoomService> logger)
	{
		_db = db;
		_logger = logger;
	}

	// ---------- utilidades ----------

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private static int CurrentMonthKey()
	{
		DateTime now = DateTime.UtcNow;
		return now.Year * 100 + now.Month;
	}

	private static int CurrentDayKey()
	{
		DateTime now = DateTime.UtcNow;
		return now.Year * 10000 + now.Month * 100 + now.Day;
	}

	private static D.MyRoomDefaultTable GetDefaultConfig()
	{
		return DesignCache.Get("MyRoomDefaultTable", D.MyRoomDefaultTable.Parser).FirstOrDefault()
			?? new D.MyRoomDefaultTable
			{
				MyPresetMaxCount = 10,
				UserPresetMaxCount = 10,
				OtherPlayerListCount = 10
			};
	}

	private static List<D.MyRoomExpandTable> GetExpandTable()
	{
		return DesignCache.Get("MyRoomExpandTable", D.MyRoomExpandTable.Parser);
	}

	private static List<D.MyRoomItemShopTable> GetShopTable()
	{
		return DesignCache.Get("MyRoomItemShopTable", D.MyRoomItemShopTable.Parser);
	}

	private MyRoomStateDao EnsureState(long uid)
	{
		MyRoomStateDao state = _db.Queryable<MyRoomStateDao>().First(x => x.Uid == uid);
		int month = CurrentMonthKey();
		if (state == null)
		{
			state = new MyRoomStateDao
			{
				Uid = uid,
				PrimaryRoomId = 1,
				AllowScopeType = (int)Define_MyRoomShareScopeType.MrsstAll,
				TotalLikeCount = 0,
				MonthlyLikeCount = 0,
				LikeMonthKey = month,
				LastLikeDate = 0
			};
			state.Index = _db.Insertable(state).ExecuteReturnIdentity();
		}
		else if (state.LikeMonthKey != month)
		{
			state.LikeMonthKey = month;
			state.MonthlyLikeCount = 0;
			_db.Updateable(state).UpdateColumns(x => new { x.LikeMonthKey, x.MonthlyLikeCount }).ExecuteCommand();
		}
		return state;
	}

	private List<MyRoomRoomDao> EnsureDefaultRooms(long uid)
	{
		List<MyRoomRoomDao> existing = _db.Queryable<MyRoomRoomDao>().Where(x => x.Uid == uid).OrderBy(x => x.RoomId).ToList();
		HashSet<int> owned = new HashSet<int>(existing.Select(x => x.RoomId));
		List<D.MyRoomExpandTable> defaults = GetExpandTable().Where(x => x.DefaultRoom == 1).OrderBy(x => x.Id).ToList();
		if (defaults.Count == 0)
		{
			defaults = new List<D.MyRoomExpandTable>
			{
				new D.MyRoomExpandTable { Id = 1, DefaultRoom = 1 },
				new D.MyRoomExpandTable { Id = 2, DefaultRoom = 1 },
				new D.MyRoomExpandTable { Id = 3, DefaultRoom = 1 }
			};
		}

		bool added = false;
		foreach (D.MyRoomExpandTable row in defaults)
		{
			if (!owned.Contains(row.Id))
			{
				MyRoomRoomDao room = new MyRoomRoomDao
				{
					Uid = uid,
					RoomId = row.Id,
					Name = "",
					IsHidden = false,
					DataBase64 = ""
				};
				room.Index = _db.Insertable(room).ExecuteReturnIdentity();
				existing.Add(room);
				owned.Add(row.Id);
				added = true;
			}
		}

		if (added)
		{
			existing = existing.OrderBy(x => x.RoomId).ToList();
		}
		return existing;
	}

	private static MyRoomDBInfo DecodeRoom(MyRoomRoomDao dao)
	{
		MyRoomDBInfo info = new MyRoomDBInfo();
		if (!string.IsNullOrEmpty(dao.DataBase64))
		{
			try
			{
				info = MyRoomDBInfo.Parser.ParseFrom(Convert.FromBase64String(dao.DataBase64));
			}
			catch
			{
				info = new MyRoomDBInfo();
			}
		}
		info.Id = dao.RoomId;
		info.Name = dao.Name ?? "";
		info.IsHidden = dao.IsHidden;
		return info;
	}

	private static string EncodeRoom(MyRoomDBInfo info)
	{
		return (info == null) ? "" : Convert.ToBase64String(info.ToByteArray());
	}

	private static MyRoomPresetDBInfo DecodePreset(MyRoomPresetDao dao)
	{
		MyRoomPresetDBInfo info = new MyRoomPresetDBInfo();
		if (!string.IsNullOrEmpty(dao.DataBase64))
		{
			try
			{
				info = MyRoomPresetDBInfo.Parser.ParseFrom(Convert.FromBase64String(dao.DataBase64));
			}
			catch
			{
				info = new MyRoomPresetDBInfo();
			}
		}
		info.Slot = dao.Slot;
		info.Name = dao.Name ?? "";
		return info;
	}

	private static string EncodePreset(MyRoomPresetDBInfo info)
	{
		return (info == null) ? "" : Convert.ToBase64String(info.ToByteArray());
	}

	// Recalcula UseCount en ItemInfo (objetos MyRoom) y UseMyRoomCount en CostumeInfo según las salas guardadas.
	private void SyncPlacementUseCounts(long uid, List<MyRoomRoomDao> rooms)
	{
		Dictionary<long, int> itemUses = new Dictionary<long, int>();
		Dictionary<long, int> costumeUses = new Dictionary<long, int>();
		foreach (MyRoomRoomDao r in rooms)
		{
			MyRoomDBInfo decoded = DecodeRoom(r);
			foreach (MyRoomItemPositionInfo pos in decoded.MyRoomPositionInfo)
			{
				if (pos.InvenIndex <= 0)
				{
					continue;
				}
				if (pos.ObjectType == (int)Define_MyRoomItemObejctType.MriotCostume)
				{
					costumeUses[pos.InvenIndex] = costumeUses.TryGetValue(pos.InvenIndex, out var c) ? (c + 1) : 1;
				}
				else if (pos.ObjectType == (int)Define_MyRoomItemObejctType.MriotDefault)
				{
					itemUses[pos.InvenIndex] = itemUses.TryGetValue(pos.InvenIndex, out var c) ? (c + 1) : 1;
				}
			}
		}

		List<ItemInfoDao> myRoomItems = _db.Queryable<ItemInfoDao>().Where(x => x.Uid == uid && x.Type == TypeMyRoomItem).ToList();
		foreach (ItemInfoDao item in myRoomItems)
		{
			int used = itemUses.TryGetValue(item.InvenIndex, out var c) ? c : 0;
			if (item.UseCount != used)
			{
				item.UseCount = used;
				_db.Updateable(item).UpdateColumns(x => new { x.UseCount }).ExecuteCommand();
			}
		}

		List<CostumeInfoDao> costumes = _db.Queryable<CostumeInfoDao>().Where(x => x.Uid == uid).ToList();
		foreach (CostumeInfoDao costume in costumes)
		{
			int used = costumeUses.TryGetValue(costume.InvenIndex, out var c) ? c : 0;
			if (costume.UseMyRoomCount != used)
			{
				costume.UseMyRoomCount = used;
				_db.Updateable(costume).UpdateColumns(x => new { x.UseMyRoomCount }).ExecuteCommand();
			}
		}
	}

	private MyRoomUserInfo BuildMyRoomUserInfo(long viewerUid, long targetUid, bool includeAllRooms)
	{
		UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == targetUid);
		if (user == null)
		{
			return null;
		}
		MyRoomStateDao state = EnsureState(targetUid);
		List<MyRoomRoomDao> rooms = EnsureDefaultRooms(targetUid);
		bool isSelf = viewerUid == targetUid;

		MyRoomUserInfo info = new MyRoomUserInfo
		{
			OwnerIndex = user.OwnerIndex,
			UserId = user.UserId ?? "",
			PortraitCostumeId = user.PortraitCostumeId,
			PortraitCostumeDesignId = 0,
			PrimaryMyRoomId = state.PrimaryRoomId,
			MyRoomLikeCount = state.TotalLikeCount,
			MyRoomLikeDate = state.LastLikeDate,
			AllowScopeType = (Define_MyRoomShareScopeType)state.AllowScopeType
		};

		if (!isSelf)
		{
			MyRoomLikeLogDao lastLike = _db.Queryable<MyRoomLikeLogDao>()
				.Where(x => x.Uid == viewerUid && x.TargetUid == targetUid)
				.OrderByDescending(x => x.LikeDate)
				.First();
			if (lastLike != null)
			{
				info.MyRoomLikeDate = lastLike.LikeDate;
			}
		}

		foreach (MyRoomRoomDao roomDao in rooms)
		{
			if (!isSelf && roomDao.IsHidden)
			{
				continue;
			}
			if (!isSelf && !includeAllRooms && roomDao.RoomId != state.PrimaryRoomId)
			{
				continue;
			}
			info.MyRoom.Add(DecodeRoom(roomDao));
		}

		// Si el visitante pidió solo la principal y estaba oculta, devolvemos la primera visible.
		if (!isSelf && info.MyRoom.Count == 0)
		{
			MyRoomRoomDao firstVisible = rooms.FirstOrDefault(x => !x.IsHidden);
			if (firstVisible != null)
			{
				info.MyRoom.Add(DecodeRoom(firstVisible));
			}
		}

		List<ItemInfoDao> myRoomItems = _db.Queryable<ItemInfoDao>().Where(x => x.Uid == targetUid && x.Type == TypeMyRoomItem && x.Count > 0).ToList();
		foreach (ItemInfoDao item in myRoomItems)
		{
			info.ItemInfo.Add(InventoryOps.ToDb(item));
		}

		List<CostumeInfoDao> costumes = _db.Queryable<CostumeInfoDao>().Where(x => x.Uid == targetUid).ToList();
		foreach (CostumeInfoDao c in costumes)
		{
			info.CostumeInfo.Add(new CostumeDBInfo
			{
				InvenIndex = c.InvenIndex,
				Id = c.Id,
				Level = c.Level,
				UseChar = c.UseChar ?? 0,
				SortId = c.SortId ?? 0,
				UseMyRoomCount = c.UseMyRoomCount ?? 0
			});
		}

		List<MyRoomItemInfoDao> trophies = _db.Queryable<MyRoomItemInfoDao>().Where(x => x.Uid == targetUid).ToList();
		foreach (MyRoomItemInfoDao t in trophies)
		{
			info.TrophyInfo.Add(new MyRoomTrophyDBInfo
			{
				InvenIndex = t.InvenIndex,
				Id = t.Id,
				ContentsType = t.Type,
				Season = 1,
				UseCount = 0
			});
		}

		return info;
	}

	private static bool SelectPriceOption(D.MyRoomItemShopTable shop, ItemDBInfo useItem, out int priceType, out int priceId, out long priceCount)
	{
		priceType = 0;
		priceId = 0;
		priceCount = 0;
		int options = Math.Min(shop.PriceType.Count, shop.PriceCount.Count);
		if (options == 0)
		{
			return true;
		}
		int chosen = -1;
		if (useItem != null && useItem.Type > 0)
		{
			for (int i = 0; i < options; i++)
			{
				int pid = (i < shop.PriceId.Count) ? shop.PriceId[i] : 0;
				if (shop.PriceType[i] == useItem.Type && (pid == useItem.Id || pid == 0))
				{
					chosen = i;
					break;
				}
			}
			if (chosen < 0)
			{
				return false;
			}
		}
		else
		{
			chosen = 0;
		}
		priceType = shop.PriceType[chosen];
		priceId = (chosen < shop.PriceId.Count) ? shop.PriceId[chosen] : 0;
		priceCount = shop.PriceCount[chosen];
		return true;
	}

	private bool CanVisit(long viewerUid, long targetUid)
	{
		if (viewerUid == targetUid)
		{
			return true;
		}
		MyRoomStateDao state = EnsureState(targetUid);
		switch ((Define_MyRoomShareScopeType)state.AllowScopeType)
		{
		case Define_MyRoomShareScopeType.MrsstAll:
			return true;
		case Define_MyRoomShareScopeType.MrsstNotAllowed:
			return false;
		case Define_MyRoomShareScopeType.MrsstFriend:
			return _db.Queryable<FriendInfoListDao>().Any(x => x.Uid == targetUid && x.FriendUid == viewerUid);
		case Define_MyRoomShareScopeType.MrsstGuild:
		{
			GuildUserInfoDao g1 = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == targetUid);
			GuildUserInfoDao g2 = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == viewerUid);
			return g1 != null && g2 != null && g1.GuildId > 0 && g1.GuildId == g2.GuildId;
		}
		case Define_MyRoomShareScopeType.MrsstFriendGuild:
		{
			if (_db.Queryable<FriendInfoListDao>().Any(x => x.Uid == targetUid && x.FriendUid == viewerUid))
			{
				return true;
			}
			GuildUserInfoDao g1 = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == targetUid);
			GuildUserInfoDao g2 = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == viewerUid);
			return g1 != null && g2 != null && g1.GuildId > 0 && g1.GuildId == g2.GuildId;
		}
		default:
			return true;
		}
	}

	// ---------- endpoints (19) ----------

	[BatchEndpoint(null)]
	public GameActionResult MyRoomUserInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomUserInfoRequest req = Parse(data, MyRoomUserInfoRequest.Parser);
		long target = (req.TargetOwnerIndex > 0) ? req.TargetOwnerIndex : self;

		if (target != self && !CanVisit(self, target))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		MyRoomUserInfo info = BuildMyRoomUserInfo(self, target, req.All || target == self);
		if (info == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		return ResultUtil.CreateResult(new MyRoomUserInfoResponse
		{
			RoomInfo = info,
			SyncUseCount = (target == self)
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomExpand(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomExpandRequest req = Parse(data, MyRoomExpandRequest.Parser);
		EnsureState(self);
		List<MyRoomRoomDao> rooms = EnsureDefaultRooms(self);

		D.MyRoomExpandTable expand = GetExpandTable().FirstOrDefault(x => x.Id == req.Id);
		if (expand == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (rooms.Any(x => x.RoomId == req.Id))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (expand.PriceType != 0 && expand.PriceCount > 0)
		{
			InventoryOps.SpendResult spend = InventoryOps.Spend(_db, self, expand.PriceType, expand.PriceId, expand.PriceCount);
			if (!spend.Ok)
			{
				return ResultUtil.CreateErrorResult(-1);
			}
			bundle.ItemInfo.AddRange(spend.Changed);
		}

		MyRoomRoomDao created = new MyRoomRoomDao
		{
			Uid = self,
			RoomId = req.Id,
			Name = "",
			IsHidden = false,
			DataBase64 = ""
		};
		created.Index = _db.Insertable(created).ExecuteReturnIdentity();

		UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		if (user != null)
		{
			user.MyRoomSlot = rooms.Count + 1;
			_db.Updateable(user).UpdateColumns(x => new { x.MyRoomSlot }).ExecuteCommand();
		}

		return ResultUtil.CreateResult(new MyRoomExpandResponse
		{
			RewardInfoBundle = bundle,
			MyRoom = DecodeRoom(created)
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomSave(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomSaveRequest req = Parse(data, MyRoomSaveRequest.Parser);
		EnsureState(self);
		List<MyRoomRoomDao> rooms = EnsureDefaultRooms(self);
		Dictionary<int, MyRoomRoomDao> byId = rooms.ToDictionary(x => x.RoomId);
		Dictionary<int, D.MyRoomExpandTable> expandById = GetExpandTable().ToDictionary(x => x.Id);

		// Validación previa de salas y límites de la tabla MyRoomExpandTable.
		foreach (MyRoomDBInfo incoming in req.RoomInfo)
		{
			if (!byId.ContainsKey(incoming.Id))
			{
				return ResultUtil.CreateErrorResult(-1);
			}
			if (expandById.TryGetValue(incoming.Id, out D.MyRoomExpandTable lim))
			{
				int charCount = incoming.MyRoomPositionInfo.Count(p => p.ObjectType == (int)Define_MyRoomItemObejctType.MriotCostume);
				int objCount = incoming.MyRoomPositionInfo.Count(p => p.ObjectType != (int)Define_MyRoomItemObejctType.MriotCostume);
				if (lim.CharLimitCount > 0 && charCount > lim.CharLimitCount)
				{
					return ResultUtil.CreateErrorResult(-1);
				}
				if (lim.ObjectLimitCount > 0 && objCount > lim.ObjectLimitCount + lim.CarpetLimitCount + 2)
				{
					// Se añade margen de +2 por skins de pared/suelo que comparten lista de posiciones.
					return ResultUtil.CreateErrorResult(-1);
				}
			}
		}

		foreach (MyRoomDBInfo incoming in req.RoomInfo)
		{
			MyRoomRoomDao dao = byId[incoming.Id];
			if (!string.IsNullOrEmpty(incoming.Name))
			{
				dao.Name = incoming.Name;
			}
			dao.IsHidden = incoming.IsHidden;
			dao.DataBase64 = EncodeRoom(incoming);
			_db.Updateable(dao).ExecuteCommand();
		}

		SyncPlacementUseCounts(self, rooms);
		return ResultUtil.CreateResult(new MyRoomSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomNameChange(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomNameChangeRequest req = Parse(data, MyRoomNameChangeRequest.Parser);
		EnsureDefaultRooms(self);
		MyRoomRoomDao room = _db.Queryable<MyRoomRoomDao>().First(x => x.Uid == self && x.RoomId == req.Id);
		if (room == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		string name = (req.Name ?? "").Trim();
		if (name.Length > 50)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		room.Name = name;
		MyRoomDBInfo decoded = DecodeRoom(room);
		decoded.Name = name;
		room.DataBase64 = EncodeRoom(decoded);
		_db.Updateable(room).ExecuteCommand();
		return ResultUtil.CreateResult(new MyRoomNameChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomHide(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomHideRequest req = Parse(data, MyRoomHideRequest.Parser);
		EnsureDefaultRooms(self);
		MyRoomRoomDao room = _db.Queryable<MyRoomRoomDao>().First(x => x.Uid == self && x.RoomId == req.Id);
		if (room == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		room.IsHidden = req.IsHidden;
		MyRoomDBInfo decoded = DecodeRoom(room);
		decoded.IsHidden = req.IsHidden;
		room.DataBase64 = EncodeRoom(decoded);
		_db.Updateable(room).ExecuteCommand();
		return ResultUtil.CreateResult(new MyRoomHideResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomMove(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomMoveRequest req = Parse(data, MyRoomMoveRequest.Parser);
		EnsureDefaultRooms(self);
		if (req.Id == req.TargetId)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		MyRoomRoomDao src = _db.Queryable<MyRoomRoomDao>().First(x => x.Uid == self && x.RoomId == req.Id);
		MyRoomRoomDao dst = _db.Queryable<MyRoomRoomDao>().First(x => x.Uid == self && x.RoomId == req.TargetId);
		if (src == null || dst == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		// Intercambia el contenido de ambas salas y mantiene actualizada la sala principal si corresponde.
		(src.Name, dst.Name) = (dst.Name, src.Name);
		(src.IsHidden, dst.IsHidden) = (dst.IsHidden, src.IsHidden);
		(src.DataBase64, dst.DataBase64) = (dst.DataBase64, src.DataBase64);

		MyRoomDBInfo srcDecoded = DecodeRoom(src);
		src.DataBase64 = EncodeRoom(srcDecoded);
		MyRoomDBInfo dstDecoded = DecodeRoom(dst);
		dst.DataBase64 = EncodeRoom(dstDecoded);

		_db.Updateable(src).ExecuteCommand();
		_db.Updateable(dst).ExecuteCommand();

		MyRoomStateDao state = EnsureState(self);
		if (state.PrimaryRoomId == req.Id)
		{
			state.PrimaryRoomId = req.TargetId;
			_db.Updateable(state).UpdateColumns(x => new { x.PrimaryRoomId }).ExecuteCommand();
		}
		else if (state.PrimaryRoomId == req.TargetId)
		{
			state.PrimaryRoomId = req.Id;
			_db.Updateable(state).UpdateColumns(x => new { x.PrimaryRoomId }).ExecuteCommand();
		}

		return ResultUtil.CreateResult(new MyRoomMoveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomPrimaryChange(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomPrimaryChangeRequest req = Parse(data, MyRoomPrimaryChangeRequest.Parser);
		EnsureDefaultRooms(self);
		if (!_db.Queryable<MyRoomRoomDao>().Any(x => x.Uid == self && x.RoomId == req.ChangeId))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		MyRoomStateDao state = EnsureState(self);
		state.PrimaryRoomId = req.ChangeId;
		_db.Updateable(state).UpdateColumns(x => new { x.PrimaryRoomId }).ExecuteCommand();
		return ResultUtil.CreateResult(new MyRoomPrimaryChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomShareOptionUpdate(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomShareOptionUpdateRequest req = Parse(data, MyRoomShareOptionUpdateRequest.Parser);
		MyRoomStateDao state = EnsureState(self);
		state.AllowScopeType = (int)req.AllowScopeType;
		_db.Updateable(state).UpdateColumns(x => new { x.AllowScopeType }).ExecuteCommand();
		return ResultUtil.CreateResult(new MyRoomShareOptionUpdateResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomLike(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomLikeRequest req = Parse(data, MyRoomLikeRequest.Parser);
		if (req.TargetOwnerIndex <= 0 || req.TargetOwnerIndex == self)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (!_db.Queryable<UserInfoDao>().Any(x => x.OwnerIndex == req.TargetOwnerIndex))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (!CanVisit(self, req.TargetOwnerIndex))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		int dayKey = CurrentDayKey();
		if (_db.Queryable<MyRoomLikeLogDao>().Any(x => x.Uid == self && x.TargetUid == req.TargetOwnerIndex && x.DayKey == dayKey))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		long nowMs = ResetTimes.NowMs();
		MyRoomStateDao targetState = EnsureState(req.TargetOwnerIndex);
		targetState.TotalLikeCount += 1;
		targetState.MonthlyLikeCount += 1;
		targetState.LastLikeDate = nowMs;
		_db.Updateable(targetState).UpdateColumns(x => new { x.TotalLikeCount, x.MonthlyLikeCount, x.LastLikeDate }).ExecuteCommand();

		_db.Insertable(new MyRoomLikeLogDao
		{
			Uid = self,
			TargetUid = req.TargetOwnerIndex,
			DayKey = dayKey,
			LikeDate = nowMs
		}).ExecuteCommand();

		return ResultUtil.CreateResult(new MyRoomLikeResponse
		{
			MonthlyCount = targetState.MonthlyLikeCount,
			TotalCount = targetState.TotalLikeCount,
			Date = nowMs
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomPresetInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		List<MyRoomPresetDao> rows = _db.Queryable<MyRoomPresetDao>().Where(x => x.Uid == self).OrderBy(x => x.Slot).ToList();
		MyRoomPresetInfoResponse res = new MyRoomPresetInfoResponse();
		foreach (MyRoomPresetDao row in rows)
		{
			if (row.PresetType == (int)Define_MyRoomPresetType.MrpstUser)
			{
				res.UserPresetList.Add(DecodePreset(row));
			}
			else
			{
				res.MyPresetList.Add(DecodePreset(row));
			}
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomPresetSave(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomPresetSaveRequest req = Parse(data, MyRoomPresetSaveRequest.Parser);
		if (req.PresetInfo == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		bool isUserPreset = req.SourceOwnerIndex > 0 && req.SourceOwnerIndex != self;
		int presetType = isUserPreset ? (int)Define_MyRoomPresetType.MrpstUser : (int)Define_MyRoomPresetType.MrpstMy;
		D.MyRoomDefaultTable cfg = GetDefaultConfig();
		int maxSlots = isUserPreset ? Math.Max(1, cfg.UserPresetMaxCount) : Math.Max(1, cfg.MyPresetMaxCount);
		if (req.PresetInfo.Slot < 1 || req.PresetInfo.Slot > maxSlots)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		MyRoomPresetDao existing = _db.Queryable<MyRoomPresetDao>().First(x => x.Uid == self && x.PresetType == presetType && x.Slot == req.PresetInfo.Slot);
		string encoded = EncodePreset(req.PresetInfo);
		if (existing == null)
		{
			_db.Insertable(new MyRoomPresetDao
			{
				Uid = self,
				PresetType = presetType,
				Slot = req.PresetInfo.Slot,
				Name = req.PresetInfo.Name ?? "",
				DataBase64 = encoded
			}).ExecuteCommand();
		}
		else
		{
			existing.Name = req.PresetInfo.Name ?? "";
			existing.DataBase64 = encoded;
			_db.Updateable(existing).ExecuteCommand();
		}

		return ResultUtil.CreateResult(new MyRoomPresetSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomPresetNameChange(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomPresetNameChangeRequest req = Parse(data, MyRoomPresetNameChangeRequest.Parser);
		int presetType = (int)req.PresetType;
		MyRoomPresetDao existing = _db.Queryable<MyRoomPresetDao>().First(x => x.Uid == self && x.PresetType == presetType && x.Slot == req.Slot);
		if (existing == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		string name = (req.Name ?? "").Trim();
		if (name.Length > 50)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		existing.Name = name;
		MyRoomPresetDBInfo decoded = DecodePreset(existing);
		decoded.Name = name;
		existing.DataBase64 = EncodePreset(decoded);
		_db.Updateable(existing).ExecuteCommand();
		return ResultUtil.CreateResult(new MyRoomPresetNameChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomPresetDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomPresetDeleteRequest req = Parse(data, MyRoomPresetDeleteRequest.Parser);
		int presetType = (int)req.PresetType;
		int deleted = _db.Deleteable<MyRoomPresetDao>().Where(x => x.Uid == self && x.PresetType == presetType && x.Slot == req.Slot).ExecuteCommand();
		if (deleted == 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		return ResultUtil.CreateResult(new MyRoomPresetDeleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomShopInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		List<MyRoomShopBuyDao> rows = _db.Queryable<MyRoomShopBuyDao>().Where(x => x.Uid == self).ToList();
		MyRoomShopInfoResponse res = new MyRoomShopInfoResponse();
		foreach (MyRoomShopBuyDao row in rows)
		{
			res.ShopBuyInfo.Add(new MyRoomShopDBInfo
			{
				Id = row.ShopId,
				BuyCount = row.BuyCount
			});
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomShopBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomShopBuyRequest req = Parse(data, MyRoomShopBuyRequest.Parser);
		if (req.ItemCount <= 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		D.MyRoomItemShopTable shop = GetShopTable().FirstOrDefault(x => x.Id == req.Id);
		if (shop == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		MyRoomShopBuyDao buy = _db.Queryable<MyRoomShopBuyDao>().First(x => x.Uid == self && x.ShopId == req.Id);
		int bought = buy?.BuyCount ?? 0;
		if (shop.BuyMaxCount > 0 && bought + req.ItemCount > shop.BuyMaxCount)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		if (!SelectPriceOption(shop, req.UseItemInfo, out int priceType, out int priceId, out long unitPrice))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		long totalPrice = unitPrice * req.ItemCount;
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (priceType != 0 && totalPrice > 0)
		{
			InventoryOps.SpendResult spend = InventoryOps.Spend(_db, self, priceType, priceId, totalPrice);
			if (!spend.Ok)
			{
				return ResultUtil.CreateErrorResult(-1);
			}
			bundle.ItemInfo.AddRange(spend.Changed);
		}

		int grantCount = Math.Max(1, shop.ElementCount) * req.ItemCount;
		InventoryOps.GrantReward(_db, self, shop.ElementType, shop.ElementId, grantCount, bundle);

		if (buy == null)
		{
			_db.Insertable(new MyRoomShopBuyDao { Uid = self, ShopId = req.Id, BuyCount = req.ItemCount }).ExecuteCommand();
		}
		else
		{
			buy.BuyCount += req.ItemCount;
			_db.Updateable(buy).ExecuteCommand();
		}

		return ResultUtil.CreateResult(new MyRoomShopBuyResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomShopMultiBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomShopMultiBuyRequest req = Parse(data, MyRoomShopMultiBuyRequest.Parser);
		if (req.ItemInfo.Count == 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		Dictionary<int, D.MyRoomItemShopTable> shopById = GetShopTable().ToDictionary(x => x.Id);
		Dictionary<int, int> currentBought = _db.Queryable<MyRoomShopBuyDao>()
			.Where(x => x.Uid == self)
			.ToList()
			.ToDictionary(x => x.ShopId, x => x.BuyCount);

		Dictionary<int, int> pendingBought = new Dictionary<int, int>(currentBought);
		Dictionary<(int type, int id), long> totalCost = new Dictionary<(int type, int id), long>();
		List<(D.MyRoomItemShopTable shop, int count)> plan = new List<(D.MyRoomItemShopTable, int)>();

		// Validación atómica: primero verificamos límites y saldo acumulado antes de cobrar nada.
		foreach (MyRoomShopItemInfo item in req.ItemInfo)
		{
			if (item.ItemCount <= 0 || !shopById.TryGetValue(item.Id, out D.MyRoomItemShopTable shop))
			{
				return ResultUtil.CreateErrorResult(-1);
			}
			int already = pendingBought.TryGetValue(item.Id, out var b) ? b : 0;
			if (shop.BuyMaxCount > 0 && already + item.ItemCount > shop.BuyMaxCount)
			{
				return ResultUtil.CreateErrorResult(-1);
			}
			pendingBought[item.Id] = already + item.ItemCount;

			if (!SelectPriceOption(shop, item.UseItemInfo, out int priceType, out int priceId, out long unitPrice))
			{
				return ResultUtil.CreateErrorResult(-1);
			}
			if (priceType != 0 && unitPrice > 0)
			{
				var key = (priceType, priceId);
				totalCost[key] = (totalCost.TryGetValue(key, out var cur) ? cur : 0) + unitPrice * item.ItemCount;
			}
			plan.Add((shop, item.ItemCount));
		}

		foreach (KeyValuePair<(int type, int id), long> c in totalCost)
		{
			if (InventoryOps.GetBalance(_db, self, c.Key.type, c.Key.id) < c.Value)
			{
				return ResultUtil.CreateErrorResult(-1);
			}
		}

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		foreach (KeyValuePair<(int type, int id), long> c in totalCost)
		{
			bundle.ItemInfo.AddRange(InventoryOps.Spend(_db, self, c.Key.type, c.Key.id, c.Value).Changed);
		}

		foreach ((D.MyRoomItemShopTable shop, int count) entry in plan)
		{
			int grantCount = Math.Max(1, entry.shop.ElementCount) * entry.count;
			InventoryOps.GrantReward(_db, self, entry.shop.ElementType, entry.shop.ElementId, grantCount, bundle);

			MyRoomShopBuyDao buy = _db.Queryable<MyRoomShopBuyDao>().First(x => x.Uid == self && x.ShopId == entry.shop.Id);
			if (buy == null)
			{
				_db.Insertable(new MyRoomShopBuyDao { Uid = self, ShopId = entry.shop.Id, BuyCount = entry.count }).ExecuteCommand();
			}
			else
			{
				buy.BuyCount += entry.count;
				_db.Updateable(buy).ExecuteCommand();
			}
		}

		return ResultUtil.CreateResult(new MyRoomShopMultiBuyResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomSearchFriend(string data, string uid)
	{
		long self = long.Parse(uid);
		int limit = Math.Max(1, GetDefaultConfig().OtherPlayerListCount);
		List<long> friendUids = _db.Queryable<FriendInfoListDao>()
			.Where(x => x.Uid == self && x.FriendUid != self)
			.Select(x => x.FriendUid)
			.ToList()
			.Distinct()
			.Take(limit)
			.ToList();

		MyRoomSearchFriendResponse res = new MyRoomSearchFriendResponse();
		foreach (long fuid in friendUids)
		{
			if (!CanVisit(self, fuid))
			{
				continue;
			}
			MyRoomUserInfo info = BuildMyRoomUserInfo(self, fuid, false);
			if (info != null)
			{
				res.RoomInfo.Add(info);
			}
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomSearchGuild(string data, string uid)
	{
		long self = long.Parse(uid);
		int limit = Math.Max(1, GetDefaultConfig().OtherPlayerListCount);
		GuildUserInfoDao myGuild = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self);
		MyRoomSearchGuildResponse res = new MyRoomSearchGuildResponse();
		if (myGuild == null || myGuild.GuildId <= 0)
		{
			return ResultUtil.CreateResult(res);
		}

		List<long> memberUids = _db.Queryable<GuildUserInfoDao>()
			.Where(x => x.GuildId == myGuild.GuildId && x.Uid != self)
			.Select(x => x.Uid)
			.ToList()
			.Distinct()
			.Take(limit)
			.ToList();

		foreach (long muid in memberUids)
		{
			if (!CanVisit(self, muid))
			{
				continue;
			}
			MyRoomUserInfo info = BuildMyRoomUserInfo(self, muid, false);
			if (info != null)
			{
				res.RoomInfo.Add(info);
			}
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomSearchRecommend(string data, string uid)
	{
		long self = long.Parse(uid);
		MyRoomSearchRecommendRequest req = Parse(data, MyRoomSearchRecommendRequest.Parser);
		int limit = Math.Max(1, GetDefaultConfig().OtherPlayerListCount);

		List<long> otherUids = _db.Queryable<UserInfoDao>()
			.Where(x => x.OwnerIndex != self)
			.Select(x => x.OwnerIndex)
			.ToList();

		List<MyRoomUserInfo> candidates = new List<MyRoomUserInfo>();
		foreach (long ouid in otherUids)
		{
			if (!CanVisit(self, ouid))
			{
				continue;
			}
			MyRoomUserInfo info = BuildMyRoomUserInfo(self, ouid, false);
			if (info != null)
			{
				candidates.Add(info);
			}
		}

		IEnumerable<MyRoomUserInfo> ordered = (req.Type == Define_MyRoomRecommendType.MrrtRecommended)
			? candidates.OrderByDescending(x => x.MyRoomLikeCount).ThenBy(x => x.OwnerIndex)
			: candidates.OrderBy(_ => Guid.NewGuid());

		MyRoomSearchRecommendResponse res = new MyRoomSearchRecommendResponse();
		res.RoomInfo.AddRange(ordered.Take(limit));
		return ResultUtil.CreateResult(res);
	}
}
