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

// Misiones, logros, eventos, MiniPuzzle, SpineInteraction, estatuas, bingo, supporters y ranking total (38 endpoints, 2.40.16).
public class GameMissionEventService : IGameMissionEventService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameMissionEventService> _logger;

	public GameMissionEventService(ISqlSugarClient db, ILogger<GameMissionEventService> logger)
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

	private HashSet<string> GetClaimed(long uid, out UserMiscStateDao st)
	{
		st = EnsureMisc(uid);
		if (string.IsNullOrWhiteSpace(st.ClaimedKeysJson)) return new HashSet<string>();
		try { return JsonConvert.DeserializeObject<HashSet<string>>(st.ClaimedKeysJson) ?? new HashSet<string>(); }
		catch { return new HashSet<string>(); }
	}

	private bool ClaimOnce(long uid, string key)
	{
		HashSet<string> keys = GetClaimed(uid, out UserMiscStateDao st);
		if (!keys.Add(key)) return false;
		st.ClaimedKeysJson = JsonConvert.SerializeObject(keys);
		_db.Updateable(st).UpdateColumns(x => new { x.ClaimedKeysJson }).ExecuteCommand();
		return true;
	}

	private bool SpendItems(long uid, IEnumerable<ItemDBInfo> items, RewardDBInfoBundle? bundle = null)
	{
		Dictionary<(int type, int id), long> totals = new Dictionary<(int type, int id), long>();
		foreach (ItemDBInfo it in items)
		{
			if (it.Count <= 0 || it.Type <= 0) continue;
			var k = (it.Type, it.Id);
			totals[k] = (totals.TryGetValue(k, out var cur) ? cur : 0) + it.Count;
		}
		foreach (var kv in totals)
			if (InventoryOps.GetBalance(_db, uid, kv.Key.type, kv.Key.id) < kv.Value) return false;
		foreach (var kv in totals)
		{
			InventoryOps.SpendResult sr = InventoryOps.Spend(_db, uid, kv.Key.type, kv.Key.id, kv.Value);
			if (!sr.Ok) return false;
		}
		return true;
	}

	private int EventContent(int scheduleId)
	{
		EventScheduleConfigDao s = _db.Queryable<EventScheduleConfigDao>().First(x => x.Id == scheduleId);
		return (s != null && s.EventId != 0) ? s.EventId : scheduleId;
	}

	private D.MiniGamePuzzleEventTable PuzzleEvent(int scheduleId)
	{
		int id = EventContent(scheduleId);
		return TableReward.T("MiniGamePuzzleEventTable", D.MiniGamePuzzleEventTable.Parser).FirstOrDefault(x => x.Id == id);
	}

	// Premio por completar la palabra/lámina: cuando estén abiertas todas las piezas que pide.
	private void GivePuzzleComplete(long uid, D.MiniGamePuzzleEventTable pz, int clearCount, HashSet<int> opened, RewardDBInfoBundle bundle)
	{
		foreach (D.PuzzleCompleteRewardGroupTable c in TableReward.T("PuzzleCompleteRewardGroupTable", D.PuzzleCompleteRewardGroupTable.Parser).Where(x => x.GroupId == pz.PuzzleCompleteRewardGroupId))
		{
			if (c.ClearCount != clearCount && TableReward.T("PuzzleCompleteRewardGroupTable", D.PuzzleCompleteRewardGroupTable.Parser).Any(x => x.GroupId == c.GroupId && x.Id == c.Id && x.ClearCount == clearCount)) continue;
			if (c.PuzzleRewardgroupId.Count == 0 || !c.PuzzleRewardgroupId.All(opened.Contains)) continue;
			if (!ClaimOnce(uid, $"pzword:{pz.Id}:{clearCount}:{c.Id}")) continue;
			TableReward.Give(_db, uid, c.RewardType, c.RewardId, c.RewardCount, bundle);
		}
	}

	// ---------- Misiones y logros ----------

	[BatchEndpoint(null)]
	public GameActionResult AchievementClear(string data, string uid)
	{
		long self = long.Parse(uid);
		AchievementClearRequest req = Parse(data, AchievementClearRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		int cleared = 0;
		int exp = 0;
		AchievementProgress.Repair(_db, self);
		foreach (AchievementClearInfo info in req.ClearInfo)
		{
			AchievementInfoDao row = _db.Queryable<AchievementInfoDao>().First(x => x.Uid == self && x.GroupId == info.GroupId);
			if (row == null) continue;
			List<D.AchievementTable> steps = TableReward.T("AchievementTable", D.AchievementTable.Parser)
				.Where(x => x.GroupId == info.GroupId && x.ContentsGroup == req.ContentsGroup).OrderBy(x => x.Id).ToList();
			foreach (int id in info.Id.OrderBy(x => x))
			{
				// Igual que el juego: solo el siguiente nivel, y solo si el progreso llega a lo que pide.
				D.AchievementTable a = steps.FirstOrDefault(x => x.Id > row.MaxClearId);
				if (a == null || a.Id != id || row.Value < a.ConditionValue) continue;
				row.MaxClearId = a.Id;
				_db.Updateable(row).UpdateColumns(x => new { x.MaxClearId }).ExecuteCommand();
				TableReward.Give(_db, self, a.RewardItemType, a.RewardItemId, a.RewardItemCount, bundle);
				exp += a.Exp;
				cleared++;
			}
		}
		if (cleared == 0) return ResultUtil.CreateErrorResult(-1);
		// La experiencia de los logros es la del nivel de cuenta: el juego la suma en pantalla y aquí se guarda.
		if (exp > 0) _db.Updateable<UserInfoDao>().SetColumns(x => x.Exp == x.Exp + exp).Where(x => x.OwnerIndex == self).ExecuteCommand();
		return ResultUtil.CreateResult(new AchievementClearResponse { AddExp = exp, RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult MissionUpdate(string data, string uid)
	{
		long self = long.Parse(uid);
		MissionUpdateRequest req = Parse(data, MissionUpdateRequest.Parser);
		foreach (MissionUpdateInfo u in req.UpdateInfo)
		{
			MissionProgressDao row = _db.Queryable<MissionProgressDao>()
				.First(x => x.Uid == self && x.GroupId == u.GroupId && x.MissionId == u.Id);
			int newVal = u.Value;
			if (row == null)
				_db.Insertable(new MissionProgressDao { Uid = self, GroupType = TableReward.T("MissionTable", D.MissionTable.Parser).FirstOrDefault(x => x.GroupId == u.GroupId && x.Id == u.Id)?.GroupType ?? 2, GroupId = u.GroupId, MissionId = u.Id, Value = newVal }).ExecuteCommand();
			else
			{
				newVal = Math.Max(row.Value, u.Value);
				row.Value = newVal;
				_db.Updateable(row).UpdateColumns(x => new { x.Value }).ExecuteCommand();
			}

			// Keep MissionInfoDao in sync so MissionInfo returns updated progress
			MissionInfoDao info = _db.Queryable<MissionInfoDao>()
				.First(x => x.Uid == self && x.GroupId == u.GroupId);
			if (info == null)
			{
				_db.Insertable(new MissionInfoDao { Uid = self, GroupId = u.GroupId, Value = newVal, IsComplete = 0, IsReward = 0 }).ExecuteCommand();
			}
			else if (newVal > info.Value)
			{
				info.Value = newVal;
				_db.Updateable(info).UpdateColumns(x => new { x.Value }).ExecuteCommand();
			}
		}
		return ResultUtil.CreateResult(new MissionUpdateResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MissionClear(string data, string uid)
	{
		long self = long.Parse(uid);
		MissionClearRequest req = Parse(data, MissionClearRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		List<D.MissionTable> rows = TableReward.T("MissionTable", D.MissionTable.Parser)
			.Where(x => x.GroupType == req.GroupType && x.GroupId == req.GroupId && (req.IsAll || x.Id == req.Id)).ToList();
		int got = 0;
		foreach (D.MissionTable m in rows)
		{
			// Si el juego ha informado el progreso de la misión, tiene que estar completa.
			MissionProgressDao prog = _db.Queryable<MissionProgressDao>().First(x => x.Uid == self && x.GroupId == m.GroupId && x.MissionId == m.Id);
			// Diarias y semanales: solo se cobran completas (el servidor cuenta su progreso).
			bool tracked = m.GroupType == 0 || m.GroupType == 1;
			if ((req.IsAll || tracked) && (prog == null || prog.Value < m.ConditionValue)) continue;
			if (!ClaimOnce(self, $"mission:{m.GroupType}:{m.GroupId}:{m.Id}:{req.EventId}")) continue;
			TableReward.Give(_db, self, m.RewardType, m.RewardId, m.RewardCount, bundle);
			// Un registro por misión cobrada (Value = id de la misión) para que MissionInfo la marque.
			_db.Insertable(new MissionInfoDao { Uid = self, GroupId = m.GroupId, Value = m.Id, IsComplete = 1, IsReward = 1 }).ExecuteCommand();
			got++;
		}
		if (got == 0) return ResultUtil.CreateErrorResult(-1);
		Bd2.Server.Common.Managers.MissionTracker.OnMissionClaimed(_db, self, req.GroupId, got);
		return ResultUtil.CreateResult(new MissionClearResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult MissionSectionReward(string data, string uid)
	{
		long self = long.Parse(uid);
		MissionSectionRewardRequest req = Parse(data, MissionSectionRewardRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		int got = 0;
		// Pide haber cobrado sectionValue misiones del mismo tipo en este periodo.
		int done = MissionTracker.ClaimedMissions(_db, self, req.GroupType);
		foreach (D.MissionSectionRewardTable r in TableReward.T("MissionSectionRewardTable", D.MissionSectionRewardTable.Parser).Where(x => x.GroupType == req.GroupType && (req.IsAll || x.Id == req.Id)))
		{
			if (done < r.SectionValue) continue;
			if (!ClaimOnce(self, $"msection:{r.GroupType}:{r.Id}")) continue;
			TableReward.Give(_db, self, r.RewardType, r.RewardId, r.RewardCount, bundle);
			got++;
		}
		if (got == 0) return ResultUtil.CreateErrorResult(-1);
		MissionSectionRewardResponse res = new MissionSectionRewardResponse();
		res.ItemInfo.AddRange(bundle.ItemInfo);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult DailyChallengeInfo(string data, string uid)
	{
		Parse(data, DailyChallengeInfoRequest.Parser);
		return ResultUtil.CreateResult(new DailyChallengeInfoResponse
		{
			Pvp = new PvpDailyChallengeInfo(),
			Colosseum = new ColosseumDailyChallengeInfo(),
			MonsterHunt = new MonsterHuntDailyChallengeInfo(),
			GuildRaid = new GuildRaidDailyChallengeInfo(),
			RogueLike = new RogueLikeDailyChallengeInfo(),
			TacticsBingo = new TacticsBingoDailyChallengeInfo(),
			Ib = new IbDailyChallengeInfo(),
			TotalWar = new TotalWarDailyChallengeInfo(),
			EvilCastle = new EvilCastleDailyChallengeInfo()
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult DailyStoryClear(string data, string uid)
	{
		long self = long.Parse(uid);
		DailyStoryClearRequest req = Parse(data, DailyStoryClearRequest.Parser);
		D.DailyStoryTable ds = TableReward.T("DailyStoryTable", D.DailyStoryTable.Parser).FirstOrDefault(x => x.Id == req.Id);
		if (ds == null || !ClaimOnce(self, $"dailystory:{req.Id}:{TodayKey()}")) return ResultUtil.CreateErrorResult(-1);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		TableReward.Give(_db, self, ds.RewardType, ds.RewardId, ds.RewardCount, bundle);
		return ResultUtil.CreateResult(new DailyStoryClearResponse { RewardInfoBundle = bundle, ClearInfo = req.Id });
	}

	[BatchEndpoint(null)]
	public GameActionResult CommunityReward(string data, string uid)
	{
		long self = long.Parse(uid);
		CommunityRewardRequest req = Parse(data, CommunityRewardRequest.Parser);
		if (!ClaimOnce(self, $"community:{req.Type}:{req.SubType}")) return ResultUtil.CreateErrorResult(-1);
		// El premio de comunidad (seguir redes oficiales) no está en las tablas del juego: no se inventa.
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		return ResultUtil.CreateResult(new CommunityRewardResponse { RewardInfoBundle = bundle });
	}

	// ---------- MiniPuzzle ----------

	private MiniPuzzleStateDao EnsurePuzzle(long uid, int scheduleId)
	{
		MiniPuzzleStateDao s = _db.Queryable<MiniPuzzleStateDao>().First(x => x.Uid == uid && x.EventScheduleId == scheduleId);
		if (s == null)
		{
			s = new MiniPuzzleStateDao { Uid = uid, EventScheduleId = scheduleId, ClearCount = 0, OpenedCsv = "" };
			s.Index = _db.Insertable(s).ExecuteReturnIdentity();
		}
		return s;
	}

	private static MiniPuzzleDBInfo ToPuzzleProto(MiniPuzzleStateDao s)
	{
		MiniPuzzleDBInfo p = new MiniPuzzleDBInfo { EventScheduleId = s.EventScheduleId, ClearCount = s.ClearCount };
		if (!string.IsNullOrWhiteSpace(s.OpenedCsv))
			foreach (string part in s.OpenedCsv.Split(','))
				if (int.TryParse(part, out int id)) p.PuzzleOpen.Add(id);
		return p;
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniPuzzleInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		MiniPuzzleInfoRequest req = Parse(data, MiniPuzzleInfoRequest.Parser);
		MiniPuzzleInfoResponse res = new MiniPuzzleInfoResponse();
		foreach (int sid in req.EventScheduleId.Distinct())
			res.MiniPuzzleInfo.Add(ToPuzzleProto(EnsurePuzzle(self, sid)));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniPuzzleOpen(string data, string uid)
	{
		long self = long.Parse(uid);
		MiniPuzzleOpenRequest req = Parse(data, MiniPuzzleOpenRequest.Parser);
		RewardDBInfoBundle openRew = new RewardDBInfoBundle();
		if (req.ConsumeItem.Count > 0 && !SpendItems(self, req.ConsumeItem, openRew)) return ResultUtil.CreateErrorResult(-1);

		MiniPuzzleStateDao s = EnsurePuzzle(self, req.EventScheduleId);
		MiniPuzzleDBInfo before = ToPuzzleProto(s);
		HashSet<int> opened = new HashSet<int>(before.PuzzleOpen);
		if (!opened.Add(req.PuzzleRewardId)) return ResultUtil.CreateErrorResult(-1);
		s.OpenedCsv = string.Join(",", opened.OrderBy(x => x));
		_db.Updateable(s).UpdateColumns(x => new { x.OpenedCsv }).ExecuteCommand();
		D.MiniGamePuzzleEventTable pz = PuzzleEvent(req.EventScheduleId);
		D.PuzzleRewardGroupTable pr = pz == null ? null : TableReward.T("PuzzleRewardGroupTable", D.PuzzleRewardGroupTable.Parser).FirstOrDefault(x => x.GroupId == pz.PuzzleRewardGroupId && x.Id == req.PuzzleRewardId && x.ClearCount == Math.Max(1, s.ClearCount + 1));
		pr ??= pz == null ? null : TableReward.T("PuzzleRewardGroupTable", D.PuzzleRewardGroupTable.Parser).FirstOrDefault(x => x.GroupId == pz.PuzzleRewardGroupId && x.Id == req.PuzzleRewardId);
		if (pr != null) TableReward.Give(_db, self, pr.RewardType, pr.RewardId, pr.RewardCount, openRew);
		RewardDBInfoBundle wordRew = new RewardDBInfoBundle();
		if (pz != null) GivePuzzleComplete(self, pz, s.ClearCount + 1, opened, wordRew);

		return ResultUtil.CreateResult(new MiniPuzzleOpenResponse
		{
			BeforePuzzleInfo = before,
			MiniPuzzleInfo = ToPuzzleProto(s),
			OpenReward = openRew,
			WordCompleteReward = wordRew
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniPuzzleAllOpen(string data, string uid)
	{
		long self = long.Parse(uid);
		MiniPuzzleAllOpenRequest req = Parse(data, MiniPuzzleAllOpenRequest.Parser);
		RewardDBInfoBundle openRew = new RewardDBInfoBundle();
		if (req.ConsumeItem.Count > 0 && !SpendItems(self, req.ConsumeItem, openRew)) return ResultUtil.CreateErrorResult(-1);
		MiniPuzzleStateDao s = EnsurePuzzle(self, req.EventScheduleId);
		MiniPuzzleDBInfo before = ToPuzzleProto(s);
		D.MiniGamePuzzleEventTable pz = PuzzleEvent(req.EventScheduleId);
		if (pz == null) return ResultUtil.CreateErrorResult(-1);
		HashSet<int> had = new HashSet<int>(before.PuzzleOpen);
		List<D.PuzzleRewardGroupTable> pieces = TableReward.T("PuzzleRewardGroupTable", D.PuzzleRewardGroupTable.Parser).Where(x => x.GroupId == pz.PuzzleRewardGroupId).GroupBy(x => x.Id).Select(g => g.FirstOrDefault(x => x.ClearCount == s.ClearCount + 1) ?? g.First()).ToList();
		foreach (D.PuzzleRewardGroupTable pr in pieces.Where(x => !had.Contains(x.Id)))
			TableReward.Give(_db, self, pr.RewardType, pr.RewardId, pr.RewardCount, openRew);
		HashSet<int> all = new HashSet<int>(pieces.Select(x => x.Id));
		RewardDBInfoBundle wordRew = new RewardDBInfoBundle();
		GivePuzzleComplete(self, pz, s.ClearCount + 1, all, wordRew);
		s.ClearCount += 1;
		s.OpenedCsv = string.Join(",", all.OrderBy(x => x));
		_db.Updateable(s).ExecuteCommand();

		return ResultUtil.CreateResult(new MiniPuzzleAllOpenResponse
		{
			BeforePuzzleInfo = before,
			MiniPuzzleInfo = ToPuzzleProto(s),
			OpenReward = openRew,
			WordCompleteReward = wordRew
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniPuzzleRenew(string data, string uid)
	{
		long self = long.Parse(uid);
		MiniPuzzleRenewRequest req = Parse(data, MiniPuzzleRenewRequest.Parser);
		MiniPuzzleStateDao s = EnsurePuzzle(self, req.EventScheduleId);
		MiniPuzzleDBInfo before = ToPuzzleProto(s);
		s.OpenedCsv = "";
		s.ClearCount += 1;
		_db.Updateable(s).ExecuteCommand();
		return ResultUtil.CreateResult(new MiniPuzzleRenewResponse { BeforePuzzleInfo = before, MiniPuzzleInfo = ToPuzzleProto(s) });
	}

	// ---------- Eventos, Quiz, Fireworks, Square, Statue, Bingo ----------

	[BatchEndpoint(null)]
	public GameActionResult EventExchangeReward(string data, string uid)
	{
		long self = long.Parse(uid);
		EventExchangeRewardRequest req = Parse(data, EventExchangeRewardRequest.Parser);
		int count = Math.Max(1, req.ExchangeCount);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (req.UseItemInfo.Count > 0 && !SpendItems(self, req.UseItemInfo, bundle)) return ResultUtil.CreateErrorResult(-1);
		// Canje de monedas de evento: cada canje sortea un premio del grupo del evento según su ratio.
		List<D.EventCoinExchangeTable> pool = TableReward.T("EventCoinExchangeTable", D.EventCoinExchangeTable.Parser).Where(x => x.GroupId == EventContent(req.EventUid)).ToList();
		if (pool.Count == 0) return ResultUtil.CreateErrorResult(-1);
		for (int i = 0; i < count; i++)
		{
			D.EventCoinExchangeTable e = pool[Math.Max(0, TableReward.Pick(pool.Select(x => x.Ratio).ToList()))];
			TableReward.Give(_db, self, e.RewardItemType, e.RewardItemId, e.RewardItemCount, bundle);
		}
		return ResultUtil.CreateResult(new EventExchangeRewardResponse
		{
			RewardInfoBundle = bundle,
			EventExchangeInfo = new EventExchangeDBInfo { EventUid = req.EventUid }
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult EventExchangeNextPageOpen(string data, string uid)
	{
		Parse(data, EventExchangeNextPageOpenRequest.Parser);
		return ResultUtil.CreateResult(new EventExchangeNextPageOpenResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult EventReward(string data, string uid)
	{
		long self = long.Parse(uid);
		EventRewardRequest req = Parse(data, EventRewardRequest.Parser);
		if (!ClaimOnce(self, $"evrew:{req.EventScheduleId}:{req.RewardGroupId}:{req.RewardId}")) return ResultUtil.CreateErrorResult(-1);
		// La respuesta no trae premio: el juego lo pide por su grupo de recompensa.
		TableReward.Group(_db, self, req.RewardGroupId, null);
		return ResultUtil.CreateResult(new EventRewardResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FireWorksReward(string data, string uid)
	{
		long self = long.Parse(uid);
		FireWorksRewardRequest req = Parse(data, FireWorksRewardRequest.Parser);
		List<D.FireworksTable> fws = TableReward.T("FireworksTable", D.FireworksTable.Parser).Where(x => x.GroupId == req.GroupId).ToList();
		if (fws.Count == 0 || !ClaimOnce(self, $"fw:{req.EventScheduleId}:{req.GroupId}:{TodayKey()}")) return ResultUtil.CreateErrorResult(-1);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		string nowT = DateTime.Now.ToString("HH:mm:ss");
		D.FireworksTable fw = fws.FirstOrDefault(x => string.CompareOrdinal(x.Startdate, nowT) <= 0 && string.CompareOrdinal(x.Enddate, nowT) >= 0) ?? fws[0];
		TableReward.Give(_db, self, fw.RewardType, fw.RewardId, fw.RewardCount, bundle);
		return ResultUtil.CreateResult(new FireWorksRewardResponse { RewardBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult NpcQuizInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		NpcQuizInfoRequest req = Parse(data, NpcQuizInfoRequest.Parser);
		HashSet<string> keys = GetClaimed(self, out _);
		NpcQuizInfoResponse res = new NpcQuizInfoResponse();
		string prefix = $"npcquiz:{req.EventUid}:";
		foreach (string k in keys.Where(x => x.StartsWith(prefix)))
		{
			string[] parts = k.Split(':');
			if (parts.Length == 4 && int.TryParse(parts[2], out int g) && int.TryParse(parts[3], out int id))
				res.Info.Add(new NpcQuizClearDBInfo { EventUid = req.EventUid, GroupId = g, Id = id });
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult NpcQuizClear(string data, string uid)
	{
		long self = long.Parse(uid);
		NpcQuizClearRequest req = Parse(data, NpcQuizClearRequest.Parser);
		D.NpcQuizTable q = TableReward.T("NpcQuizTable", D.NpcQuizTable.Parser).FirstOrDefault(x => x.GroupId == req.GroupId && x.Id == req.Id);
		if (q == null || !ClaimOnce(self, $"npcquiz:{req.EventUid}:{req.GroupId}:{req.Id}")) return ResultUtil.CreateErrorResult(-1);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		TableReward.Give(_db, self, q.RewardType, q.RewardId, q.RewardCount, bundle);
		return ResultUtil.CreateResult(new NpcQuizClearResponse
		{
			RewardInfoBundle = bundle,
			ClearInfo = new NpcQuizClearDBInfo { EventUid = req.EventUid, GroupId = req.GroupId, Id = req.Id }
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult SquareRewardInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		UserMiscStateDao st = EnsureMisc(self);
		return ResultUtil.CreateResult(new SquareRewardInfoResponse { IsObtainableDailyReward = (st.SquareRewardDayKey != TodayKey()) });
	}

	[BatchEndpoint(null)]
	public GameActionResult SquareReward(string data, string uid)
	{
		long self = long.Parse(uid);
		UserMiscStateDao st = EnsureMisc(self);
		int today = TodayKey();
		if (st.SquareRewardDayKey == today) return ResultUtil.CreateErrorResult(-1);
		st.SquareRewardDayKey = today;
		_db.Updateable(st).UpdateColumns(x => new { x.SquareRewardDayKey }).ExecuteCommand();
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		List<D.SquareRewardTable> sq = TableReward.T("SquareRewardTable", D.SquareRewardTable.Parser);
		D.SquareRewardTable pick = sq.Count == 0 ? null : sq[Math.Max(0, TableReward.Pick(sq.Select(x => x.RewardRatio).ToList()))];
		if (pick != null) TableReward.Give(_db, self, pick.RewardItemType, pick.RewardItemId, TableReward.Between(pick.MinRewardCount, pick.MaxRewardCount), bundle);
		return ResultUtil.CreateResult(new SquareRewardResponse { Id = pick?.Id ?? 0, RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult StatueHitInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		StatueHitInfoResponse res = new StatueHitInfoResponse();
		foreach (StatueHitStateDao r in _db.Queryable<StatueHitStateDao>().Where(x => x.Uid == self).ToList())
			res.IdCount.Add(new StatueHitCount { Id = r.StatueId, Count = r.Count, PersonalCount = r.Count });
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult StatueHit(string data, string uid)
	{
		long self = long.Parse(uid);
		StatueHitRequest req = Parse(data, StatueHitRequest.Parser);
		foreach (StatueHitCount h in req.HitInfo)
		{
			StatueHitStateDao row = _db.Queryable<StatueHitStateDao>().First(x => x.Uid == self && x.StatueId == h.Id);
			if (row == null)
				_db.Insertable(new StatueHitStateDao { Uid = self, StatueId = h.Id, Count = Math.Max(1, h.Count) }).ExecuteCommand();
			else
			{
				row.Count += Math.Max(1, h.Count);
				_db.Updateable(row).UpdateColumns(x => new { x.Count }).ExecuteCommand();
			}
		}
		return ResultUtil.CreateResult(new StatueHitResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult StatueObjectReward(string data, string uid)
	{
		long self = long.Parse(uid);
		StatueObjectRewardRequest req = Parse(data, StatueObjectRewardRequest.Parser);
		D.StatueRewardTable st = TableReward.T("StatueRewardTable", D.StatueRewardTable.Parser).FirstOrDefault(x => x.Id == req.Id);
		if (st == null || !ClaimOnce(self, $"statue:{req.Id}")) return ResultUtil.CreateErrorResult(-1);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		TableReward.Give(_db, self, st.RewardType, st.RewardId, st.RewardCount, bundle);
		return ResultUtil.CreateResult(new StatueObjectRewardResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult TacticsBingoInfo(string data, string uid)
	{
		TacticsBingoInfoRequest req = Parse(data, TacticsBingoInfoRequest.Parser);
		return ResultUtil.CreateResult(new TacticsBingoInfoResponse { EventScheduleId = req.EventScheduleId, GroupId = 1 });
	}

	[BatchEndpoint(null)]
	public GameActionResult TacticsBingoDeckSave(string data, string uid)
	{
		Parse(data, TacticsBingoDeckSaveRequest.Parser);
		return ResultUtil.CreateResult(new TacticsBingoDeckSaveResponse());
	}

	// ---------- SpineInteraction (9) ----------

	[BatchEndpoint(null)]
	public GameActionResult SpineInteractionAchievementSave(string data, string uid)
	{
		Parse(data, SpineInteractionAchievementSaveRequest.Parser);
		return ResultUtil.CreateResult(new SpineInteractionAchievementSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult SpineInteractionRecordInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		SpineInteractionRecordInfoResponse res = new SpineInteractionRecordInfoResponse();
		foreach (SpineRecordDao r in _db.Queryable<SpineRecordDao>().Where(x => x.Uid == self).ToList())
			res.RecordInfo.Add(new SpineInteractionRecordDBInfo { InvenIndex = r.Index, Id = r.SpineId, Name = r.Name ?? "", RecordDataS3Url = "" });
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult SpineInteractionRecordDetailInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		SpineInteractionRecordDetailInfoRequest req = Parse(data, SpineInteractionRecordDetailInfoRequest.Parser);
		SpineRecordDao r = _db.Queryable<SpineRecordDao>().First(x => x.Uid == self && x.Index == req.InvenIndex);
		if (r == null) return ResultUtil.CreateErrorResult(-1);
		ByteString bytes = string.IsNullOrEmpty(r.DataBase64) ? ByteString.Empty : ByteString.CopyFrom(Convert.FromBase64String(r.DataBase64));
		return ResultUtil.CreateResult(new SpineInteractionRecordDetailInfoResponse { RecordData = bytes });
	}

	[BatchEndpoint(null)]
	public GameActionResult SpineInteractionRecordSave(string data, string uid)
	{
		long self = long.Parse(uid);
		SpineInteractionRecordSaveRequest req = Parse(data, SpineInteractionRecordSaveRequest.Parser);
		SpineRecordDao r = new SpineRecordDao
		{
			Uid = self,
			SpineId = req.Id,
			Name = $"Record_{req.Id}",
			DataBase64 = Convert.ToBase64String(req.RecordData.ToByteArray())
		};
		r.Index = _db.Insertable(r).ExecuteReturnIdentity();
		return ResultUtil.CreateResult(new SpineInteractionRecordSaveResponse { InvenIndex = (int)r.Index, Name = r.Name, RecordDataS3Url = "" });
	}

	[BatchEndpoint(null)]
	public GameActionResult SpineInteractionRecordNameUpdate(string data, string uid)
	{
		long self = long.Parse(uid);
		SpineInteractionRecordNameUpdateRequest req = Parse(data, SpineInteractionRecordNameUpdateRequest.Parser);
		SpineRecordDao r = _db.Queryable<SpineRecordDao>().First(x => x.Uid == self && x.Index == req.InvenIndex);
		if (r == null) return ResultUtil.CreateErrorResult(-1);
		r.Name = (req.Name ?? "").Trim();
		_db.Updateable(r).UpdateColumns(x => new { x.Name }).ExecuteCommand();
		return ResultUtil.CreateResult(new SpineInteractionRecordNameUpdateResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult SpineInteractionRecordDataUpdate(string data, string uid)
	{
		long self = long.Parse(uid);
		SpineInteractionRecordDataUpdateRequest req = Parse(data, SpineInteractionRecordDataUpdateRequest.Parser);
		SpineRecordDao r = _db.Queryable<SpineRecordDao>().First(x => x.Uid == self && x.Index == req.InvenIndex);
		if (r == null) return ResultUtil.CreateErrorResult(-1);
		r.DataBase64 = Convert.ToBase64String(req.RecordData.ToByteArray());
		_db.Updateable(r).UpdateColumns(x => new { x.DataBase64 }).ExecuteCommand();
		return ResultUtil.CreateResult(new SpineInteractionRecordDataUpdateResponse { RecordDataS3Url = "" });
	}

	[BatchEndpoint(null)]
	public GameActionResult SpineInteractionRecordDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		SpineInteractionRecordDeleteRequest req = Parse(data, SpineInteractionRecordDeleteRequest.Parser);
		if (_db.Deleteable<SpineRecordDao>().Where(x => x.Uid == self && x.Index == req.InvenIndex).ExecuteCommand() == 0)
			return ResultUtil.CreateErrorResult(-1);
		return ResultUtil.CreateResult(new SpineInteractionRecordDeleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult SpineInteractionRewardInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		HashSet<string> keys = GetClaimed(self, out _);
		SpineInteractionRewardInfoResponse res = new SpineInteractionRewardInfoResponse();
		foreach (string k in keys.Where(x => x.StartsWith("spinerew:")))
		{
			string[] p = k.Split(':');
			if (p.Length == 4 && int.TryParse(p[1], out int ig) && int.TryParse(p[2], out int g) && int.TryParse(p[3], out int id))
				res.SpineRewardInfo.Add(new SpineInteractionRewardDBInfo { InteractionGroupId = ig, GroupId = g, Id = id });
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult SpineInteractionReward(string data, string uid)
	{
		long self = long.Parse(uid);
		SpineInteractionRewardRequest req = Parse(data, SpineInteractionRewardRequest.Parser);
		if (req.SpineRewardInfo == null) return ResultUtil.CreateErrorResult(-1);
		string key = $"spinerew:{req.SpineRewardInfo.InteractionGroupId}:{req.SpineRewardInfo.GroupId}:{req.SpineRewardInfo.Id}";
		D.InteractionRewardGroupTable ir = TableReward.T("InteractionRewardGroupTable", D.InteractionRewardGroupTable.Parser).FirstOrDefault(x => x.GroupId == req.SpineRewardInfo.GroupId && x.Id == req.SpineRewardInfo.Id);
		if (ir == null || !ClaimOnce(self, key)) return ResultUtil.CreateErrorResult(-1);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		TableReward.Give(_db, self, ir.RewardType, ir.RewardId, ir.RewardCount, bundle);
		return ResultUtil.CreateResult(new SpineInteractionRewardResponse { RewardInfoBundle = bundle });
	}

	// ---------- Supporters & TotalRanking ----------

	[BatchEndpoint(null)]
	public GameActionResult SupporterStatus(string data, string uid)
	{
		Parse(data, SupporterStatusRequest.Parser);
		return ResultUtil.CreateResult(new SupporterStatusResponse { DailyRewardClaimCount = 0 });
	}

	[BatchEndpoint(null)]
	public GameActionResult SupporterDetail(string data, string uid)
	{
		SupporterDetailRequest req = Parse(data, SupporterDetailRequest.Parser);
		return ResultUtil.CreateResult(new SupporterDetailResponse
		{
			SupporterInfo = new SupporterSlotInfo { OwnerIndex = req.TargetOwnerIndex, SlotIndex = req.SlotIndex }
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult SupporterRemove(string data, string uid)
	{
		long self = long.Parse(uid);
		SupporterRemoveRequest req = Parse(data, SupporterRemoveRequest.Parser);
		_db.Deleteable<GuildSupporterSlotDao>().Where(x => x.Uid == self && x.SlotIndex == req.SlotIndex).ExecuteCommand();
		return ResultUtil.CreateResult(new SupporterRemoveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult SupporterReward(string data, string uid)
	{
		long self = long.Parse(uid);
		SupporterRewardRequest req = Parse(data, SupporterRewardRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		SupporterRewardResponse res = new SupporterRewardResponse { RewardBundle = bundle };
		foreach (long id in req.Id)
		{
			// Premio por que otros jugadores alquilen tu apoyo: en un servidor de un solo jugador no hay alquileres.
			if (!ClaimOnce(self, $"suprew:{id}")) continue;
			res.Id.Add(id);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult TotalRanking(string data, string uid)
	{
		Parse(data, TotalRankingRequest.Parser);
		return ResultUtil.CreateResult(new TotalRankingResponse
		{
			PvpSeason = 1,
			MonsterHuntSeason = 1,
			GuildRaidSeason = 1,
			ColosseumSeason = 1
		});
	}
}
