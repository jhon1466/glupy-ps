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

// Coliseo (22 endpoints, 2.40.16): emparejamiento, combates, bendiciones, mazos, presets, historial y ranking.
public class GameColosseumService : IGameColosseumService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameColosseumService> _logger;

	public GameColosseumService(ISqlSugarClient db, ILogger<GameColosseumService> logger)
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

	private ColosseumStateDao EnsureState(long uid, int season = 1)
	{
		ColosseumStateDao s = _db.Queryable<ColosseumStateDao>().First(x => x.Uid == uid && x.Season == season);
		if (s == null)
		{
			s = new ColosseumStateDao { Uid = uid, Season = season, Vp = 1000, ApFree = 10, PresetSlotCount = 10 };
			s.Index = _db.Insertable(s).ExecuteReturnIdentity();
		}
		else if (s.ApBuyDayKey != TodayKey())
		{
			s.ApBuyDayKey = TodayKey();
			s.ApBuyCount = 0;
			_db.Updateable(s).UpdateColumns(x => new { x.ApBuyDayKey, x.ApBuyCount }).ExecuteCommand();
		}
		return s;
	}

	private static IEnumerable<int> SplitInts(string? csv)
	{
		if (string.IsNullOrWhiteSpace(csv)) yield break;
		foreach (string p in csv.Split(','))
			if (int.TryParse(p, out int v)) yield return v;
	}

	private static ColosseumDeckSaveRequest DecodeDeck(string? b64)
	{
		if (string.IsNullOrEmpty(b64)) return new ColosseumDeckSaveRequest();
		try { return ColosseumDeckSaveRequest.Parser.ParseFrom(Convert.FromBase64String(b64)); }
		catch { return new ColosseumDeckSaveRequest(); }
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumApBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumApBuyRequest req = Parse(data, ColosseumApBuyRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();

		if (req.DecreaseItemInfo.Count > 0)
		{
			foreach (ItemMaterialInfo m in req.DecreaseItemInfo)
			{
				if (m.Type > 0 && m.Count > 0 && InventoryOps.GetBalance(_db, self, m.Type, m.Id) < m.Count)
					return ResultUtil.CreateErrorResult(-1);
			}
			foreach (ItemMaterialInfo m in req.DecreaseItemInfo)
			{
				if (m.Type > 0 && m.Count > 0)
					InventoryOps.Spend(_db, self, m.Type, m.Id, m.Count);
			}
		}
		else
		{
			InventoryOps.SpendResult sr = InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, 50);
			if (!sr.Ok) return ResultUtil.CreateErrorResult(-1);
		}

		s.ApFree += 5;
		s.ApBuyCount += 1;
		_db.Updateable(s).UpdateColumns(x => new { x.ApFree, x.ApBuyCount }).ExecuteCommand();
		return ResultUtil.CreateResult(new ColosseumApBuyResponse { RewardInfoBundle = bundle, ApBuyCount = s.ApBuyCount });
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumBattleCountReset(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumBattleCountResetRequest req = Parse(data, ColosseumBattleCountResetRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		long now = ResetTimes.NowMs();
		if (req.ResetType == 1) { s.DefenseWin = 0; s.DefenseLose = 0; s.DefenseResetDate = now; }
		else { s.AttackWin = 0; s.AttackLose = 0; s.AttackResetDate = now; }
		_db.Updateable(s).ExecuteCommand();
		return ResultUtil.CreateResult(new ColosseumBattleCountResetResponse { ResetTime = now });
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumBattleMatching(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumBattleMatchingRequest req = Parse(data, ColosseumBattleMatchingRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		if (req.IsReload)
		{
			s.MatchReloadCount += 1;
			_db.Updateable(s).UpdateColumns(x => new { x.MatchReloadCount }).ExecuteCommand();
		}

		List<UserInfoDao> rivals = _db.Queryable<UserInfoDao>().Where(x => x.OwnerIndex != self).Take(3).ToList();
		if (rivals.Count == 0)
		{
			UserInfoDao selfU = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
			if (selfU != null) rivals.Add(selfU);
		}

		ColosseumBattleMatchingResponse res = new ColosseumBattleMatchingResponse
		{
			UserVp = s.Vp,
			UserRank = 1,
			FirstAttackTeam = 0,
			MatchReloadCount = s.MatchReloadCount
		};
		foreach (UserInfoDao r in rivals)
		{
			ColosseumStateDao rs = EnsureState(r.OwnerIndex);
			res.EnemyInfo.Add(new ColosseumMatchEnemyInfo
			{
				EnemyOwnerIndex = r.OwnerIndex,
				EnemyUserId = r.UserId ?? $"Rival_{r.OwnerIndex}",
				EnemyExp = r.Exp,
				EnemyVp = rs.Vp,
				EnemyPortraitCostumeId = r.PortraitCostumeId,
				BattleRandomSeed = Random.Shared.Next(1, 999999),
				EnemyTopPercent = 10.0
			});
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumBattleStart(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumBattleStartRequest req = Parse(data, ColosseumBattleStartRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		if (s.ApFree <= 0) return ResultUtil.CreateErrorResult(-1);
		s.ApFree -= 1;
		_db.Updateable(s).UpdateColumns(x => new { x.ApFree }).ExecuteCommand();

		UserInfoDao enemy = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == req.EnemyOwnerIndex);
		return ResultUtil.CreateResult(new ColosseumBattleStartResponse
		{
			EnemyInfo = new ColosseumMatchEnemyInfo
			{
				EnemyOwnerIndex = enemy?.OwnerIndex ?? req.EnemyOwnerIndex,
				EnemyUserId = enemy?.UserId ?? $"Rival_{req.EnemyOwnerIndex}",
				EnemyVp = 1000,
				BattleRandomSeed = Random.Shared.Next(1, 999999)
			}
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumBattleEnd(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumBattleEndRequest req = Parse(data, ColosseumBattleEndRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		bool win = req.BattleResult == 1;
		int changeVp = win ? 25 : -10;
		if (win) { s.WinCount++; s.AttackWin++; s.Vp += changeVp; }
		else { s.LoseCount++; s.AttackLose++; s.Vp = Math.Max(0, s.Vp + changeVp); }
		_db.Updateable(s).ExecuteCommand();

		_db.Insertable(new ColosseumHistoryDao
		{
			Uid = self,
			EnemyUid = 1,
			EnemyUserId = "Rival",
			BattleResult = req.BattleResult,
			ChangeVp = changeVp,
			TimeValue = ResetTimes.NowMs()
		}).ExecuteCommand();

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		InventoryOps.GrantReward(_db, self, InventoryOps.Gold, 0, win ? 5000 : 2000, bundle);
		return ResultUtil.CreateResult(new ColosseumBattleEndResponse
		{
			BattleResult = req.BattleResult,
			ChangeVp = changeVp,
			RewardInfoBundle = bundle,
			ResultTopPercent = 5.0
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumBattleHistory(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, ColosseumBattleHistoryRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		ColosseumBattleHistoryResponse res = new ColosseumBattleHistoryResponse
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
		foreach (ColosseumHistoryDao h in _db.Queryable<ColosseumHistoryDao>().Where(x => x.Uid == self).OrderByDescending(x => x.Index).Take(30).ToList())
		{
			res.AttackHistoryInfo.Add(new ColosseumBattleHistoryInfo
			{
				BattleIndex = h.Index,
				BattleResult = h.BattleResult,
				EnemyOwnerIndex = h.EnemyUid,
				EnemyUserId = h.EnemyUserId ?? "",
				ChangeVp = h.ChangeVp,
				TimeValue = h.TimeValue
			});
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumBattleReplayInfo(string data, string uid)
	{
		Parse(data, ColosseumBattleReplayInfoRequest.Parser);
		return ResultUtil.CreateResult(new ColosseumBattleReplayInfoResponse
		{
			BlueDeckFullInfo = new ColosseumDeckFullInfo(),
			RedDeckFullInfo = new ColosseumDeckFullInfo(),
			BattleRandomSeed = 1
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumBlessInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, ColosseumBlessInfoRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		ColosseumBlessInfoResponse res = new ColosseumBlessInfoResponse();
		res.AttackId.AddRange(SplitInts(s.AttackBlessCsv));
		res.DefenseId.AddRange(SplitInts(s.DefenseBlessCsv));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumBlessSave(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumBlessSaveRequest req = Parse(data, ColosseumBlessSaveRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		foreach (ColosseumBlessSaveInfo b in req.BlessInfo)
		{
			string csv = string.Join(",", b.Id);
			if (b.DeckType == 1) s.DefenseBlessCsv = csv;
			else s.AttackBlessCsv = csv;
		}
		_db.Updateable(s).UpdateColumns(x => new { x.AttackBlessCsv, x.DefenseBlessCsv }).ExecuteCommand();
		return ResultUtil.CreateResult(new ColosseumBlessSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumContentsItemRenew(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, ColosseumContentsItemRenewRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		ColosseumDeckSaveRequest d = DecodeDeck(s.DeckBase64);
		ColosseumContentsItemRenewResponse res = new ColosseumContentsItemRenewResponse();
		res.DeckItemInfo.AddRange(d.ContentsItemInfo);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumDeckInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, ColosseumDeckInfoRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		ColosseumDeckSaveRequest d = DecodeDeck(s.DeckBase64);
		ColosseumDeckInfoResponse res = new ColosseumDeckInfoResponse();
		res.DeckInfo.AddRange(d.DeckInfo);
		res.DeckItemInfo.AddRange(d.ContentsItemInfo);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumDeckSave(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumDeckSaveRequest req = Parse(data, ColosseumDeckSaveRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		s.DeckBase64 = Convert.ToBase64String(req.ToByteArray());
		_db.Updateable(s).UpdateColumns(x => new { x.DeckBase64 }).ExecuteCommand();
		return ResultUtil.CreateResult(new ColosseumDeckSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumPresetInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, ColosseumPresetInfoRequest.Parser);
		ColosseumPresetInfoResponse res = new ColosseumPresetInfoResponse();
		foreach (ColosseumPresetDao r in _db.Queryable<ColosseumPresetDao>().Where(x => x.Uid == self).OrderBy(x => x.Slot).ToList())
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
	public GameActionResult ColosseumPresetSave(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumPresetSaveRequest req = Parse(data, ColosseumPresetSaveRequest.Parser);
		if (req.PresetInfo == null) return ResultUtil.CreateErrorResult(-1);
		ColosseumStateDao s = EnsureState(self);
		if (req.PresetInfo.Slot < 1 || req.PresetInfo.Slot > Math.Max(10, s.PresetSlotCount)) return ResultUtil.CreateErrorResult(-1);
		string b64 = Convert.ToBase64String(req.PresetInfo.ToByteArray());
		ColosseumPresetDao row = _db.Queryable<ColosseumPresetDao>().First(x => x.Uid == self && x.Slot == req.PresetInfo.Slot);
		if (row == null)
		{
			_db.Insertable(new ColosseumPresetDao { Uid = self, Slot = req.PresetInfo.Slot, Name = req.PresetInfo.PresetName ?? "", ResourceId = req.PresetInfo.PresetResourceId, ResourceColor = req.PresetInfo.PresetResourceColor, DataBase64 = b64 }).ExecuteCommand();
		}
		else
		{
			row.Name = req.PresetInfo.PresetName ?? "";
			row.ResourceId = req.PresetInfo.PresetResourceId;
			row.ResourceColor = req.PresetInfo.PresetResourceColor;
			row.DataBase64 = b64;
			_db.Updateable(row).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new ColosseumPresetSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumPresetInfoChange(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumPresetInfoChangeRequest req = Parse(data, ColosseumPresetInfoChangeRequest.Parser);
		ColosseumPresetDao row = _db.Queryable<ColosseumPresetDao>().First(x => x.Uid == self && x.Slot == req.Slot);
		if (row == null) return ResultUtil.CreateErrorResult(-1);
		row.Name = (req.PresetName ?? "").Trim();
		row.ResourceId = req.PresetResourceId;
		row.ResourceColor = req.PresetResourceColor;
		_db.Updateable(row).ExecuteCommand();
		return ResultUtil.CreateResult(new ColosseumPresetInfoChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumPresetDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumPresetDeleteRequest req = Parse(data, ColosseumPresetDeleteRequest.Parser);
		int[] slots = req.Slot.ToArray();
		_db.Deleteable<ColosseumPresetDao>().Where(x => x.Uid == self && slots.Contains(x.Slot)).ExecuteCommand();
		return ResultUtil.CreateResult(new ColosseumPresetDeleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumPresetSlotAdd(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumPresetSlotAddRequest req = Parse(data, ColosseumPresetSlotAddRequest.Parser);
		if (req.AddCount <= 0 || req.AddCount > 30) return ResultUtil.CreateErrorResult(-1);
		if (!InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, req.AddCount * 100L).Ok) return ResultUtil.CreateErrorResult(-1);
		ColosseumStateDao s = EnsureState(self);
		s.PresetSlotCount += req.AddCount;
		_db.Updateable(s).UpdateColumns(x => new { x.PresetSlotCount }).ExecuteCommand();
		return ResultUtil.CreateResult(new ColosseumPresetSlotAddResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumPresetUse(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumPresetUseRequest req = Parse(data, ColosseumPresetUseRequest.Parser);
		ColosseumPresetDao row = _db.Queryable<ColosseumPresetDao>().First(x => x.Uid == self && x.Slot == req.Slot);
		if (row == null) return ResultUtil.CreateErrorResult(-1);
		PresetDBInfo p = string.IsNullOrEmpty(row.DataBase64) ? new PresetDBInfo() : PresetDBInfo.Parser.ParseFrom(Convert.FromBase64String(row.DataBase64));
		ColosseumPresetUseResponse res = new ColosseumPresetUseResponse();
		res.BlessInfo.AddRange(p.BlessInfo);
		// El coliseo lleva traje propio en la formación: no cambia el que llevan puesto los personajes.
		foreach (PresetDeckDBInfo d in Bd2.Server.Common.Managers.PresetApply.Owned(_db, self, p.DeckInfo))
		{
			res.DeckInfo.Add(new ColosseumDeckInfo { CharInvenIndex = d.DeckBaseInfo.CharInvenIndex, Position = d.DeckBaseInfo.Position, Sequence = d.DeckBaseInfo.Sequence, CostumeInvenIndex = d.CostumeInvenIndex });
		}
		if (res.DeckInfo.Count == 0) return ResultUtil.CreateErrorResult(-1);
		ColosseumStateDao s = EnsureState(self);
		ColosseumDeckSaveRequest deck = DecodeDeck(s.DeckBase64);
		deck.DeckInfo.Clear();
		deck.DeckInfo.AddRange(res.DeckInfo);
		s.DeckBase64 = Convert.ToBase64String(deck.ToByteArray());
		_db.Updateable(s).UpdateColumns(x => new { x.DeckBase64 }).ExecuteCommand();
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumPromotionRewardInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, ColosseumPromotionRewardInfoRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		ColosseumPromotionRewardInfoResponse res = new ColosseumPromotionRewardInfoResponse();
		res.PromotionRewardId.AddRange(SplitInts(s.PromotionRewardsCsv));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumRankDetail(string data, string uid)
	{
		ColosseumRankDetailRequest req = Parse(data, ColosseumRankDetailRequest.Parser);
		ColosseumStateDao s = EnsureState(req.TargetOwnerIndex);
		return ResultUtil.CreateResult(new ColosseumRankDetailResponse
		{
			OwnerIndex = req.TargetOwnerIndex,
			WinCount = s.WinCount,
			LoseCount = s.LoseCount,
			DeckInfo = new ColosseumDeckFullInfo()
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumRanking(string data, string uid)
	{
		long self = long.Parse(uid);
		ColosseumRankingRequest req = Parse(data, ColosseumRankingRequest.Parser);
		int season = Math.Max(1, req.Season);
		EnsureState(self, season);
		List<ColosseumStateDao> all = _db.Queryable<ColosseumStateDao>().Where(x => x.Season == season).ToList().OrderByDescending(x => x.Vp).ToList();
		ColosseumRankingResponse res = new ColosseumRankingResponse();
		int rank = 1;
		foreach (ColosseumStateDao st in all)
		{
			UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == st.Uid);
			ColosseumRankUserInfo row = new ColosseumRankUserInfo
			{
				OwnerIndex = st.Uid,
				UserId = u?.UserId ?? $"UID_{st.Uid}",
				UserExp = u?.Exp ?? 0,
				PortraitCostumeId = u?.PortraitCostumeId ?? 101,
				BaseInfo = new ColosseumUserBaseInfo { Vp = st.Vp, Rank = rank++, WinCount = st.WinCount, LoseCount = st.LoseCount }
			};
			res.UserRankingInfo.Add(row);
			if (st.Uid == self) res.MyRankingInfo = row;
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumSeasonReward(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, ColosseumSeasonRewardRequest.Parser);
		ColosseumStateDao s = EnsureState(self);
		if (s.SeasonRewardClaimed) return ResultUtil.CreateErrorResult(-1);
		s.SeasonRewardClaimed = true;
		_db.Updateable(s).UpdateColumns(x => new { x.SeasonRewardClaimed }).ExecuteCommand();
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		// Rango por porcentaje (ColosseumRankTable). Con tu servidor como único ranking, estás en el mejor puesto entre los jugadores.
		int players = Math.Max(1, _db.Queryable<ColosseumStateDao>().Count());
		int better = _db.Queryable<ColosseumStateDao>().Count(x => x.Vp > s.Vp);
		double pct = (better + 1) * 100.0 / players;
		D.ColosseumRankTable cr = TableReward.T("ColosseumRankTable", D.ColosseumRankTable.Parser).Where(x => x.TopPercent >= pct).OrderBy(x => x.TopPercent).FirstOrDefault()
			?? TableReward.T("ColosseumRankTable", D.ColosseumRankTable.Parser).OrderByDescending(x => x.TopPercent).FirstOrDefault();
		if (cr != null) TableReward.Give(_db, self, cr.SeasonRewardType, cr.SeasonRewardId, cr.SeasonRewardCount, bundle);
		return ResultUtil.CreateResult(new ColosseumSeasonRewardResponse
		{
			TopPercent = cr?.TopPercent ?? pct,
			Vp = s.Vp,
			RewardInfoBundle = bundle,
			RewardSeason = s.Season
		});
	}
}
