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
using SqlSugar;

namespace Bd2.Server.Services.Game;

// PvP (20) y Total War extra (6) para 2.40.16; rivales simulados con cuentas de game.db o rivales sintéticos.
public class GamePvpService : IGamePvpService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GamePvpService> _logger;

	public GamePvpService(ISqlSugarClient db, ILogger<GamePvpService> logger)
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

	private PvpStateDao EnsurePvp(long uid, int season = 1)
	{
		PvpStateDao s = _db.Queryable<PvpStateDao>().First(x => x.Uid == uid && x.Season == season);
		if (s == null)
		{
			s = new PvpStateDao { Uid = uid, Season = season, Vp = 1000, AttackPresetSlot = 10, DefensePresetSlot = 10 };
			s.Index = _db.Insertable(s).ExecuteReturnIdentity();
		}
		return s;
	}

	private TotalWarExtraStateDao EnsureTotalWar(long uid)
	{
		TotalWarExtraStateDao s = _db.Queryable<TotalWarExtraStateDao>().First(x => x.Uid == uid);
		if (s == null)
		{
			s = new TotalWarExtraStateDao { Uid = uid };
			s.Index = _db.Insertable(s).ExecuteReturnIdentity();
		}
		return s;
	}

	private static PvpBattleDeckSaveRequest DecodeDeck(string? b64)
	{
		if (string.IsNullOrEmpty(b64)) return new PvpBattleDeckSaveRequest();
		try { return PvpBattleDeckSaveRequest.Parser.ParseFrom(Convert.FromBase64String(b64)); }
		catch { return new PvpBattleDeckSaveRequest(); }
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleDeckInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, PvpBattleDeckInfoRequest.Parser);
		PvpStateDao s = EnsurePvp(self);
		PvpBattleDeckSaveRequest atk = DecodeDeck(s.AttackDeckBase64);
		PvpBattleDeckSaveRequest def = DecodeDeck(s.DefenseDeckBase64);

		PvpBattleDeckInfoResponse res = new PvpBattleDeckInfoResponse();
		res.AttackDeckInfo.AddRange(atk.DeckInfo);
		res.AttackDeckItemInfo.AddRange(atk.ContentsItemInfo);
		res.DefenseDeckInfo.AddRange(def.DeckInfo);
		res.DefenseDeckItemInfo.AddRange(def.ContentsItemInfo);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleDeckSave(string data, string uid)
	{
		long self = long.Parse(uid);
		PvpBattleDeckSaveRequest req = Parse(data, PvpBattleDeckSaveRequest.Parser);
		PvpStateDao s = EnsurePvp(self);
		string b64 = Convert.ToBase64String(req.ToByteArray());
		if (req.DeckType == 1)
		{
			s.DefenseDeckBase64 = b64;
			_db.Updateable(s).UpdateColumns(x => new { x.DefenseDeckBase64 }).ExecuteCommand();
		}
		else
		{
			s.AttackDeckBase64 = b64;
			_db.Updateable(s).UpdateColumns(x => new { x.AttackDeckBase64 }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new PvpBattleDeckSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleMatching(string data, string uid)
	{
		long self = long.Parse(uid);
		PvpBattleMatchingRequest req = Parse(data, PvpBattleMatchingRequest.Parser);
		int tickets = Math.Max(1, req.BoostPvpTicket);
		UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		if (user == null || (user.PvpTicket + user.PvpTicketStack) < tickets)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		int fromFree = Math.Min(user.PvpTicket, tickets);
		user.PvpTicket -= fromFree;
		user.PvpTicketStack -= (tickets - fromFree);
		_db.Updateable(user).UpdateColumns(x => new { x.PvpTicket, x.PvpTicketStack }).ExecuteCommand();

		PvpStateDao s = EnsurePvp(self);
		UserInfoDao enemy = _db.Queryable<UserInfoDao>().Where(x => x.OwnerIndex != self).First() ?? user;
		PvpStateDao enemyState = EnsurePvp(enemy.OwnerIndex);

		PvpBattleMatchingResponse res = new PvpBattleMatchingResponse
		{
			UserVp = s.Vp,
			UserRank = 1,
			EnemyOwnerIndex = enemy.OwnerIndex,
			EnemyUserId = enemy.UserId ?? $"Rival_{enemy.OwnerIndex}",
			EnemyExp = enemy.Exp,
			EnemyVp = enemyState.Vp,
			EnemyRank = 2,
			EnemyPortraitCostumeId = enemy.PortraitCostumeId,
			BattleRandomSeed = Random.Shared.Next(1, 999999)
		};
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleStart(string data, string uid)
	{
		Parse(data, PvpBattleStartRequest.Parser);
		return ResultUtil.CreateResult(new PvpBattleStartResponse
		{
			BattleRandomSeed = Random.Shared.Next(1, 999999)
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleEnd(string data, string uid)
	{
		long self = long.Parse(uid);
		PvpBattleEndRequest req = Parse(data, PvpBattleEndRequest.Parser);
		PvpStateDao s = EnsurePvp(self);
		bool win = req.BattleResult == 1;
		int changeVp = win ? 25 : -10;
		int streakVp = 0;

		if (win)
		{
			s.WinCount++;
			s.AttackWin++;
			s.ContinueWin++;
			streakVp = Math.Min(20, Math.Max(0, (s.ContinueWin - 1) * 5));
			s.Vp += changeVp + streakVp;
		}
		else
		{
			s.LoseCount++;
			s.AttackLose++;
			s.ContinueWin = 0;
			s.Vp = Math.Max(0, s.Vp + changeVp);
		}
		_db.Updateable(s).ExecuteCommand();

		_db.Insertable(new PvpHistoryDao
		{
			Uid = self,
			EnemyUid = 1,
			EnemyUserId = "Rival",
			BattleResult = req.BattleResult,
			ChangeVp = changeVp,
			ContinueWinVp = streakVp,
			TimeValue = ResetTimes.NowMs()
		}).ExecuteCommand();

		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		if (u != null)
		{
			u.Medal += win ? 10 : 5;
			_db.Updateable(u).UpdateColumns(x => new { x.Medal }).ExecuteCommand();
		}

		PvpBattleEndResponse res = new PvpBattleEndResponse
		{
			BattleResult = req.BattleResult,
			ChangeVp = changeVp,
			ContinueWinVp = streakVp
		};
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleHistory(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, PvpBattleHistoryRequest.Parser);
		PvpStateDao s = EnsurePvp(self);
		PvpBattleHistoryResponse res = new PvpBattleHistoryResponse
		{
			SeasonWinCount = s.WinCount,
			SeasonLoseCount = s.LoseCount,
			SeasonAttackWinCount = s.AttackWin,
			SeasonAttackLoseCount = s.AttackLose,
			SeasonDefenseWinCount = s.DefenseWin,
			SeasonDefenseLoseCount = s.DefenseLose,
			DeckSeasonAttackWinCount = s.AttackWin,
			DeckSeasonAttackLoseCount = s.AttackLose,
			DeckSeasonDefenseWinCount = s.DefenseWin,
			DeckSeasonDefenseLoseCount = s.DefenseLose,
			DeckSeasonAttackResetDate = s.AttackResetDate,
			DeckSeasonDefenseResetDate = s.DefenseResetDate
		};
		foreach (PvpHistoryDao h in _db.Queryable<PvpHistoryDao>().Where(x => x.Uid == self).OrderByDescending(x => x.Index).Take(30).ToList())
		{
			res.AttackHistoryInfo.Add(new PvpBattleHistoryInfo
			{
				BattleIndex = h.Index,
				BattleResult = h.BattleResult,
				EnemyOwnerIndex = h.EnemyUid,
				EnemyUserId = h.EnemyUserId ?? "",
				ChangeVp = h.ChangeVp,
				ContinueWinVp = h.ContinueWinVp,
				TimeValue = h.TimeValue
			});
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleHistoryDeckInfo(string data, string uid)
	{
		Parse(data, PvpBattleHistoryDeckInfoRequest.Parser);
		return ResultUtil.CreateResult(new PvpBattleHistoryDeckInfoResponse
		{
			UserDeckFullInfo = new PvpBattleUserDeckFullInfo(),
			EnemyDeckFullInfo = new PvpBattleUserDeckFullInfo()
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleOnceRewardInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, PvpBattleOnceRewardInfoRequest.Parser);
		PvpStateDao s = EnsurePvp(self);
		PvpBattleOnceRewardInfoResponse res = new PvpBattleOnceRewardInfoResponse();
		if (!string.IsNullOrWhiteSpace(s.OnceRewardsCsv))
		{
			foreach (string p in s.OnceRewardsCsv.Split(','))
				if (int.TryParse(p, out int id)) res.OnceRewardInfo.Add(id);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleRankUserDetail(string data, string uid)
	{
		PvpBattleRankUserDetailRequest req = Parse(data, PvpBattleRankUserDetailRequest.Parser);
		PvpStateDao s = EnsurePvp(req.TargetOwnerIndex);
		return ResultUtil.CreateResult(new PvpBattleRankUserDetailResponse
		{
			OwnerIndex = req.TargetOwnerIndex,
			WinCount = s.WinCount,
			LoseCount = s.LoseCount,
			AttackDeckInfo = new PvpBattleUserDeckFullInfo(),
			DefenceDeckInfo = new PvpBattleUserDeckFullInfo()
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleRanking(string data, string uid)
	{
		long self = long.Parse(uid);
		PvpBattleRankingRequest req = Parse(data, PvpBattleRankingRequest.Parser);
		int season = Math.Max(1, req.Season);
		EnsurePvp(self, season);
		List<PvpStateDao> all = _db.Queryable<PvpStateDao>().Where(x => x.Season == season).ToList().OrderByDescending(x => x.Vp).ToList();
		PvpBattleRankingResponse res = new PvpBattleRankingResponse();
		int rank = 1;
		foreach (PvpStateDao st in all)
		{
			UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == st.Uid);
			PvpBattleRankUserInfo row = new PvpBattleRankUserInfo
			{
				OwnerIndex = st.Uid,
				UserId = u?.UserId ?? $"UID_{st.Uid}",
				UserExp = u?.Exp ?? 0,
				PortraitCostumeId = u?.PortraitCostumeId ?? 101,
				BaseInfo = new PvpBattleUserBaseInfo { Vp = st.Vp, Rank = rank++, WinCount = st.WinCount, LoseCount = st.LoseCount }
			};
			res.UserRankingInfo.Add(row);
			if (st.Uid == self) res.MyRankingInfo = row;
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleReplayInfo(string data, string uid)
	{
		Parse(data, PvpBattleReplayInfoRequest.Parser);
		return ResultUtil.CreateResult(new PvpBattleReplayInfoResponse
		{
			BlueDeckFullInfo = new PvpBattleUserDeckFullInfo(),
			RedDeckFullInfo = new PvpBattleUserDeckFullInfo()
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleReset(string data, string uid)
	{
		long self = long.Parse(uid);
		PvpBattleResetRequest req = Parse(data, PvpBattleResetRequest.Parser);
		PvpStateDao s = EnsurePvp(self);
		long now = ResetTimes.NowMs();
		if (req.DeckType == 1) { s.DefenseWin = 0; s.DefenseLose = 0; s.DefenseResetDate = now; }
		else { s.AttackWin = 0; s.AttackLose = 0; s.AttackResetDate = now; }
		_db.Updateable(s).ExecuteCommand();
		return ResultUtil.CreateResult(new PvpBattleResetResponse
		{
			DeckSeasonAttackResetDate = s.AttackResetDate,
			DeckSeasonDefenseResetDate = s.DefenseResetDate
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleReward(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, PvpBattleRewardRequest.Parser);
		PvpStateDao s = EnsurePvp(self);
		// Premios por batalla de PvpRankTable de tu rango: por cada victoria y derrota aún no cobrada.
		int[] paidWL = StateInts(self, "PvpBattleRewarded", 2);
		int wins = Math.Max(0, s.WinCount - paidWL[0]);
		int loses = Math.Max(0, s.LoseCount - paidWL[1]);
		if (wins + loses == 0) return ResultUtil.CreateErrorResult(-1);
		D.PvpRankTable rank = PvpRank(s.Vp);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (rank != null)
		{
			TableReward.Give(_db, self, rank.BattleWinRewardType, rank.BattleWinRewardId, rank.BattleWinRewardCount, bundle, wins);
			TableReward.Give(_db, self, rank.BattleLoseRewardType, rank.BattleLoseRewardId, rank.BattleLoseRewardCount, bundle, loses);
		}
		SaveState(self, "PvpBattleRewarded", s.WinCount + "," + s.LoseCount);
		PvpBattleRewardResponse res = new PvpBattleRewardResponse();
		res.ItemInfo.AddRange(bundle.ItemInfo);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpContentsItemRenew(string data, string uid)
	{
		long self = long.Parse(uid);
		PvpContentsItemRenewRequest req = Parse(data, PvpContentsItemRenewRequest.Parser);
		PvpStateDao s = EnsurePvp(self);
		PvpBattleDeckSaveRequest d = DecodeDeck(req.DeckType == 1 ? s.DefenseDeckBase64 : s.AttackDeckBase64);
		PvpContentsItemRenewResponse res = new PvpContentsItemRenewResponse();
		res.DeckItemInfo.AddRange(d.ContentsItemInfo);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpPresetInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, PvpPresetInfoRequest.Parser);
		PvpStateDao s = EnsurePvp(self);
		PvpPresetInfoResponse res = new PvpPresetInfoResponse
		{
			AttackPresetSlot = s.AttackPresetSlot,
			DefensePresetSlot = s.DefensePresetSlot
		};
		foreach (PvpPresetDao r in _db.Queryable<PvpPresetDao>().Where(x => x.Uid == self).OrderBy(x => x.Slot).ToList())
		{
			PvpPresetDBInfo p = string.IsNullOrEmpty(r.DataBase64) ? new PvpPresetDBInfo() : PvpPresetDBInfo.Parser.ParseFrom(Convert.FromBase64String(r.DataBase64));
			p.Slot = r.Slot;
			p.PresetName = r.Name ?? "";
			p.PresetResourceId = r.ResourceId;
			p.PresetResourceColor = r.ResourceColor;
			if (r.DeckType == 1) res.DefensePresetInfo.Add(p);
			else res.AttackPresetInfo.Add(p);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpPresetSave(string data, string uid)
	{
		long self = long.Parse(uid);
		PvpPresetSaveRequest req = Parse(data, PvpPresetSaveRequest.Parser);
		if (req.PresetInfo == null) return ResultUtil.CreateErrorResult(-1);
		int dtype = (int)req.DeckType;
		PvpStateDao s = EnsurePvp(self);
		int maxSlot = (dtype == 1) ? s.DefensePresetSlot : s.AttackPresetSlot;
		if (req.PresetInfo.Slot < 1 || req.PresetInfo.Slot > Math.Max(10, maxSlot)) return ResultUtil.CreateErrorResult(-1);
		string b64 = Convert.ToBase64String(req.PresetInfo.ToByteArray());
		PvpPresetDao row = _db.Queryable<PvpPresetDao>().First(x => x.Uid == self && x.DeckType == dtype && x.Slot == req.PresetInfo.Slot);
		if (row == null)
		{
			_db.Insertable(new PvpPresetDao { Uid = self, DeckType = dtype, Slot = req.PresetInfo.Slot, Name = req.PresetInfo.PresetName ?? "", ResourceId = req.PresetInfo.PresetResourceId, ResourceColor = req.PresetInfo.PresetResourceColor, DataBase64 = b64 }).ExecuteCommand();
		}
		else
		{
			row.Name = req.PresetInfo.PresetName ?? "";
			row.ResourceId = req.PresetInfo.PresetResourceId;
			row.ResourceColor = req.PresetInfo.PresetResourceColor;
			row.DataBase64 = b64;
			_db.Updateable(row).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new PvpPresetSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpPresetInfoChange(string data, string uid)
	{
		long self = long.Parse(uid);
		PvpPresetInfoChangeRequest req = Parse(data, PvpPresetInfoChangeRequest.Parser);
		int dtype = (int)req.DeckType;
		PvpPresetDao row = _db.Queryable<PvpPresetDao>().First(x => x.Uid == self && x.DeckType == dtype && x.Slot == req.Slot);
		if (row == null) return ResultUtil.CreateErrorResult(-1);
		row.Name = (req.PresetName ?? "").Trim();
		row.ResourceId = req.PresetResourceId;
		row.ResourceColor = req.PresetResourceColor;
		_db.Updateable(row).ExecuteCommand();
		return ResultUtil.CreateResult(new PvpPresetInfoChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpPresetDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		PvpPresetDeleteRequest req = Parse(data, PvpPresetDeleteRequest.Parser);
		int dtype = (int)req.DeckType;
		int[] slots = req.Slot.ToArray();
		_db.Deleteable<PvpPresetDao>().Where(x => x.Uid == self && x.DeckType == dtype && slots.Contains(x.Slot)).ExecuteCommand();
		return ResultUtil.CreateResult(new PvpPresetDeleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpPresetSlotAdd(string data, string uid)
	{
		long self = long.Parse(uid);
		PvpPresetSlotAddRequest req = Parse(data, PvpPresetSlotAddRequest.Parser);
		if (req.AddCount <= 0 || req.AddCount > 30) return ResultUtil.CreateErrorResult(-1);
		if (!InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, req.AddCount * 100L).Ok) return ResultUtil.CreateErrorResult(-1);
		PvpStateDao s = EnsurePvp(self);
		if ((int)req.DeckType == 1) s.DefensePresetSlot += req.AddCount;
		else s.AttackPresetSlot += req.AddCount;
		_db.Updateable(s).ExecuteCommand();
		return ResultUtil.CreateResult(new PvpPresetSlotAddResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpSeasonReward(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, PvpSeasonRewardRequest.Parser);
		PvpStateDao s = EnsurePvp(self);
		if (s.SeasonRewardClaimed) return ResultUtil.CreateErrorResult(-1);
		s.SeasonRewardClaimed = true;
		_db.Updateable(s).UpdateColumns(x => new { x.SeasonRewardClaimed }).ExecuteCommand();
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		D.PvpRankTable rank = PvpRank(s.Vp);
		if (rank != null) TableReward.Give(_db, self, rank.SeasonRewardType, rank.SeasonRewardId, rank.SeasonRewardCount, bundle);
		return ResultUtil.CreateResult(new PvpSeasonRewardResponse { Rank = rank?.PvpRanking ?? 1, Vp = s.Vp, RewardInfoBundle = bundle, RewardSeason = s.Season });
	}

	// ---------- Total War extra (6) ----------

	[BatchEndpoint(null)]
	public GameActionResult TotalWarContentsItemRenew(string data, string uid)
	{
		Parse(data, TotalWarContentsItemRenewRequest.Parser);
		return ResultUtil.CreateResult(new TotalWarContentsItemRenewResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult TotalWarDeckPresetSlotAdd(string data, string uid)
	{
		long self = long.Parse(uid);
		TotalWarDeckPresetSlotAddRequest req = Parse(data, TotalWarDeckPresetSlotAddRequest.Parser);
		if (req.AddCount <= 0 || req.AddCount > 30) return ResultUtil.CreateErrorResult(-1);
		if (!InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, req.AddCount * 100L).Ok) return ResultUtil.CreateErrorResult(-1);
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		if (u != null)
		{
			u.TotalWarPresetSlot += req.AddCount;
			_db.Updateable(u).UpdateColumns(x => new { x.TotalWarPresetSlot }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new TotalWarDeckPresetSlotAddResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult TotalWarEquipSave(string data, string uid)
	{
		long self = long.Parse(uid);
		TotalWarEquipSaveRequest req = Parse(data, TotalWarEquipSaveRequest.Parser);
		TotalWarExtraStateDao s = EnsureTotalWar(self);
		s.EquipBase64 = Convert.ToBase64String(req.ToByteArray());
		_db.Updateable(s).UpdateColumns(x => new { x.EquipBase64 }).ExecuteCommand();
		return ResultUtil.CreateResult(new TotalWarEquipSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult TotalWarPresetDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		TotalWarPresetDeleteRequest req = Parse(data, TotalWarPresetDeleteRequest.Parser);
		int[] slots = req.Slot.ToArray();
		_db.Deleteable<TotalWarDeckPresetInfoDao>().Where(x => x.Uid == self && slots.Contains(x.Slot)).ExecuteCommand();
		return ResultUtil.CreateResult(new TotalWarPresetDeleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult TotalWarPresetInfoChange(string data, string uid)
	{
		long self = long.Parse(uid);
		TotalWarPresetInfoChangeRequest req = Parse(data, TotalWarPresetInfoChangeRequest.Parser);
		TotalWarDeckPresetInfoDao row = _db.Queryable<TotalWarDeckPresetInfoDao>().First(x => x.Uid == self && x.Slot == req.Slot);
		if (row == null) return ResultUtil.CreateErrorResult(-1);
		row.PresetName = (req.PresetName ?? "").Trim();
		row.PresetResourceId = req.PresetResourceId;
		row.PresetResourceColor = req.PresetResourceColor;
		_db.Updateable(row).ExecuteCommand();
		return ResultUtil.CreateResult(new TotalWarPresetInfoChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult TotalWarReward(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, TotalWarRewardRequest.Parser);
		TotalWarExtraStateDao s = EnsureTotalWar(self);
		// Recompensas de Guerra Total por puntuación (TotalWarRewardTable): cada umbral alcanzado, una vez.
		long score = _db.Queryable<TotalWarRankDao>().First(x => x.Uid == self)?.Score ?? 0;
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		int got = 0;
		foreach (D.TotalWarRewardTable r in TableReward.T("TotalWarRewardTable", D.TotalWarRewardTable.Parser).Where(x => x.Score <= score).OrderBy(x => x.Score))
		{
			if (!TotalWarClaim(self, r.Id)) continue;
			TableReward.Give(_db, self, r.RewardType, r.RewardId, r.RewardCount, bundle);
			got++;
		}
		if (got == 0) return ResultUtil.CreateErrorResult(-1);
		return ResultUtil.CreateResult(new TotalWarRewardResponse { RewardInfoBundle = bundle });
	}

	private static D.PvpRankTable PvpRank(int vp)
	{
		return TableReward.T("PvpRankTable", D.PvpRankTable.Parser).Where(x => x.Vp <= vp).OrderByDescending(x => x.Vp).ThenBy(x => x.PvpRanking).FirstOrDefault()
			?? TableReward.T("PvpRankTable", D.PvpRankTable.Parser).OrderBy(x => x.Vp).FirstOrDefault();
	}

	private int[] StateInts(long uid, string key, int n)
	{
		Bd2.Server.Common.Utils.GenericState.EnsureTable(_db);
		string v = _db.Ado.GetString("SELECT Json FROM GenericState WHERE Uid = @uid AND Field = @f", new { uid, f = key }) ?? "";
		int[] r = new int[n];
		string[] parts = v.Split(',', StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < n && i < parts.Length; i++) int.TryParse(parts[i], out r[i]);
		return r;
	}

	private void SaveState(long uid, string key, string v)
	{
		Bd2.Server.Common.Utils.GenericState.EnsureTable(_db);
		_db.Ado.ExecuteCommand("INSERT INTO GenericState (Uid, Field, Json, Source, UpdateTime) VALUES (@uid, @f, @v, 'Pvp', @t) ON CONFLICT(Uid, Field) DO UPDATE SET Json = excluded.Json, UpdateTime = excluded.UpdateTime", new { uid, f = key, v, t = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
	}

	private bool TotalWarClaim(long uid, int id)
	{
		string key = "TotalWarRewardClaimed";
		Bd2.Server.Common.Utils.GenericState.EnsureTable(_db);
		string json = _db.Ado.GetString("SELECT Json FROM GenericState WHERE Uid = @uid AND Field = @f", new { uid, f = key }) ?? "";
		HashSet<int> ids = new HashSet<int>(json.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
		if (!ids.Add(id)) return false;
		string v = string.Join(",", ids.OrderBy(x => x));
		_db.Ado.ExecuteCommand("INSERT INTO GenericState (Uid, Field, Json, Source, UpdateTime) VALUES (@uid, @f, @v, 'TotalWarReward', @t) ON CONFLICT(Uid, Field) DO UPDATE SET Json = excluded.Json, UpdateTime = excluded.UpdateTime", new { uid, f = key, v, t = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
		return true;
	}
}
