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

namespace Bd2.Server.Services.Game;

// Gremios, Supporter y Guild Raid (2.40.16): 36 endpoints completos con persistencia en SQLite.
public class GameGuildService : IGameGuildService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameGuildService> _logger;

	public GameGuildService(ISqlSugarClient db, ILogger<GameGuildService> logger)
	{
		_db = db;
		_logger = logger;
	}

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private static int TodayKey()
	{
		DateTime n = DateTime.UtcNow;
		return n.Year * 10000 + n.Month * 100 + n.Day;
	}

	private GuildDBInfo ToGuildDb(GuildEntityDao g)
	{
		int count = _db.Queryable<GuildUserInfoDao>().Count(x => x.GuildId == g.Index);
		return new GuildDBInfo
		{
			GuildBaseInfo = new GuildBaseDBInfo
			{
				Id = g.Index,
				Name = g.Name ?? "",
				Icon = g.Icon,
				IconColor = g.IconColor ?? "",
				Grade = g.Grade
			},
			JoinType = (Define_GuildJoinType)g.JoinType,
			Message = g.Message ?? "",
			UpdateDate = g.UpdatedAt,
			Date = g.CreatedAt,
			MemberCount = count,
			DeleteRemainingTime = g.DeleteRemainingTime,
			NoticeUpdateDate = g.NoticeUpdateDate
		};
	}

	private List<GuildMemberDBInfo> GetMembers(long guildId)
	{
		List<GuildMemberDBInfo> list = new List<GuildMemberDBInfo>();
		foreach (GuildUserInfoDao m in _db.Queryable<GuildUserInfoDao>().Where(x => x.GuildId == guildId).ToList())
		{
			UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == m.Uid);
			list.Add(new GuildMemberDBInfo
			{
				Id = guildId,
				OwnerIndex = m.Uid,
				UserId = u?.UserId ?? $"UID_{m.Uid}",
				PortraitCostumeId = u?.PortraitCostumeId ?? 101,
				Role = (Define_GuildMemberRole)m.Role,
				Point = m.RaidTotalScore,
				LastLoginDate = u?.LoginDate ?? 0
			});
		}
		return list;
	}

	private GuildRaidStateDao EnsureRaidState(long uid, int season = 1)
	{
		GuildRaidStateDao s = _db.Queryable<GuildRaidStateDao>().First(x => x.Uid == uid && x.Season == season);
		if (s == null)
		{
			s = new GuildRaidStateDao { Uid = uid, Season = season, PresetSlotCount = 10 };
			s.Index = _db.Insertable(s).ExecuteReturnIdentity();
		}
		return s;
	}

	// ---------- Gremio básico ----------

	[BatchEndpoint(null)]
	public GameActionResult GuildCreate(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildCreateRequest req = Parse(data, GuildCreateRequest.Parser);
		string name = (req.Name ?? "").Trim();
		if (string.IsNullOrWhiteSpace(name) || name.Length > 30) return ResultUtil.CreateErrorResult(-1);
		if (_db.Queryable<GuildUserInfoDao>().Any(x => x.Uid == self && x.GuildId > 0)) return ResultUtil.CreateErrorResult(-1);
		if (_db.Queryable<GuildEntityDao>().Any(x => x.Name == name)) return ResultUtil.CreateErrorResult(-1);

		// Coste de creación: 300 diamantes gratis (deducido).
		InventoryOps.SpendResult sr = InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, 300);
		if (!sr.Ok) return ResultUtil.CreateErrorResult(-1);

		long now = ResetTimes.NowMs();
		GuildEntityDao g = new GuildEntityDao
		{
			Name = name,
			Icon = req.Icon,
			IconColor = req.IconColor ?? "",
			Message = req.Message ?? "",
			Notice = "",
			JoinType = (int)req.JoinType,
			Grade = 1,
			CreatedAt = now,
			UpdatedAt = now
		};
		g.Index = _db.Insertable(g).ExecuteReturnIdentity();

		_db.Deleteable<GuildUserInfoDao>().Where(x => x.Uid == self).ExecuteCommand();
		_db.Insertable(new GuildUserInfoDao { Uid = self, GuildId = g.Index, Role = 1 }).ExecuteCommand();

		return ResultUtil.CreateResult(new GuildCreateResponse { GuildInfo = ToGuildDb(g), TopPercent = 1.0 });
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildSearch(string data, string uid)
	{
		GuildSearchRequest req = Parse(data, GuildSearchRequest.Parser);
		string q = (req.Name ?? "").Trim();
		List<GuildEntityDao> rows = string.IsNullOrEmpty(q)
			? _db.Queryable<GuildEntityDao>().Take(20).ToList()
			: _db.Queryable<GuildEntityDao>().Where(x => x.Name != null && x.Name.Contains(q)).Take(20).ToList();

		GuildSearchResponse res = new GuildSearchResponse();
		foreach (GuildEntityDao g in rows) res.GuildInfo.Add(ToGuildDb(g));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildJoin(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildJoinRequest req = Parse(data, GuildJoinRequest.Parser);
		GuildEntityDao g = _db.Queryable<GuildEntityDao>().First(x => x.Index == req.Id);
		if (g == null) return ResultUtil.CreateErrorResult(-1);
		if (_db.Queryable<GuildUserInfoDao>().Any(x => x.Uid == self && x.GuildId > 0)) return ResultUtil.CreateErrorResult(-1);

		if (g.JoinType == 0)
		{
			_db.Deleteable<GuildUserInfoDao>().Where(x => x.Uid == self).ExecuteCommand();
			_db.Insertable(new GuildUserInfoDao { Uid = self, GuildId = g.Index, Role = 0 }).ExecuteCommand();
		}
		else
		{
			if (!_db.Queryable<GuildJoinRequestDao>().Any(x => x.GuildId == g.Index && x.Uid == self))
				_db.Insertable(new GuildJoinRequestDao { GuildId = g.Index, Uid = self, CreatedAt = ResetTimes.NowMs() }).ExecuteCommand();
		}

		GuildJoinResponse res = new GuildJoinResponse { GuildInfo = ToGuildDb(g), TopPercent = 1.0 };
		res.MemberInfo.AddRange(GetMembers(g.Index));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildAccept(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildAcceptRequest req = Parse(data, GuildAcceptRequest.Parser);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self && x.GuildId > 0);
		if (me == null || me.Role == 0) return ResultUtil.CreateErrorResult(-1);
		GuildJoinRequestDao jr = _db.Queryable<GuildJoinRequestDao>().First(x => x.GuildId == me.GuildId && x.Uid == req.OwnerIndex);
		if (jr == null) return ResultUtil.CreateErrorResult(-1);

		_db.Deleteable<GuildJoinRequestDao>().Where(x => x.Uid == req.OwnerIndex).ExecuteCommand();
		_db.Deleteable<GuildUserInfoDao>().Where(x => x.Uid == req.OwnerIndex).ExecuteCommand();
		_db.Insertable(new GuildUserInfoDao { Uid = req.OwnerIndex, GuildId = me.GuildId, Role = 0 }).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildAcceptResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildJoinRefuse(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildJoinRefuseRequest req = Parse(data, GuildJoinRefuseRequest.Parser);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self && x.GuildId > 0);
		if (me == null) return ResultUtil.CreateErrorResult(-1);
		_db.Deleteable<GuildJoinRequestDao>().Where(x => x.GuildId == me.GuildId && x.Uid == req.OwnerIndex).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildJoinRefuseResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildJoinSendCancel(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildJoinSendCancelRequest req = Parse(data, GuildJoinSendCancelRequest.Parser);
		_db.Deleteable<GuildJoinRequestDao>().Where(x => x.GuildId == req.Id && x.Uid == self).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildJoinSendCancelResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildLeave(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, GuildLeaveRequest.Parser);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self && x.GuildId > 0);
		if (me == null) return ResultUtil.CreateErrorResult(-1);
		long gid = me.GuildId;
		_db.Deleteable<GuildUserInfoDao>().Where(x => x.Uid == self).ExecuteCommand();
		_db.Deleteable<GuildSupporterSlotDao>().Where(x => x.Uid == self).ExecuteCommand();
		if (!_db.Queryable<GuildUserInfoDao>().Any(x => x.GuildId == gid))
		{
			_db.Deleteable<GuildEntityDao>().Where(x => x.Index == gid).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new GuildLeaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildMemberBan(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildMemberBanRequest req = Parse(data, GuildMemberBanRequest.Parser);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self && x.GuildId > 0);
		if (me == null || me.Role == 0 || req.OwnerIndex == self) return ResultUtil.CreateErrorResult(-1);
		_db.Deleteable<GuildUserInfoDao>().Where(x => x.GuildId == me.GuildId && x.Uid == req.OwnerIndex).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildMemberBanResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildMemberRoleEdit(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildMemberRoleEditRequest req = Parse(data, GuildMemberRoleEditRequest.Parser);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self && x.GuildId > 0);
		if (me == null || me.Role == 0) return ResultUtil.CreateErrorResult(-1);
		GuildUserInfoDao target = _db.Queryable<GuildUserInfoDao>().First(x => x.GuildId == me.GuildId && x.Uid == req.OwnerIndex);
		if (target == null) return ResultUtil.CreateErrorResult(-1);
		target.Role = (int)req.Role;
		_db.Updateable(target).UpdateColumns(x => new { x.Role }).ExecuteCommand();
		GuildMemberRoleEditResponse res = new GuildMemberRoleEditResponse();
		res.MemberInfo.AddRange(GetMembers(me.GuildId));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildInfoEdit(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildInfoEditRequest req = Parse(data, GuildInfoEditRequest.Parser);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self && x.GuildId > 0);
		if (me == null) return ResultUtil.CreateErrorResult(-1);
		GuildEntityDao g = _db.Queryable<GuildEntityDao>().First(x => x.Index == me.GuildId);
		if (g == null) return ResultUtil.CreateErrorResult(-1);
		g.Icon = req.Icon;
		g.IconColor = req.IconColor ?? "";
		g.Message = req.Message ?? "";
		g.JoinType = (int)req.JoinType;
		g.UpdatedAt = ResetTimes.NowMs();
		_db.Updateable(g).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildInfoEditResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildNameChange(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildNameChangeRequest req = Parse(data, GuildNameChangeRequest.Parser);
		string name = (req.Name ?? "").Trim();
		if (string.IsNullOrWhiteSpace(name)) return ResultUtil.CreateErrorResult(-1);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self && x.GuildId > 0);
		if (me == null || me.Role == 0) return ResultUtil.CreateErrorResult(-1);
		GuildEntityDao g = _db.Queryable<GuildEntityDao>().First(x => x.Index == me.GuildId);
		if (g == null) return ResultUtil.CreateErrorResult(-1);
		g.Name = name;
		g.UpdatedAt = ResetTimes.NowMs();
		_db.Updateable(g).UpdateColumns(x => new { x.Name, x.UpdatedAt }).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildNameChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildDeleteCancel(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, GuildDeleteCancelRequest.Parser);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self && x.GuildId > 0);
		if (me != null)
		{
			GuildEntityDao g = _db.Queryable<GuildEntityDao>().First(x => x.Index == me.GuildId);
			if (g != null)
			{
				g.DeleteRemainingTime = 0;
				_db.Updateable(g).UpdateColumns(x => new { x.DeleteRemainingTime }).ExecuteCommand();
			}
		}
		return ResultUtil.CreateResult(new GuildDeleteCancelResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildNoticeInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, GuildNoticeInfoRequest.Parser);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self && x.GuildId > 0);
		GuildEntityDao g = (me != null) ? _db.Queryable<GuildEntityDao>().First(x => x.Index == me.GuildId) : null;
		return ResultUtil.CreateResult(new GuildNoticeInfoResponse
		{
			Notice = g?.Notice ?? "",
			Date = g?.NoticeUpdateDate ?? 0
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildNoticeUpdate(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildNoticeUpdateRequest req = Parse(data, GuildNoticeUpdateRequest.Parser);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self && x.GuildId > 0);
		if (me == null) return ResultUtil.CreateErrorResult(-1);
		GuildEntityDao g = _db.Queryable<GuildEntityDao>().First(x => x.Index == me.GuildId);
		if (g == null) return ResultUtil.CreateErrorResult(-1);
		long now = ResetTimes.NowMs();
		g.Notice = req.Notice ?? "";
		g.NoticeUpdateDate = now;
		_db.Updateable(g).UpdateColumns(x => new { x.Notice, x.NoticeUpdateDate }).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildNoticeUpdateResponse { Date = now });
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildUpdateActionInfo(string data, string uid)
	{
		Parse(data, GuildUpdateActionInfoRequest.Parser);
		return ResultUtil.CreateResult(new GuildUpdateActionInfoResponse());
	}

	// ---------- Supporters ----------

	[BatchEndpoint(null)]
	public GameActionResult GuildSupporterAdd(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildSupporterAddRequest req = Parse(data, GuildSupporterAddRequest.Parser);
		if (req.SlotIndex <= 0 || req.CharInvenIndex <= 0) return ResultUtil.CreateErrorResult(-1);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self);
		long gid = me?.GuildId ?? 0;

		GuildSupporterSlotDao row = _db.Queryable<GuildSupporterSlotDao>().First(x => x.Uid == self && x.SlotIndex == req.SlotIndex);
		if (row == null)
		{
			_db.Insertable(new GuildSupporterSlotDao
			{
				Uid = self,
				GuildId = gid,
				SlotIndex = req.SlotIndex,
				CharInvenIndex = req.CharInvenIndex,
				CostumeInvenIndex = req.CostumeInvenIndex
			}).ExecuteCommand();
		}
		else
		{
			row.GuildId = gid;
			row.CharInvenIndex = req.CharInvenIndex;
			row.CostumeInvenIndex = req.CostumeInvenIndex;
			_db.Updateable(row).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new GuildSupporterAddResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildSupporterDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildSupporterDeleteRequest req = Parse(data, GuildSupporterDeleteRequest.Parser);
		_db.Deleteable<GuildSupporterSlotDao>().Where(x => x.Uid == self && x.SlotIndex == req.SlotIndex).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildSupporterDeleteResponse());
	}

	private GuildSupporterInfo ToSupporterInfo(GuildSupporterSlotDao s)
	{
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == s.Uid);
		return new GuildSupporterInfo
		{
			OwnerIndex = s.Uid,
			SlotIndex = s.SlotIndex,
			UserId = u?.UserId ?? $"UID_{s.Uid}",
			BattleUseCount = s.BattleUseCount,
			SupporterCharInfoProto = ""
		};
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildSupporterInfo(string data, string uid)
	{
		GuildSupporterInfoRequest req = Parse(data, GuildSupporterInfoRequest.Parser);
		GuildSupporterSlotDao s = _db.Queryable<GuildSupporterSlotDao>()
			.First(x => x.Uid == req.MemberOwnerIndex && x.SlotIndex == req.SlotIndex);
		if (s == null) return ResultUtil.CreateErrorResult(-1);
		return ResultUtil.CreateResult(new GuildSupporterInfoResponse { SupporterInfo = ToSupporterInfo(s) });
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildSupporterInfoList(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, GuildSupporterInfoListRequest.Parser);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self);
		List<GuildSupporterSlotDao> rows = (me != null && me.GuildId > 0)
			? _db.Queryable<GuildSupporterSlotDao>().Where(x => x.GuildId == me.GuildId).ToList()
			: _db.Queryable<GuildSupporterSlotDao>().Where(x => x.Uid == self).ToList();

		GuildSupporterInfoListResponse res = new GuildSupporterInfoListResponse();
		foreach (GuildSupporterSlotDao s in rows) res.SupporterInfo.Add(ToSupporterInfo(s));
		return ResultUtil.CreateResult(res);
	}

	// ---------- Guild Raid ----------

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidMainInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, GuildRaidMainInfoRequest.Parser);
		GuildRaidStateDao s = EnsureRaidState(self);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self);
		GuildEntityDao g = (me != null && me.GuildId > 0) ? _db.Queryable<GuildEntityDao>().First(x => x.Index == me.GuildId) : null;

		return ResultUtil.CreateResult(new GuildRaidMainInfoResponse
		{
			Season = s.Season,
			UserScore = s.UserScore,
			GuildTotalScore = g?.TotalScore ?? s.UserScore,
			GuildTopPercent = 1.0,
			GuildRank = 1,
			TopGuildScore = g?.TotalScore ?? s.UserScore,
			ObtainableSeasonReward = false
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidDeckInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, GuildRaidDeckInfoRequest.Parser);
		GuildRaidStateDao s = EnsureRaidState(self);
		GuildRaidDeckInfoResponse res = new GuildRaidDeckInfoResponse();
		if (!string.IsNullOrEmpty(s.DeckBase64))
		{
			try
			{
				GuildRaidDeckSaveRequest saved = GuildRaidDeckSaveRequest.Parser.ParseFrom(Convert.FromBase64String(s.DeckBase64));
				res.DeckInfo.AddRange(saved.DeckInfo);
				res.SupporterDeckInfo.AddRange(saved.SupporterDeckInfo);
				res.DeckCostumeSettingInfo.AddRange(saved.DeckCostumeSettingInfo);
			}
			catch { }
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidDeckSave(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildRaidDeckSaveRequest req = Parse(data, GuildRaidDeckSaveRequest.Parser);
		GuildRaidStateDao s = EnsureRaidState(self);
		s.DeckBase64 = Convert.ToBase64String(req.ToByteArray());
		_db.Updateable(s).UpdateColumns(x => new { x.DeckBase64 }).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildRaidDeckSaveResponse { IsSupporterUpdate = false });
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidBossBattleInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, GuildRaidBossBattleInfoRequest.Parser);
		GuildRaidStateDao s = EnsureRaidState(self);
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		return ResultUtil.CreateResult(new GuildRaidBossBattleInfoResponse
		{
			GuildTotalScore = s.UserScore,
			GuildTopPercent = 1.0,
			HighestLevel = Math.Max(1, s.TodayHighestLevel),
			HighestScore = s.TodayHighestScore,
			TopMemberOwnerIndex = self,
			TopMemberUserId = u?.UserId ?? $"UID_{self}",
			TopMemberScore = (int)Math.Min(int.MaxValue, s.UserScore)
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidBossBattleHistory(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, GuildRaidBossBattleHistoryRequest.Parser);
		GuildRaidStateDao s = EnsureRaidState(self);
		return ResultUtil.CreateResult(new GuildRaidBossBattleHistoryResponse
		{
			TodayHighestLevel = s.TodayHighestLevel,
			TodayHighestScore = s.TodayHighestScore
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidBossBattleEnter(string data, string uid)
	{
		Parse(data, GuildRaidBossBattleEnterRequest.Parser);
		return ResultUtil.CreateResult(new GuildRaidBossBattleEnterResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidBossPracticeBattleEnter(string data, string uid)
	{
		Parse(data, GuildRaidBossPracticeBattleEnterRequest.Parser);
		return ResultUtil.CreateResult(new GuildRaidBossPracticeBattleEnterResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidBossQuickBattle(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, GuildRaidBossQuickBattleRequest.Parser);
		GuildRaidStateDao s = EnsureRaidState(self);
		int today = TodayKey();
		if (s.QuickBattleDayKey == today)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		s.QuickBattleDayKey = today;
		s.TodayHighestLevel = Math.Max(1, s.TodayHighestLevel);
		s.TodayHighestScore = Math.Max(s.TodayHighestScore, 100000);
		s.UserScore += s.TodayHighestScore;
		_db.Updateable(s).ExecuteCommand();

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		// Recompensa de incursión por puntuación del día (GuildRaidRewardTable): el umbral más alto alcanzado.
		var gr = TableReward.T("GuildRaidRewardTable", Bd2.Server.Common.Proto.Design.common.GuildRaidRewardTable.Parser).Where(x => x.Score <= s.TodayHighestScore).OrderByDescending(x => x.Score).FirstOrDefault();
		if (gr != null) TableReward.Give(_db, self, gr.RewardType, gr.RewardId, gr.RewardCount, bundle);
		return ResultUtil.CreateResult(new GuildRaidBossQuickBattleResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidMemberPlayHistoryInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildRaidMemberPlayHistoryInfoRequest req = Parse(data, GuildRaidMemberPlayHistoryInfoRequest.Parser);
		long target = (req.TargetOwnerIndex > 0) ? req.TargetOwnerIndex : self;
		GuildRaidStateDao s = EnsureRaidState(target, Math.Max(1, req.Season));
		GuildRaidMemberPlayHistoryInfoResponse res = new GuildRaidMemberPlayHistoryInfoResponse();
		if (s.TodayHighestLevel > 0)
		{
			res.Info.Add(new GuildRaidMemberPlayHistoryDBInfo { RaidDay = 1, Level = s.TodayHighestLevel });
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidMemberRanking(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildRaidMemberRankingRequest req = Parse(data, GuildRaidMemberRankingRequest.Parser);
		int season = Math.Max(1, req.Season);
		EnsureRaidState(self, season);

		List<GuildRaidStateDao> all = _db.Queryable<GuildRaidStateDao>().Where(x => x.Season == season).ToList()
			.OrderByDescending(x => x.UserScore).ToList();
		GuildRaidMemberRankingResponse res = new GuildRaidMemberRankingResponse();
		int rank = 1;
		foreach (GuildRaidStateDao st in all)
		{
			UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == st.Uid);
			GuildRaidMemberRankDBInfo row = new GuildRaidMemberRankDBInfo
			{
				Rank = rank++,
				OwnerIndex = st.Uid,
				UserId = u?.UserId ?? $"UID_{st.Uid}",
				Score = st.UserScore,
				PortraitCostumeId = u?.PortraitCostumeId ?? 101
			};
			res.RankInfo.Add(row);
			if (st.Uid == self) res.UserRankInfo = row;
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidSeasonRanking(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, GuildRaidSeasonRankingRequest.Parser);
		GuildUserInfoDao me = _db.Queryable<GuildUserInfoDao>().First(x => x.Uid == self);
		List<GuildEntityDao> guilds = _db.Queryable<GuildEntityDao>().ToList().OrderByDescending(x => x.TotalScore).ToList();
		GuildRaidSeasonRankingResponse res = new GuildRaidSeasonRankingResponse();
		int rank = 1;
		foreach (GuildEntityDao g in guilds)
		{
			int cnt = _db.Queryable<GuildUserInfoDao>().Count(x => x.GuildId == g.Index);
			GuildRaidSeasonRankDBInfo row = new GuildRaidSeasonRankDBInfo
			{
				Rank = rank++,
				Score = g.TotalScore,
				GuildIndex = g.Index,
				GuildName = g.Name ?? "",
				Message = g.Message ?? "",
				Icon = g.Icon,
				IconColor = g.IconColor ?? "",
				FlagGrade = g.Grade,
				MemberCount = cnt
			};
			res.RankInfo.Add(row);
			if (me != null && me.GuildId == g.Index) res.UserRankInfo = row;
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidPresetInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, GuildRaidPresetInfoRequest.Parser);
		GuildRaidPresetInfoResponse res = new GuildRaidPresetInfoResponse();
		foreach (GuildRaidPresetDao r in _db.Queryable<GuildRaidPresetDao>().Where(x => x.Uid == self).OrderBy(x => x.Slot).ToList())
		{
			PresetDBInfo p = string.IsNullOrEmpty(r.DataBase64) ? new PresetDBInfo() : PresetDBInfo.Parser.ParseFrom(Convert.FromBase64String(r.DataBase64));
			p.Slot = r.Slot;
			p.PresetName = r.Name ?? "";
			p.PresetResourceId = r.ResourceId;
			p.PresetResourceColor = r.ResourceColor;
			res.PresetInfo.Add(p);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidPresetSave(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildRaidPresetSaveRequest req = Parse(data, GuildRaidPresetSaveRequest.Parser);
		if (req.PresetInfo == null) return ResultUtil.CreateErrorResult(-1);
		GuildRaidStateDao s = EnsureRaidState(self);
		if (req.PresetInfo.Slot < 1 || req.PresetInfo.Slot > Math.Max(10, s.PresetSlotCount)) return ResultUtil.CreateErrorResult(-1);

		string b64 = Convert.ToBase64String(req.PresetInfo.ToByteArray());
		GuildRaidPresetDao row = _db.Queryable<GuildRaidPresetDao>().First(x => x.Uid == self && x.Slot == req.PresetInfo.Slot);
		if (row == null)
		{
			_db.Insertable(new GuildRaidPresetDao
			{
				Uid = self,
				Slot = req.PresetInfo.Slot,
				Name = req.PresetInfo.PresetName ?? "",
				ResourceId = req.PresetInfo.PresetResourceId,
				ResourceColor = req.PresetInfo.PresetResourceColor,
				DataBase64 = b64
			}).ExecuteCommand();
		}
		else
		{
			row.Name = req.PresetInfo.PresetName ?? "";
			row.ResourceId = req.PresetInfo.PresetResourceId;
			row.ResourceColor = req.PresetInfo.PresetResourceColor;
			row.DataBase64 = b64;
			_db.Updateable(row).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new GuildRaidPresetSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidPresetInfoChange(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildRaidPresetInfoChangeRequest req = Parse(data, GuildRaidPresetInfoChangeRequest.Parser);
		GuildRaidPresetDao row = _db.Queryable<GuildRaidPresetDao>().First(x => x.Uid == self && x.Slot == req.Slot);
		if (row == null) return ResultUtil.CreateErrorResult(-1);
		row.Name = (req.PresetName ?? "").Trim();
		row.ResourceId = req.PresetResourceId;
		row.ResourceColor = req.PresetResourceColor;
		_db.Updateable(row).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildRaidPresetInfoChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidPresetDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildRaidPresetDeleteRequest req = Parse(data, GuildRaidPresetDeleteRequest.Parser);
		int[] slots = req.Slot.ToArray();
		_db.Deleteable<GuildRaidPresetDao>().Where(x => x.Uid == self && slots.Contains(x.Slot)).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildRaidPresetDeleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidPresetSlotAdd(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildRaidPresetSlotAddRequest req = Parse(data, GuildRaidPresetSlotAddRequest.Parser);
		if (req.AddCount <= 0 || req.AddCount > 30) return ResultUtil.CreateErrorResult(-1);
		if (!InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, req.AddCount * 100L).Ok) return ResultUtil.CreateErrorResult(-1);
		GuildRaidStateDao s = EnsureRaidState(self);
		s.PresetSlotCount += req.AddCount;
		_db.Updateable(s).UpdateColumns(x => new { x.PresetSlotCount }).ExecuteCommand();
		return ResultUtil.CreateResult(new GuildRaidPresetSlotAddResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidPresetUse(string data, string uid)
	{
		long self = long.Parse(uid);
		GuildRaidPresetUseRequest req = Parse(data, GuildRaidPresetUseRequest.Parser);
		GuildRaidPresetDao row = _db.Queryable<GuildRaidPresetDao>().First(x => x.Uid == self && x.Slot == req.Slot);
		if (row == null) return ResultUtil.CreateErrorResult(-1);
		PresetDBInfo p = string.IsNullOrEmpty(row.DataBase64) ? new PresetDBInfo() : PresetDBInfo.Parser.ParseFrom(Convert.FromBase64String(row.DataBase64));
		GuildRaidPresetUseResponse res = new GuildRaidPresetUseResponse();
		foreach (PresetDeckDBInfo pd in Bd2.Server.Common.Managers.PresetApply.Apply(_db, self, p.DeckInfo, res.CharEquipInfo))
		{
			res.DeckInfo.Add(pd.DeckBaseInfo);
			res.CharInfo.Add(GameEquipExtraService.GetCharDb(_db, self, pd.DeckBaseInfo.CharInvenIndex));
		}
		if (res.DeckInfo.Count == 0) return ResultUtil.CreateErrorResult(-1);
		GuildRaidStateDao s = EnsureRaidState(self);
		GuildRaidDeckSaveRequest deck = string.IsNullOrEmpty(s.DeckBase64) ? new GuildRaidDeckSaveRequest() : GuildRaidDeckSaveRequest.Parser.ParseFrom(Convert.FromBase64String(s.DeckBase64));
		deck.DeckInfo.Clear();
		deck.DeckInfo.AddRange(res.DeckInfo);
		s.DeckBase64 = Convert.ToBase64String(deck.ToByteArray());
		_db.Updateable(s).UpdateColumns(x => new { x.DeckBase64 }).ExecuteCommand();
		return ResultUtil.CreateResult(res);
	}
}
