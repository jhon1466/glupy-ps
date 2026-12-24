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

// Caza de monstruos y expediciones de caza (2.40.16).
public class GameMonsterHuntService : IGameMonsterHuntService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameMonsterHuntService> _logger;

	public GameMonsterHuntService(ISqlSugarClient db, ILogger<GameMonsterHuntService> logger)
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
		DateTime now = DateTime.UtcNow;
		return now.Year * 10000 + now.Month * 100 + now.Day;
	}

	private static D.HuntDispatchTable? FindDispatch(int groupId, int dispatchId)
	{
		return DesignCache.Get("HuntDispatchTable", D.HuntDispatchTable.Parser)
			.FirstOrDefault(x => x.GroupId == groupId && x.Id == dispatchId);
	}

	private MonsterHuntProgressDao EnsureProgress(long uid, int season = 1)
	{
		MonsterHuntProgressDao p = _db.Queryable<MonsterHuntProgressDao>().First(x => x.Uid == uid && x.Season == season);
		if (p == null)
		{
			p = new MonsterHuntProgressDao
			{
				Uid = uid,
				Season = season,
				MonsterHuntId = 1,
				Level = 1,
				StartHp = 100000,
				PresetSlotCount = 10
			};
			p.Index = _db.Insertable(p).ExecuteReturnIdentity();
		}
		return p;
	}

	private static MonsterHuntUserDBInfo ToUserDb(MonsterHuntProgressDao p)
	{
		return new MonsterHuntUserDBInfo
		{
			Season = p.Season,
			MonsterHuntId = p.MonsterHuntId,
			Level = p.Level,
			StartHp = p.StartHp,
			HighestFirstTurnDamage = p.HighestFirstTurnDamage,
			HighestHp = p.HighestHp,
			HighestHpDate = p.HighestHpDate,
			CurrentLevelHighestDamage = p.CurrentLevelHighestDamage,
			DailyHighestDamage = p.DailyHighestDamage,
			SeasonReward = p.SeasonRewardClaimed,
			DailyRewardLevel = p.DailyRewardLevel,
			DailyRewardDate = p.DailyRewardDate
		};
	}

	private bool SpendHuntingAp(long uid, int apNeeded, bool freeOnly, out int usedFree, out int usedBonus)
	{
		usedFree = 0;
		usedBonus = 0;
		if (apNeeded <= 0) return true;
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid);
		if (u == null) return false;
		int avail = freeOnly ? u.FreeHuntingAp : (u.FreeHuntingAp + u.BonusHuntingAp);
		if (avail < apNeeded) return false;

		usedFree = Math.Min(u.FreeHuntingAp, apNeeded);
		usedBonus = apNeeded - usedFree;
		u.FreeHuntingAp -= usedFree;
		u.BonusHuntingAp -= usedBonus;
		_db.Updateable(u).UpdateColumns(x => new { x.FreeHuntingAp, x.BonusHuntingAp }).ExecuteCommand();
		return true;
	}

	private void GrantDispatchRewards(long uid, D.HuntDispatchTable? table, int count, RewardDBInfoBundle bundle, bool commit)
	{
		int gold = 1000 * Math.Max(1, count) * (1 + Math.Max(0, table?.Difficulty ?? 0));
		if (commit)
		{
			InventoryOps.GrantReward(_db, uid, InventoryOps.Gold, 0, gold, bundle);
		}
		else
		{
			bundle.ViewItemInfo.Add(new ItemDBInfo { Type = InventoryOps.Gold, Id = 0, Count = gold });
		}

		if (table != null && table.VisualItemType.Count > 0)
		{
			int take = Math.Min(3, Math.Min(table.VisualItemType.Count, table.VisualItemId.Count));
			for (int i = 0; i < take; i++)
			{
				int t = table.VisualItemType[i];
				int id = table.VisualItemId[i];
				int qty = Math.Max(1, count * 2);
				if (t <= 0) continue;
				if (commit) InventoryOps.GrantReward(_db, uid, t, id, qty, bundle);
				else bundle.ViewItemInfo.Add(new ItemDBInfo { Type = t, Id = id, Count = qty });
			}
		}
	}

	[BatchEndpoint(null)]
	public GameActionResult HuntDispatchStart(string data, string uid)
	{
		long self = long.Parse(uid);
		HuntDispatchStartRequest req = Parse(data, HuntDispatchStartRequest.Parser);
		int count = req.Count;
		if (count <= 0) return ResultUtil.CreateErrorResult(-1);
		D.HuntDispatchTable? table = FindDispatch(req.HuntDispatchGroupId, req.HuntDispatchId);
		if (table == null) return ResultUtil.CreateErrorResult(-1);

		if (_db.Queryable<HuntDispatchRunDao>().Any(x => x.Uid == self && x.GroupId == req.HuntDispatchGroupId && x.DispatchId == req.HuntDispatchId))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		int apCost = Math.Max(1, table.ApPerTime) * count;
		if (!SpendHuntingAp(self, apCost, false, out int usedFree, out int usedBonus))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		long now = ResetTimes.NowMs();
		long end = now + (long)Math.Max(1, table.ClearTime) * 1000L;
		HuntDispatchRunDao run = new HuntDispatchRunDao
		{
			Uid = self,
			GroupId = req.HuntDispatchGroupId,
			DispatchId = req.HuntDispatchId,
			Count = count,
			StartTime = now,
			EndTime = end,
			DecreaseFreeAp = usedFree,
			DecreaseCashAp = usedBonus
		};
		_db.Insertable(run).ExecuteCommand();

		return ResultUtil.CreateResult(new HuntDispatchStartResponse
		{
			HuntDispatchInfo = new HuntDispatchDBInfo
			{
				HuntDispatchGroupId = run.GroupId,
				HuntDispatchId = run.DispatchId,
				Count = run.Count,
				StartTime = run.StartTime,
				EndTime = run.EndTime,
				DecreaseFreeApCount = run.DecreaseFreeAp,
				DecreaseCashApCount = run.DecreaseCashAp
			}
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult HuntDispatchRewardPreview(string data, string uid)
	{
		long self = long.Parse(uid);
		HuntDispatchRewardPreviewRequest req = Parse(data, HuntDispatchRewardPreviewRequest.Parser);
		HuntDispatchRunDao run = _db.Queryable<HuntDispatchRunDao>()
			.First(x => x.Uid == self && x.GroupId == req.HuntDispatchGroupId && x.DispatchId == req.HuntDispatchId);
		D.HuntDispatchTable? table = FindDispatch(req.HuntDispatchGroupId, req.HuntDispatchId);

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		int count = run?.Count ?? 1;
		GrantDispatchRewards(self, table, count, bundle, false);
		return ResultUtil.CreateResult(new HuntDispatchRewardPreviewResponse
		{
			CurrentPlayCount = count,
			RewardInfoBundle = bundle,
			IsNotReturnFreeAp = false
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult HuntDispatchEnd(string data, string uid)
	{
		long self = long.Parse(uid);
		HuntDispatchEndRequest req = Parse(data, HuntDispatchEndRequest.Parser);
		HuntDispatchRunDao run = _db.Queryable<HuntDispatchRunDao>()
			.First(x => x.Uid == self && x.GroupId == req.HuntDispatchGroupId && x.DispatchId == req.HuntDispatchId);
		if (run == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		D.HuntDispatchTable? table = FindDispatch(run.GroupId, run.DispatchId);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		GrantDispatchRewards(self, table, run.Count, bundle, true);
		_db.Deleteable<HuntDispatchRunDao>().Where(x => x.Index == run.Index).ExecuteCommand();
		return ResultUtil.CreateResult(new HuntDispatchEndResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult HuntDispatchMulti(string data, string uid)
	{
		long self = long.Parse(uid);
		HuntDispatchMultiRequest req = Parse(data, HuntDispatchMultiRequest.Parser);
		if (req.DispatchInfo.Count == 0) return ResultUtil.CreateErrorResult(-1);

		int totalAp = 0;
		List<(D.HuntDispatchTable table, int count)> plan = new List<(D.HuntDispatchTable, int)>();
		foreach (HuntDispatchMultiInfo item in req.DispatchInfo)
		{
			if (item.Count <= 0) return ResultUtil.CreateErrorResult(-1);
			D.HuntDispatchTable? t = FindDispatch(item.HuntDispatchGroupId, item.HuntDispatchId);
			if (t == null) return ResultUtil.CreateErrorResult(-1);
			totalAp += Math.Max(1, t.ApPerTime) * item.Count;
			plan.Add((t, item.Count));
		}

		if (!SpendHuntingAp(self, totalAp, req.IsFreeApOnly, out _, out _))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		foreach (var entry in plan)
		{
			GrantDispatchRewards(self, entry.table, entry.count, bundle, true);
		}
		return ResultUtil.CreateResult(new HuntDispatchMultiResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult HuntingGroundEnter(string data, string uid)
	{
		HuntingGroundEnterRequest req = Parse(data, HuntingGroundEnterRequest.Parser);
		HuntingGroundEnterResponse res = new HuntingGroundEnterResponse();
		for (int i = 1; i <= 5; i++)
		{
			res.MonsterInfo.Add(new MonsterDBInfo
			{
				MonsterId = req.HuntingGroundId * 100 + i,
				BattleDeck = i,
				GroupId = req.HuntingGroundId,
				ActiveFlag = true
			});
		}
		return ResultUtil.CreateResult(res);
	}

	private void SaveTeamDeck(long uid, MonsterHuntDeckDBInfo deck)
	{
		string b64 = Convert.ToBase64String(deck.ToByteArray());
		MonsterHuntTeamDeckDao row = _db.Queryable<MonsterHuntTeamDeckDao>().First(x => x.Uid == uid && x.Team == deck.Team);
		if (row == null)
		{
			_db.Insertable(new MonsterHuntTeamDeckDao { Uid = uid, Team = deck.Team, DataBase64 = b64 }).ExecuteCommand();
		}
		else
		{
			row.DataBase64 = b64;
			_db.Updateable(row).ExecuteCommand();
		}
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntChangeTeam(string data, string uid)
	{
		long self = long.Parse(uid);
		MonsterHuntChangeTeamRequest req = Parse(data, MonsterHuntChangeTeamRequest.Parser);
		if (req.MonsterHuntDeckInfo != null)
		{
			SaveTeamDeck(self, req.MonsterHuntDeckInfo);
		}
		return ResultUtil.CreateResult(new MonsterHuntChangeTeamResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntDeckSave(string data, string uid)
	{
		long self = long.Parse(uid);
		MonsterHuntDeckSaveRequest req = Parse(data, MonsterHuntDeckSaveRequest.Parser);
		foreach (MonsterHuntDeckDBInfo d in req.MonsterHuntDeckInfo)
		{
			SaveTeamDeck(self, d);
		}
		return ResultUtil.CreateResult(new MonsterHuntDeckSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntPresetInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, MonsterHuntPresetInfoRequest.Parser);
		List<MonsterHuntPresetDao> rows = _db.Queryable<MonsterHuntPresetDao>().Where(x => x.Uid == self).OrderBy(x => x.Slot).ToList();
		MonsterHuntPresetInfoResponse res = new MonsterHuntPresetInfoResponse();
		foreach (MonsterHuntPresetDao r in rows)
		{
			PresetDBInfo p = string.IsNullOrEmpty(r.DataBase64)
				? new PresetDBInfo()
				: PresetDBInfo.Parser.ParseFrom(Convert.FromBase64String(r.DataBase64));
			p.Slot = r.Slot;
			p.PresetName = r.Name ?? "";
			p.PresetResourceId = r.ResourceId;
			p.PresetResourceColor = r.ResourceColor;
			res.PresetInfo.Add(p);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntPresetSave(string data, string uid)
	{
		long self = long.Parse(uid);
		MonsterHuntPresetSaveRequest req = Parse(data, MonsterHuntPresetSaveRequest.Parser);
		if (req.PresetInfo == null) return ResultUtil.CreateErrorResult(-1);
		MonsterHuntProgressDao prog = EnsureProgress(self);
		if (req.PresetInfo.Slot < 1 || req.PresetInfo.Slot > Math.Max(10, prog.PresetSlotCount))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		string b64 = Convert.ToBase64String(req.PresetInfo.ToByteArray());
		MonsterHuntPresetDao row = _db.Queryable<MonsterHuntPresetDao>().First(x => x.Uid == self && x.Slot == req.PresetInfo.Slot);
		if (row == null)
		{
			_db.Insertable(new MonsterHuntPresetDao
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
		return ResultUtil.CreateResult(new MonsterHuntPresetSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntPresetInfoChange(string data, string uid)
	{
		long self = long.Parse(uid);
		MonsterHuntPresetInfoChangeRequest req = Parse(data, MonsterHuntPresetInfoChangeRequest.Parser);
		MonsterHuntPresetDao row = _db.Queryable<MonsterHuntPresetDao>().First(x => x.Uid == self && x.Slot == req.Slot);
		if (row == null) return ResultUtil.CreateErrorResult(-1);
		row.Name = (req.PresetName ?? "").Trim();
		row.ResourceId = req.PresetResourceId;
		row.ResourceColor = req.PresetResourceColor;
		_db.Updateable(row).ExecuteCommand();
		return ResultUtil.CreateResult(new MonsterHuntPresetInfoChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntPresetDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		MonsterHuntPresetDeleteRequest req = Parse(data, MonsterHuntPresetDeleteRequest.Parser);
		if (req.Slot.Count == 0) return ResultUtil.CreateErrorResult(-1);
		int[] slots = req.Slot.ToArray();
		_db.Deleteable<MonsterHuntPresetDao>().Where(x => x.Uid == self && slots.Contains(x.Slot)).ExecuteCommand();
		return ResultUtil.CreateResult(new MonsterHuntPresetDeleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntPresetSlotAdd(string data, string uid)
	{
		long self = long.Parse(uid);
		MonsterHuntPresetSlotAddRequest req = Parse(data, MonsterHuntPresetSlotAddRequest.Parser);
		if (req.AddCount <= 0 || req.AddCount > 30) return ResultUtil.CreateErrorResult(-1);
		InventoryOps.SpendResult sr = InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, req.AddCount * 100L);
		if (!sr.Ok) return ResultUtil.CreateErrorResult(-1);
		MonsterHuntProgressDao prog = EnsureProgress(self);
		prog.PresetSlotCount += req.AddCount;
		_db.Updateable(prog).UpdateColumns(x => new { x.PresetSlotCount }).ExecuteCommand();
		return ResultUtil.CreateResult(new MonsterHuntPresetSlotAddResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntPresetUse(string data, string uid)
	{
		long self = long.Parse(uid);
		MonsterHuntPresetUseRequest req = Parse(data, MonsterHuntPresetUseRequest.Parser);
		MonsterHuntPresetDao row = _db.Queryable<MonsterHuntPresetDao>().First(x => x.Uid == self && x.Slot == req.Slot);
		if (row == null) return ResultUtil.CreateErrorResult(-1);
		PresetDBInfo preset = string.IsNullOrEmpty(row.DataBase64)
			? new PresetDBInfo()
			: PresetDBInfo.Parser.ParseFrom(Convert.FromBase64String(row.DataBase64));

		MonsterHuntPresetUseResponse res = new MonsterHuntPresetUseResponse();
		List<PresetDeckDBInfo> used = Bd2.Server.Common.Managers.PresetApply.Apply(_db, self, preset.DeckInfo, res.CharEquipInfo);
		if (used.Count == 0) return ResultUtil.CreateErrorResult(-1);
		foreach (PresetDeckDBInfo d in used) res.CharInfo.Add(GameEquipExtraService.GetCharDb(_db, self, d.DeckBaseInfo.CharInvenIndex));
		foreach (var grp in used.GroupBy(d => d.Team))
		{
			MonsterHuntDeckDBInfo mhDeck = new MonsterHuntDeckDBInfo { Team = grp.Key };
			foreach (PresetDeckDBInfo pd in grp)
			{
				if (pd.DeckBaseInfo != null) mhDeck.DeckInfo.Add(pd.DeckBaseInfo);
			}
			SaveTeamDeck(self, mhDeck);
			res.MonsterHuntDeckInfo.Add(mhDeck);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntQuickBattle(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, MonsterHuntQuickBattleRequest.Parser);
		MonsterHuntProgressDao prog = EnsureProgress(self);
		int today = TodayKey();
		if (prog.DailyRewardDayKey == today)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		prog.DailyRewardDayKey = today;
		prog.DailyRewardLevel = prog.Level;
		prog.DailyRewardDate = ResetTimes.NowMs();
		prog.DailyHighestDamage = Math.Max(prog.DailyHighestDamage, 50000L * prog.Level);
		prog.CurrentLevelHighestDamage = Math.Max(prog.CurrentLevelHighestDamage, prog.DailyHighestDamage);
		prog.HighestFirstTurnDamage = Math.Max(prog.HighestFirstTurnDamage, prog.DailyHighestDamage);
		_db.Updateable(prog).ExecuteCommand();

		RewardDBInfoBundle dailyBundle = new RewardDBInfoBundle();
		D.MonsterHuntRewardTable? rew = DesignCache.Get("MonsterHuntRewardTable", D.MonsterHuntRewardTable.Parser)
			.FirstOrDefault(x => x.Level == prog.Level);
		if (rew != null && rew.RewardType.Count > 0)
		{
			for (int i = 0; i < Math.Min(rew.RewardType.Count, rew.RewardCount.Count); i++)
			{
				int t = rew.RewardType[i];
				int id = (i < rew.RewardId.Count) ? rew.RewardId[i] : 0;
				int c = rew.RewardCount[i];
				if (t > 0 && c > 0) InventoryOps.GrantReward(_db, self, t, id, c, dailyBundle);
			}
		}


		return ResultUtil.CreateResult(new MonsterHuntQuickBattleResponse
		{
			MonsterHuntUserInfo = ToUserDb(prog),
			MonsterHuntRewardBundle = new RewardDBInfoBundle(),
			MonsterHuntDailyRewardBundle = dailyBundle,
			Rank = 1,
			RankTopPercent = 1.0
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntRankInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		MonsterHuntRankInfoRequest req = Parse(data, MonsterHuntRankInfoRequest.Parser);
		int season = Math.Max(1, req.Season);
		EnsureProgress(self, season);

		List<MonsterHuntProgressDao> all = _db.Queryable<MonsterHuntProgressDao>()
			.Where(x => x.Season == season)
			.ToList()
			.OrderByDescending(x => x.Level)
			.ThenByDescending(x => x.CurrentLevelHighestDamage)
			.ToList();

		MonsterHuntRankInfoResponse res = new MonsterHuntRankInfoResponse();
		int rank = 1;
		int total = Math.Max(1, all.Count);
		foreach (MonsterHuntProgressDao p in all)
		{
			UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == p.Uid);
			MonsterHuntRankUserInfo entry = new MonsterHuntRankUserInfo
			{
				OwnerIndex = p.Uid,
				UserId = u?.UserId ?? $"UID_{p.Uid}",
				UserExp = u?.Exp ?? 0,
				PortraitCostumeId = u?.PortraitCostumeId ?? 101,
				Rank = rank,
				Score = p.CurrentLevelHighestDamage,
				RankTopPercent = Math.Round((double)rank * 100.0 / total, 2)
			};
			res.UserRankInfo.Add(entry);
			if (p.Uid == self) res.MyRankInfo = entry;
			rank++;
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntSeasonReward(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, MonsterHuntSeasonRewardRequest.Parser);
		MonsterHuntProgressDao prog = EnsureProgress(self);
		if (prog.SeasonRewardClaimed)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		prog.SeasonRewardClaimed = true;
		_db.Updateable(prog).UpdateColumns(x => new { x.SeasonRewardClaimed }).ExecuteCommand();

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		// Recompensa de temporada por puesto (ContentsRankRewardTable, contenido 3 = caza de monstruos).
		int mhRank = 1 + _db.Queryable<MonsterHuntProgressDao>().Count(x => x.Season == prog.Season && x.CurrentLevelHighestDamage > prog.CurrentLevelHighestDamage);
		List<D.ContentsRankRewardTable> rr = DesignCache.Get("ContentsRankRewardTable", D.ContentsRankRewardTable.Parser).Where(x => x.ContentsType == 3).ToList();
		List<D.ContentsRankRewardTable> season = rr.Where(x => x.Season == prog.Season).ToList();
		if (season.Count == 0) season = rr.Where(x => x.Season == 0).ToList();
		D.ContentsRankRewardTable row = season.Where(x => x.Rank >= mhRank).OrderBy(x => x.Rank).FirstOrDefault() ?? season.OrderByDescending(x => x.Rank).FirstOrDefault();
		if (row != null) TableReward.Give(_db, self, row.RewardType, row.RewardId, row.RewardCount, bundle);
		return ResultUtil.CreateResult(new MonsterHuntSeasonRewardResponse
		{
			Rank = mhRank,
			Score = prog.CurrentLevelHighestDamage,
			MonsterHuntId = prog.MonsterHuntId,
			RewardInfoBundle = bundle,
			RankTopPercent = 1.0
		});
	}
}
