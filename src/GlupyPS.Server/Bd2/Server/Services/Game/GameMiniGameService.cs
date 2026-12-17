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
using Newtonsoft.Json;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Services.Game;

// Minijuegos de evento: bingo, tablero, ruleta, supervivencia, Sichuan, ritmo, PackMan, Hopscotch,
// carrera y campo, acción y defensa, con récords y rankings.
// El servidor es para un jugador: los rankings muestran tus propios récords (puesto 1).
public class GameMiniGameService : IGameMiniGameService, IBatchEndpointService
{
	public const int TypeMiniGameCoin = 43;

	private readonly ISqlSugarClient _db;

	public GameMiniGameService(ISqlSugarClient db)
	{
		_db = db;
	}

	// ---------- utilidades ----------

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private static GameActionResult Error()
	{
		return ResultUtil.CreateErrorResult(-1);
	}

	private static GameActionResult Ok<T>(T m) where T : IMessage<T>, new()
	{
		return ResultUtil.CreateResult(m);
	}

	private static long Now => ResetTimes.NowMs();

	private static int Weighted(IList<int> weights)
	{
		int total = weights.Where(w => w > 0).Sum();
		if (total <= 0)
		{
			return -1;
		}
		int roll = Random.Shared.Next(total);
		for (int i = 0; i < weights.Count; i++)
		{
			if (weights[i] <= 0)
			{
				continue;
			}
			roll -= weights[i];
			if (roll < 0)
			{
				return i;
			}
		}
		return weights.Count - 1;
	}

	// El juego de un evento se saca de su programación (EventId); sin programación se usa el propio id.
	private int Content(int scheduleId)
	{
		EventScheduleConfigDao s = _db.Queryable<EventScheduleConfigDao>().First(x => x.Id == scheduleId);
		return (s != null && s.EventId != 0) ? s.EventId : scheduleId;
	}

	private int CurrentSchedule(params int[] eventTypes)
	{
		long now = Now;
		List<EventScheduleConfigDao> rows = _db.Queryable<EventScheduleConfigDao>().ToList();
		EventScheduleConfigDao row = rows.FirstOrDefault(x => eventTypes.Contains(x.EventType) && x.StartDate <= now && (x.EndDate == 0 || x.EndDate > now)) ?? rows.FirstOrDefault(x => eventTypes.Contains(x.EventType));
		return row?.Id ?? 0;
	}

	private MiniGameRecordDao Rec(long uid, string game, int schedule, int key, bool create = true)
	{
		MiniGameRecordDao r = _db.Queryable<MiniGameRecordDao>().First(x => x.Uid == uid && x.Game == game && x.ScheduleId == schedule && x.Key == key);
		if (r == null && create)
		{
			r = new MiniGameRecordDao { Uid = uid, Game = game, ScheduleId = schedule, Key = key, UpdateTime = Now };
			r.Index = _db.Insertable(r).ExecuteReturnIdentity();
		}
		return r;
	}

	private List<MiniGameRecordDao> Recs(long uid, string game, int schedule)
	{
		return _db.Queryable<MiniGameRecordDao>().Where(x => x.Uid == uid && x.Game == game && x.ScheduleId == schedule).ToList();
	}

	private void Save(MiniGameRecordDao r)
	{
		r.UpdateTime = Now;
		_db.Updateable(r).ExecuteCommand();
	}

	private static T Get<T>(MiniGameRecordDao r) where T : new()
	{
		if (r == null || string.IsNullOrEmpty(r.Data))
		{
			return new T();
		}
		try
		{
			return JsonConvert.DeserializeObject<T>(r.Data) ?? new T();
		}
		catch
		{
			return new T();
		}
	}

	private static void Put<T>(MiniGameRecordDao r, T value)
	{
		r.Data = JsonConvert.SerializeObject(value);
	}

	// Partida en curso (una a la vez por juego).
	private sealed class Session
	{
		public int Schedule;

		public int Key;

		public int Sub;

		public long Start;

		public long Coin;

		public long Exp;

		public List<int> Skills = new List<int>();

		public List<int> SkillLv = new List<int>();

		public int Rerolls;
	}

	private Session GetSession(long uid, string game)
	{
		MiniGameRecordDao r = Rec(uid, game + ":play", 0, 0, create: false);
		return (r == null || string.IsNullOrEmpty(r.Data)) ? null : Get<Session>(r);
	}

	private void SetSession(long uid, string game, Session s)
	{
		MiniGameRecordDao r = Rec(uid, game + ":play", 0, 0);
		r.Data = (s == null) ? null : JsonConvert.SerializeObject(s);
		Save(r);
	}

	private bool PayItem(long uid, int type, int id, long count, RewardDBInfoBundle bundle)
	{
		if (count <= 0 || type == 0)
		{
			return true;
		}
		InventoryOps.SpendResult r = InventoryOps.Spend(_db, uid, type, id, count);
		if (r.Ok)
		{
			bundle?.ItemInfo.AddRange(r.Changed);
		}
		return r.Ok;
	}

	private void Give(long uid, int type, int id, int count, RewardDBInfoBundle bundle)
	{
		InventoryOps.GrantReward(_db, uid, type, id, count, bundle);
	}

	private string UserName(long uid)
	{
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid);
		return u?.UserId ?? "";
	}

	private static double TopPercent(long value)
	{
		return value > 0 ? 1.0 : 0.0;
	}

	// ---------- bingo ----------

	private sealed class BingoState
	{
		public int ClearCount;

		public List<int> Board = new List<int>();

		public List<int> Open = new List<int>();

		public List<string> Lines = new List<string>();
	}

	private static List<int> NewBingoBoard(D.MiniGameBingoTable t, int clearCount)
	{
		List<D.BingoRewardGroupTable> pool = DesignCache.Get("BingoRewardGroupTable", D.BingoRewardGroupTable.Parser).Where(r => r.GroupId == t.BingoRewardGroupId).ToList();
		int cc = pool.Where(r => r.ClearCount <= clearCount).Select(r => r.ClearCount).DefaultIfEmpty(0).Max();
		List<int> ids = pool.Where(r => r.ClearCount == cc).Select(r => r.Id).ToList();
		int size = Math.Max(1, t.ColumnCount) * Math.Max(1, t.ColumnCount);
		List<int> board = new List<int>();
		while (ids.Count > 0 && board.Count < size)
		{
			board.AddRange(ids.Take(size - board.Count));
		}
		return board.OrderBy(_ => Random.Shared.Next()).ToList();
	}

	private static MiniGameBingoDBInfo BingoDb(int schedule, BingoState s)
	{
		MiniGameBingoDBInfo db = new MiniGameBingoDBInfo { EventScheduleId = schedule, ClearCount = s.ClearCount };
		db.BingoBoard.AddRange(s.Board);
		db.OpenBingoBoardIndex.AddRange(s.Open);
		return db;
	}

	private (MiniGameRecordDao rec, BingoState st, D.MiniGameBingoTable t) Bingo(long uid, int schedule)
	{
		D.MiniGameBingoTable t = DesignCache.Get("MiniGameBingoTable", D.MiniGameBingoTable.Parser).FirstOrDefault(x => x.Id == Content(schedule));
		MiniGameRecordDao rec = Rec(uid, "bingo", schedule, 0);
		BingoState st = Get<BingoState>(rec);
		if (t != null && st.Board.Count == 0)
		{
			st.Board = NewBingoBoard(t, st.ClearCount);
			Put(rec, st);
			Save(rec);
		}
		return (rec, st, t);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameBingoInfo(string data, string uid)
	{
		MiniGameBingoInfoRequest req = Parse(data, MiniGameBingoInfoRequest.Parser);
		long u = long.Parse(uid);
		MiniGameBingoInfoResponse resp = new MiniGameBingoInfoResponse();
		foreach (int sid in req.EventScheduleId.DefaultIfEmpty(CurrentSchedule(13)).Where(x => x != 0))
		{
			(MiniGameRecordDao _, BingoState st, D.MiniGameBingoTable t) = Bingo(u, sid);
			if (t != null)
			{
				resp.MiniGameBingoInfo.Add(BingoDb(sid, st));
			}
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameBingoPlay(string data, string uid)
	{
		MiniGameBingoPlayRequest req = Parse(data, MiniGameBingoPlayRequest.Parser);
		long u = long.Parse(uid);
		(MiniGameRecordDao rec, BingoState st, D.MiniGameBingoTable t) = Bingo(u, req.EventScheduleId);
		int plays = Math.Max(1, req.PlayCount);
		if (t == null)
		{
			return Error();
		}
		int size = t.ColumnCount * t.ColumnCount;
		plays = Math.Min(plays, size - st.Open.Count);
		if (plays <= 0)
		{
			return Error();
		}
		MiniGameBingoPlayResponse resp = new MiniGameBingoPlayResponse
		{
			BeforeMiniGameBingoInfo = BingoDb(req.EventScheduleId, st),
			SpaceReward = new RewardDBInfoBundle(),
			LineReward = new RewardDBInfoBundle(),
			CompleteReward = new RewardDBInfoBundle()
		};
		if (!PayItem(u, t.ItemType, t.ItemId, (long)t.ItemCount * plays, resp.SpaceReward))
		{
			return Error();
		}
		List<D.BingoRewardGroupTable> space = DesignCache.Get("BingoRewardGroupTable", D.BingoRewardGroupTable.Parser).Where(r => r.GroupId == t.BingoRewardGroupId).ToList();
		List<D.BingoLineRewardGroupTable> lines = DesignCache.Get("BingoLineRewardGroupTable", D.BingoLineRewardGroupTable.Parser).Where(r => r.GroupId == t.BingoLineRewardGroupId).ToList();
		int n = t.ColumnCount;
		for (int p = 0; p < plays; p++)
		{
			List<int> closed = Enumerable.Range(0, size).Where(i => !st.Open.Contains(i)).ToList();
			int idx = closed[Random.Shared.Next(closed.Count)];
			st.Open.Add(idx);
			resp.OpenBingoIndex.Add(idx);
			D.BingoRewardGroupTable cell = space.FirstOrDefault(r => idx < st.Board.Count && r.Id == st.Board[idx]);
			if (cell != null)
			{
				Give(u, cell.RewardType, cell.RewardId, cell.RewardCount, resp.SpaceReward);
			}
			// Líneas: filas, columnas y las dos diagonales.
			List<(Define_MiniGameBingoLineType type, int index, IEnumerable<int> cells)> all = new List<(Define_MiniGameBingoLineType, int, IEnumerable<int>)>();
			for (int i = 0; i < n; i++)
			{
				int row = i;
				all.Add((Define_MiniGameBingoLineType.BingoLineRow, i, Enumerable.Range(0, n).Select(c => row * n + c)));
				all.Add((Define_MiniGameBingoLineType.BingoLineCol, i, Enumerable.Range(0, n).Select(r => r * n + row)));
			}
			all.Add((Define_MiniGameBingoLineType.BingoLineDiagonal, 0, Enumerable.Range(0, n).Select(i => i * n + i)));
			all.Add((Define_MiniGameBingoLineType.BingoLineDiagonal, 1, Enumerable.Range(0, n).Select(i => i * n + (n - 1 - i))));
			foreach ((Define_MiniGameBingoLineType type, int index, IEnumerable<int> cells) line in all)
			{
				string key = (int)line.type + ":" + line.index;
				if (st.Lines.Contains(key) || !line.cells.All(st.Open.Contains))
				{
					continue;
				}
				st.Lines.Add(key);
				resp.OpenLineInfo.Add(new MiniGameBingoLineInfo { LineType = line.type, LineIndex = line.index });
				int cc = lines.Where(r => r.ClearCount <= st.ClearCount).Select(r => r.ClearCount).DefaultIfEmpty(0).Max();
				foreach (D.BingoLineRewardGroupTable r in lines.Where(r => r.ClearCount == cc && r.LineType == (int)line.type && r.LineIndex == line.index))
				{
					Give(u, r.RewardType, r.RewardId, r.RewardCount, resp.LineReward);
				}
			}
		}
		if (st.Open.Count >= size)
		{
			st.ClearCount++;
			foreach (D.BingoCompleteRewardGroupTable r in DesignCache.Get("BingoCompleteRewardGroupTable", D.BingoCompleteRewardGroupTable.Parser).Where(r => r.GroupId == t.BingoCompleteRewardGroupId && r.CompleteCount == st.ClearCount))
			{
				Give(u, r.RewardType, r.RewardId, r.RewardCount, resp.CompleteReward);
			}
			st.Open.Clear();
			st.Lines.Clear();
			st.Board = NewBingoBoard(t, st.ClearCount);
		}
		Put(rec, st);
		Save(rec);
		resp.MiniGameBingoInfo = BingoDb(req.EventScheduleId, st);
		return Ok(resp);
	}

	// ---------- tablero (dados) ----------

	[BatchEndpoint(null)]
	public GameActionResult MiniGameBoardInfo(string data, string uid)
	{
		MiniGameBoardInfoRequest req = Parse(data, MiniGameBoardInfoRequest.Parser);
		long u = long.Parse(uid);
		MiniGameBoardInfoResponse resp = new MiniGameBoardInfoResponse();
		foreach (int sid in req.EventScheduleId.DefaultIfEmpty(CurrentSchedule(12)).Where(x => x != 0))
		{
			D.MiniGameBoardTable t = DesignCache.Get("MiniGameBoardTable", D.MiniGameBoardTable.Parser).FirstOrDefault(x => x.Id == Content(sid));
			if (t != null)
			{
				MiniGameRecordDao r = Rec(u, "board", sid, 0);
				resp.MiniGameBoardInfo.Add(new MiniGameBoardDBInfo { EventScheduleId = sid, ScaffoldGroupId = t.ScaffoldGroupId, ScaffoldId = (int)r.Value, CompleteCount = (int)r.Best });
			}
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameBoardPlay(string data, string uid)
	{
		MiniGameBoardPlayRequest req = Parse(data, MiniGameBoardPlayRequest.Parser);
		long u = long.Parse(uid);
		D.MiniGameBoardTable t = DesignCache.Get("MiniGameBoardTable", D.MiniGameBoardTable.Parser).FirstOrDefault(x => x.Id == Content(req.EventScheduleId));
		if (t == null)
		{
			return Error();
		}
		MiniGameBoardPlayResponse resp = new MiniGameBoardPlayResponse { CompleteReward = new RewardDBInfoBundle(), ScaffoldReward = new RewardDBInfoBundle() };
		if (!PayItem(u, t.ItemType, t.ItemId, t.ItemCount, resp.ScaffoldReward))
		{
			return Error();
		}
		List<D.MiniGameScaffoldTable> path = DesignCache.Get("MiniGameScaffoldTable", D.MiniGameScaffoldTable.Parser).Where(s => s.GroupId == t.ScaffoldGroupId).OrderBy(s => s.Id).ToList();
		MiniGameRecordDao r = Rec(u, "board", req.EventScheduleId, 0);
		int move = 0;
		foreach (D.MiniGameMoveControllerTable c in DesignCache.Get("MiniGameMoveControllerTable", D.MiniGameMoveControllerTable.Parser).Where(c => c.GroupId == t.MoveControllerGroupId))
		{
			int v = Random.Shared.Next(c.MoveMinCount, c.MoveMaxCount + 1);
			move += v;
			resp.MiniGameControllerInfo.Add(new MiniGameMoveControllerInfo { Id = c.Id, Value = v });
		}
		int pos = (int)r.Value + move;
		int last = path.Count == 0 ? 0 : path.Max(s => s.Id);
		if (last > 0 && pos >= last)
		{
			// Vuelta completa: recompensa de la casilla final y de vueltas.
			pos -= last;
			r.Best++;
			foreach (D.MiniGameCompleteRewardTable cr in DesignCache.Get("MiniGameCompleteRewardTable", D.MiniGameCompleteRewardTable.Parser).Where(x => x.GroupId == t.MiniGameCompleteRewardGroupId && x.CompleteCount == r.Best))
			{
				Give(u, cr.RewardItemType, cr.RewardItemId, cr.RewardItemCount, resp.CompleteReward);
			}
		}
		D.MiniGameScaffoldTable cell = path.FirstOrDefault(s => s.Id == pos);
		if (cell != null)
		{
			Give(u, cell.ItemType, cell.ItemId, cell.ItemCount, resp.ScaffoldReward);
		}
		r.Value = pos;
		Save(r);
		resp.MiniGameBoardInfo = new MiniGameBoardDBInfo { EventScheduleId = req.EventScheduleId, ScaffoldGroupId = t.ScaffoldGroupId, ScaffoldId = pos, CompleteCount = (int)r.Best };
		return Ok(resp);
	}

	// ---------- ruleta ----------

	private sealed class RouletteState
	{
		public int FreeUsed;

		public long ResetTime;

		public bool Special;

		public int Tries;

		public int SinceSpecial;
	}

	private MiniGameRouletteDBInfo RouletteDb(int schedule, RouletteState s, D.MiniGameRouletteTable t)
	{
		return new MiniGameRouletteDBInfo { EventScheduleId = schedule, FreeApCount = Math.Max(0, t.FreeCountDay - s.FreeUsed), ResetTime = s.ResetTime, IsRewardSpecialItem = s.Special, TryCount = s.Tries };
	}

	private (MiniGameRecordDao, RouletteState, D.MiniGameRouletteTable) Roulette(long uid, int schedule)
	{
		D.MiniGameRouletteTable t = DesignCache.Get("MiniGameRouletteTable", D.MiniGameRouletteTable.Parser).FirstOrDefault(x => x.Id == Content(schedule));
		MiniGameRecordDao rec = Rec(uid, "roulette", schedule, 0);
		RouletteState s = Get<RouletteState>(rec);
		if (s.ResetTime <= Now)
		{
			s.FreeUsed = 0;
			s.ResetTime = ResetTimes.NextDaily();
		}
		return (rec, s, t);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRouletteInfo(string data, string uid)
	{
		MiniGameRouletteInfoRequest req = Parse(data, MiniGameRouletteInfoRequest.Parser);
		long u = long.Parse(uid);
		MiniGameRouletteInfoResponse resp = new MiniGameRouletteInfoResponse();
		foreach (int sid in req.EventScheduleId.DefaultIfEmpty(CurrentSchedule(19)).Where(x => x != 0))
		{
			(MiniGameRecordDao rec, RouletteState s, D.MiniGameRouletteTable t) = Roulette(u, sid);
			if (t != null)
			{
				Put(rec, s);
				Save(rec);
				resp.RouletteInfo.Add(RouletteDb(sid, s, t));
			}
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRouletteDraw(string data, string uid)
	{
		MiniGameRouletteDrawRequest req = Parse(data, MiniGameRouletteDrawRequest.Parser);
		long u = long.Parse(uid);
		(MiniGameRecordDao rec, RouletteState s, D.MiniGameRouletteTable t) = Roulette(u, req.EventScheduleId);
		if (t == null)
		{
			return Error();
		}
		MiniGameRouletteDrawResponse resp = new MiniGameRouletteDrawResponse { RouletteReward = new RewardDBInfoBundle(), RouletteAccumulatedReward = new RewardDBInfoBundle() };
		int count;
		if (req.DrawType == Define_MiniGameRouletteDrawType.MgrbFree)
		{
			if (s.FreeUsed >= t.FreeCountDay)
			{
				return Error();
			}
			count = 1;
			s.FreeUsed++;
		}
		else
		{
			count = Math.Clamp(req.DrawCount, 1, Math.Max(1, t.ItemMaxConsume));
			if (!PayItem(u, t.ItemType, t.ItemId, (long)t.ItemCount * count, resp.RouletteReward))
			{
				return Error();
			}
		}
		List<D.RouletteRewardGroupTable> slots = DesignCache.Get("RouletteRewardGroupTable", D.RouletteRewardGroupTable.Parser).Where(r => r.GroupId == t.RouletteRewardGroupId).ToList();
		for (int i = 0; i < count; i++)
		{
			// Antes del premio especial vale "probability"; después, "probability2" (el especial ya no sale).
			List<int> weights = slots.Select(r => s.Special ? r.Probability2 : r.Probability).ToList();
			int pick = Weighted(weights);
			bool forced = !s.Special && t.PityCounter > 0 && s.SinceSpecial + 1 >= t.PityCounter;
			if (forced)
			{
				int sp = slots.FindIndex(r => r.SlotType == 1 && r.Probability > 0);
				if (sp >= 0)
				{
					pick = sp;
				}
			}
			if (pick < 0)
			{
				return Error();
			}
			D.RouletteRewardGroupTable got = slots[pick];
			s.Tries++;
			s.SinceSpecial++;
			if (got.SlotType == 1 && !s.Special)
			{
				s.Special = true;
				s.SinceSpecial = 0;
			}
			Give(u, got.RewardType, got.RewardId, got.RewardCount, resp.RouletteReward);
			resp.RouletteRewardInfo.Add(new MiniGameRouletteRewardInfo { GroupId = got.GroupId, Id = got.Id });
			foreach (D.RouletteAccumulatedRewardTable a in DesignCache.Get("RouletteAccumulatedRewardTable", D.RouletteAccumulatedRewardTable.Parser).Where(a => a.GroupId == t.RouletteAccumulatedRewardGroupId && a.AccumulatedCount == s.Tries))
			{
				Give(u, a.RewardType, a.RewardId, a.RewardCount, resp.RouletteAccumulatedReward);
			}
		}
		Put(rec, s);
		Save(rec);
		resp.RouletteInfo = RouletteDb(req.EventScheduleId, s, t);
		return Ok(resp);
	}

	// ---------- carrera y campo (récord + recompensas por puntos) ----------

	private MiniGameDBInfo RecordDb(long uid, string game, int schedule)
	{
		MiniGameRecordDao r = Rec(uid, game, schedule, 0);
		return new MiniGameDBInfo
		{
			EventScheduleId = schedule,
			LastRewardPoint = (int)r.Value,
			BestRecordValue = (int)r.Best,
			IsPossibleQuickReward = r.Best > 0,
			WorldBestRecordOwnerIndex = r.Best > 0 ? uid : 0,
			WorldBestRecordUserId = r.Best > 0 ? UserName(uid) : "",
			WorldBestRecordValue = (int)r.Best
		};
	}

	// Entrega las recompensas de los tramos de puntos superados y aún no cobrados.
	private int PointRewards(long uid, MiniGameRecordDao r, int group, long points, RewardDBInfoBundle bundle)
	{
		int last = (int)r.Value;
		foreach (D.FieldMiniGameRewardTable row in DesignCache.Get("FieldMiniGameRewardTable", D.FieldMiniGameRewardTable.Parser).Where(x => x.GroupId == group && x.Point > r.Value && x.Point <= points).OrderBy(x => x.Point))
		{
			for (int i = 0; i < row.RewardType.Count; i++)
			{
				Give(uid, row.RewardType[i], row.RewardId[i], row.RewardCount[i], bundle);
			}
			last = Math.Max(last, row.Point);
		}
		r.Value = last;
		return last;
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRunInfo(string data, string uid)
	{
		MiniGameRunInfoRequest req = Parse(data, MiniGameRunInfoRequest.Parser);
		long u = long.Parse(uid);
		MiniGameRunInfoResponse resp = new MiniGameRunInfoResponse();
		foreach (int sid in req.EventScheduleId.DefaultIfEmpty(CurrentSchedule(11)).Where(x => x != 0))
		{
			resp.Info.Add(RecordDb(u, "run", sid));
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRunStart(string data, string uid)
	{
		MiniGameRunStartRequest req = Parse(data, MiniGameRunStartRequest.Parser);
		SetSession(long.Parse(uid), "run", new Session { Schedule = req.EventScheduleId, Start = Now });
		return Ok(new MiniGameRunStartResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRunEnd(string data, string uid)
	{
		MiniGameRunEndRequest req = Parse(data, MiniGameRunEndRequest.Parser);
		long u = long.Parse(uid);
		Session s = GetSession(u, "run");
		if (s == null)
		{
			return Error();
		}
		SetSession(u, "run", null);
		MiniGameRecordDao r = Rec(u, "run", s.Schedule, 0);
		MiniGameRunEndResponse resp = new MiniGameRunEndResponse { RewardInfoBundle = new RewardDBInfoBundle() };
		if (!req.IsForceEnd && req.RecordValue > 0)
		{
			r.Best = Math.Max(r.Best, req.RecordValue);
			r.Data = req.RecordPlayInfo;
			PointRewards(u, r, Content(s.Schedule), r.Best, resp.RewardInfoBundle);
		}
		Save(r);
		resp.BestRecordValue = (int)r.Best;
		resp.LastRewardPoint = (int)r.Value;
		resp.IsPossibleQuickReward = r.Best > 0;
		return Ok(resp);
	}

	// Cobro rápido: repite la recompensa del mejor tramo alcanzado sin jugar.
	private GameActionResult QuickReward<T>(long uid, string game, int schedule, Func<RewardDBInfoBundle, T> build) where T : IMessage<T>, new()
	{
		MiniGameRecordDao r = Rec(uid, game, schedule, 0);
		D.FieldMiniGameRewardTable row = DesignCache.Get("FieldMiniGameRewardTable", D.FieldMiniGameRewardTable.Parser).Where(x => x.GroupId == Content(schedule) && x.Point <= r.Best).OrderByDescending(x => x.Point).FirstOrDefault();
		if (row == null)
		{
			return Error();
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		for (int i = 0; i < row.RewardType.Count; i++)
		{
			Give(uid, row.RewardType[i], row.RewardId[i], row.RewardCount[i], bundle);
		}
		return Ok(build(bundle));
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRunQuickReward(string data, string uid)
	{
		MiniGameRunQuickRewardRequest req = Parse(data, MiniGameRunQuickRewardRequest.Parser);
		return QuickReward(long.Parse(uid), "run", req.EventScheduleId, b => new MiniGameRunQuickRewardResponse { RewardInfoBundle = b });
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameFieldInfo(string data, string uid)
	{
		MiniGameFieldInfoRequest req = Parse(data, MiniGameFieldInfoRequest.Parser);
		long u = long.Parse(uid);
		MiniGameFieldInfoResponse resp = new MiniGameFieldInfoResponse();
		foreach (int sid in req.EventScheduleId.DefaultIfEmpty(CurrentSchedule(21)).Where(x => x != 0))
		{
			resp.Info.Add(RecordDb(u, "field", sid));
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameFieldStart(string data, string uid)
	{
		MiniGameFieldStartRequest req = Parse(data, MiniGameFieldStartRequest.Parser);
		long u = long.Parse(uid);
		D.FieldEventDefaultTable def = DesignCache.Get("FieldEventDefaultTable", D.FieldEventDefaultTable.Parser).FirstOrDefault();
		int group = Content(req.EventScheduleId);
		List<D.FieldEventMonsterTable> monsters = DesignCache.Get("FieldEventMonsterTable", D.FieldEventMonsterTable.Parser).Where(m => m.GroupId == group).ToList();
		if (monsters.Count == 0)
		{
			monsters = DesignCache.Get("FieldEventMonsterTable", D.FieldEventMonsterTable.Parser).Where(m => m.GroupId == 1).ToList();
		}
		MiniGameFieldStartResponse resp = new MiniGameFieldStartResponse();
		int count = Math.Max(1, def?.MonsterSpawnCount ?? 10);
		for (int i = 0; i < count && monsters.Count > 0; i++)
		{
			resp.FieldObjectId.Add(monsters[Random.Shared.Next(monsters.Count)].EventMonsterId);
		}
		SetSession(u, "field", new Session { Schedule = req.EventScheduleId, Start = Now, Skills = resp.FieldObjectId.ToList() });
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameFieldScore(string data, string uid)
	{
		MiniGameFieldScoreRequest req = Parse(data, MiniGameFieldScoreRequest.Parser);
		long u = long.Parse(uid);
		Session s = GetSession(u, "field");
		if (s == null)
		{
			return Error();
		}
		List<D.FieldEventMonsterTable> monsters = DesignCache.Get("FieldEventMonsterTable", D.FieldEventMonsterTable.Parser);
		foreach (int id in req.ObjectId)
		{
			// Solo puntúan los objetos que se generaron en esta partida.
			if (s.Skills.Remove(id))
			{
				// Monstruo especial (tipo 1) vale más que uno normal.
				s.Coin += (monsters.FirstOrDefault(m => m.EventMonsterId == id)?.EventMonsterType ?? 0) == 1 ? 3 : 1;
			}
		}
		SetSession(u, "field", s);
		return Ok(new MiniGameFieldScoreResponse { CurrentScore = (int)s.Coin, CurrentHp = s.Skills.Count });
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameFieldEnd(string data, string uid)
	{
		long u = long.Parse(uid);
		Session s = GetSession(u, "field");
		if (s == null)
		{
			return Error();
		}
		SetSession(u, "field", null);
		MiniGameRecordDao r = Rec(u, "field", s.Schedule, 0);
		MiniGameFieldEndResponse resp = new MiniGameFieldEndResponse { EventScheduleId = s.Schedule, Score = (int)s.Coin, RewardInfoBundle = new RewardDBInfoBundle() };
		r.Best = Math.Max(r.Best, s.Coin);
		PointRewards(u, r, Content(s.Schedule), s.Coin, resp.RewardInfoBundle);
		Save(r);
		resp.HighestScore = (int)r.Best;
		resp.LastRewardPoint = (int)r.Value;
		resp.IsPossibleQuickReward = r.Best > 0;
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameFieldReward(string data, string uid)
	{
		MiniGameFieldRewardRequest req = Parse(data, MiniGameFieldRewardRequest.Parser);
		long u = long.Parse(uid);
		MiniGameRecordDao r = Rec(u, "field", req.EventScheduleId, 0);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		PointRewards(u, r, Content(req.EventScheduleId), r.Best, bundle);
		Save(r);
		MiniGameFieldRewardResponse resp = new MiniGameFieldRewardResponse { LastRewardPoint = (int)r.Value };
		resp.Reward.AddRange(bundle.ViewItemInfo);
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameFieldQuickReward(string data, string uid)
	{
		MiniGameFieldQuickRewardRequest req = Parse(data, MiniGameFieldQuickRewardRequest.Parser);
		return QuickReward(long.Parse(uid), "field", req.EventScheduleId, b => new MiniGameFieldQuickRewardResponse { RewardInfoBundle = b });
	}

	// ---------- supervivencia ----------

	private D.FieldMiniGameSurvivalTable SurvivalTable(int schedule)
	{
		List<D.FieldMiniGameSurvivalTable> all = DesignCache.Get("FieldMiniGameSurvivalTable", D.FieldMiniGameSurvivalTable.Parser);
		return all.FirstOrDefault(x => x.Id == Content(schedule)) ?? all.LastOrDefault();
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSurvivalInfo(string data, string uid)
	{
		long u = long.Parse(uid);
		int sid = CurrentSchedule(11);
		D.FieldMiniGameSurvivalTable t = SurvivalTable(sid);
		MiniGameSurvivalInfoResponse resp = new MiniGameSurvivalInfoResponse { EventScheduleId = sid };
		if (t == null)
		{
			return Ok(resp);
		}
		resp.ActiveCharId.AddRange(DesignCache.Get("FieldMiniGameCharTable", D.FieldMiniGameCharTable.Parser).Where(c => c.GroupId == t.CharacterGroupId).Select(c => c.Id));
		resp.ActiveMapGroupId.Add(t.MapGroupId);
		MiniGameRecordDao best = Rec(u, "survival", 0, 0);
		resp.UserRankScore = (int)best.Best;
		if (best.Best > 0)
		{
			resp.TopRankOwnerIndex = u;
			resp.TopRankUserId = UserName(u);
			resp.TopRankScore = (int)best.Best;
		}
		foreach (MiniGameRecordDao c in Recs(u, "survival:clear", 0))
		{
			resp.StageClearInfo.Add(new MiniGameSurvivalStageClearDBInfo { MapGroupId = (int)c.Value, MapId = c.Key });
		}
		foreach (MiniGameRecordDao c in Recs(u, "survival:collection", 0))
		{
			resp.CollectionInfo.Add(new MiniGameSurvivalCollectionDBInfo { CollectionId = c.Key });
		}
		foreach (MiniGameRecordDao c in Recs(u, "survival:upgrade", 0).Where(x => x.Value > 0))
		{
			resp.UpgradeInfo.Add(new MiniGameSurvivalUpgradeDBInfo { UpgradeId = c.Key, Level = (int)c.Value });
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSurvivalStart(string data, string uid)
	{
		MiniGameSurvivalStartRequest req = Parse(data, MiniGameSurvivalStartRequest.Parser);
		long u = long.Parse(uid);
		D.FieldMiniGameSurvivalTable t = SurvivalTable(req.EventScheduleId);
		D.FieldMiniGameCharTable ch = DesignCache.Get("FieldMiniGameCharTable", D.FieldMiniGameCharTable.Parser).FirstOrDefault(c => c.Id == req.CharSelectId && (t == null || c.GroupId == t.CharacterGroupId));
		D.FieldMiniGameMapTable map = DesignCache.Get("FieldMiniGameMapTable", D.FieldMiniGameMapTable.Parser).FirstOrDefault(m => m.Id == req.MapId);
		if (ch == null || map == null)
		{
			return Error();
		}
		// Las fases se desbloquean en orden de dificultad dentro del grupo.
		D.FieldMiniGameMapTable prev = DesignCache.Get("FieldMiniGameMapTable", D.FieldMiniGameMapTable.Parser).Where(m => m.GroupId == map.GroupId && m.StageDifficulty < map.StageDifficulty).OrderByDescending(m => m.StageDifficulty).FirstOrDefault();
		if (prev != null && Rec(u, "survival:clear", 0, prev.Id, create: false) == null)
		{
			return Error();
		}
		Session s = new Session { Schedule = req.EventScheduleId, Key = map.Id, Sub = ch.Id, Start = Now, Rerolls = ch.RerollCount };
		s.Skills.Add(ch.CharSkillGroupId);
		s.SkillLv.Add(1);
		SetSession(u, "survival", s);
		MiniGameSurvivalStartResponse resp = new MiniGameSurvivalStartResponse { RandomSeed = Random.Shared.Next(1, int.MaxValue) };
		resp.SkillInfo.Add(new MiniGameSurvivalSkillDBInfo { SkillId = ch.CharSkillGroupId, Level = 1 });
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSurvivalPlay(string data, string uid)
	{
		MiniGameSurvivalPlayRequest req = Parse(data, MiniGameSurvivalPlayRequest.Parser);
		long u = long.Parse(uid);
		Session s = GetSession(u, "survival");
		if (s == null)
		{
			return Error();
		}
		// Lo que cuenta el servidor sale de los monstruos derrotados (experiencia) y de las cajas abiertas (monedas).
		long exp = Math.Max(0, req.IncreaseExp);
		long coin = Math.Max(0, req.IncreaseCoin);
		s.Exp += exp;
		s.Coin += coin;
		foreach (MiniGameObjectInfo o in req.ItemObjectInfo)
		{
			if (Rec(u, "survival:collection", 0, o.Id, create: false) == null && DesignCache.Get("FieldMiniGameCollectionTable", D.FieldMiniGameCollectionTable.Parser).Any(c => c.Id == o.Id))
			{
				Rec(u, "survival:collection", 0, o.Id);
			}
		}
		SetSession(u, "survival", s);
		return Ok(new MiniGameSurvivalPlayResponse { ServerIncreaseCoin = (int)coin, ServerIncreaseExp = (int)exp });
	}

	private List<int> SkillChoices(Session s)
	{
		D.FieldMiniGameCharTable ch = DesignCache.Get("FieldMiniGameCharTable", D.FieldMiniGameCharTable.Parser).FirstOrDefault(c => c.Id == s.Sub);
		List<D.FieldMiniGameSkillGroupTable> groups = DesignCache.Get("FieldMiniGameSkillGroupTable", D.FieldMiniGameSkillGroupTable.Parser)
			.Where(g => g.UniqueCharGroupId == 0 || (ch != null && g.Id == ch.CharSkillGroupId) || (ch != null && g.Id == ch.CharUltimateSkillGroupId))
			.Where(g => { int i = s.Skills.IndexOf(g.Id); return i < 0 || s.SkillLv[i] < g.MaxLevel; })
			.ToList();
		return groups.OrderBy(_ => Random.Shared.Next()).Take(3).Select(g => g.Id).ToList();
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSurvivalSkillSelectList(string data, string uid)
	{
		long u = long.Parse(uid);
		Session s = GetSession(u, "survival");
		if (s == null)
		{
			return Error();
		}
		MiniGameSurvivalSkillSelectListResponse resp = new MiniGameSurvivalSkillSelectListResponse { RemainRerollCount = s.Rerolls };
		resp.SkillId.AddRange(SkillChoices(s));
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSurvivalSkillUp(string data, string uid)
	{
		MiniGameSurvivalSkillUpRequest req = Parse(data, MiniGameSurvivalSkillUpRequest.Parser);
		long u = long.Parse(uid);
		Session s = GetSession(u, "survival");
		D.FieldMiniGameSkillGroupTable g = DesignCache.Get("FieldMiniGameSkillGroupTable", D.FieldMiniGameSkillGroupTable.Parser).FirstOrDefault(x => x.Id == req.SkillId);
		if (s == null || g == null)
		{
			return Error();
		}
		MiniGameSurvivalSkillUpResponse resp = new MiniGameSurvivalSkillUpResponse();
		int i = s.Skills.IndexOf(g.Id);
		if (i < 0)
		{
			s.Skills.Add(g.Id);
			s.SkillLv.Add(1);
		}
		else if (s.SkillLv[i] < g.MaxLevel)
		{
			s.SkillLv[i]++;
		}
		else
		{
			// Todo al máximo: el juego da monedas o vida en su lugar.
			D.FieldMiniGameSurvivalItemTable item = DesignCache.Get("FieldMiniGameSurvivalItemTable", D.FieldMiniGameSurvivalItemTable.Parser).FirstOrDefault(x => x.Id == req.UseItemId);
			if (item != null && item.ItemType == 0)
			{
				resp.RecoveryHp = item.ItemValue;
			}
			else
			{
				resp.IncreaseCoin = item?.ItemValue ?? 0;
				s.Coin += resp.IncreaseCoin;
			}
		}
		for (int k = 0; k < s.Skills.Count; k++)
		{
			resp.SkillInfo.Add(new MiniGameSurvivalSkillDBInfo { SkillId = s.Skills[k], Level = s.SkillLv[k] });
		}
		SetSession(u, "survival", s);
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSurvivalEnd(string data, string uid)
	{
		MiniGameSurvivalEndRequest req = Parse(data, MiniGameSurvivalEndRequest.Parser);
		long u = long.Parse(uid);
		Session s = GetSession(u, "survival");
		if (s == null)
		{
			return Error();
		}
		SetSession(u, "survival", null);
		MiniGameSurvivalEndResponse resp = new MiniGameSurvivalEndResponse { RewardInfoBundle = new RewardDBInfoBundle(), ServerGetCoin = (int)s.Coin, ServerTotalExp = (int)s.Exp };
		// El tiempo sobrevivido no puede superar el tiempo real de la partida.
		int seconds = (int)Math.Min(req.SurvivalTime, (Now - s.Start) / 1000 + 5);
		D.FieldMiniGameMapTable map = DesignCache.Get("FieldMiniGameMapTable", D.FieldMiniGameMapTable.Parser).FirstOrDefault(m => m.Id == s.Key);
		if (s.Coin > 0)
		{
			Give(u, TypeMiniGameCoin, 0, (int)s.Coin, resp.RewardInfoBundle);
		}
		if (!req.IsForceEnd && map != null && seconds >= map.StageClearValue && Rec(u, "survival:clear", 0, map.Id, create: false) == null)
		{
			MiniGameRecordDao clear = Rec(u, "survival:clear", 0, map.Id);
			clear.Value = map.GroupId;
			Save(clear);
			Give(u, map.RewardType, map.RewardId, map.RewardCount, resp.RewardInfoBundle);
		}
		MiniGameRecordDao best = Rec(u, "survival", 0, 0);
		long score = req.IsForceEnd ? 0 : (long)seconds * 100 + req.KillMonsterCount;
		best.Best = Math.Max(best.Best, score);
		Save(best);
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSurvivalCharUpgrade(string data, string uid)
	{
		MiniGameSurvivalCharUpgradeRequest req = Parse(data, MiniGameSurvivalCharUpgradeRequest.Parser);
		long u = long.Parse(uid);
		List<D.FieldMiniGameUpgradeTable> rows = DesignCache.Get("FieldMiniGameUpgradeTable", D.FieldMiniGameUpgradeTable.Parser).Where(x => x.GroupId == req.UpgradeId).ToList();
		MiniGameRecordDao r = Rec(u, "survival:upgrade", 0, req.UpgradeId);
		int cur = Math.Max(1, (int)r.Value);
		if (req.TargetLevel <= cur || req.TargetLevel > rows.Select(x => x.Id).DefaultIfEmpty(0).Max())
		{
			return Error();
		}
		long cost = rows.Where(x => x.Id > cur && x.Id <= req.TargetLevel).Sum(x => (long)x.UpgradeCost);
		if (!PayItem(u, TypeMiniGameCoin, 0, cost, null))
		{
			return Error();
		}
		r.Value = req.TargetLevel;
		r.Best += cost;
		Save(r);
		return Ok(new MiniGameSurvivalCharUpgradeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSurvivalCharUpgradeReset(string data, string uid)
	{
		long u = long.Parse(uid);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		long refund = 0;
		foreach (MiniGameRecordDao r in Recs(u, "survival:upgrade", 0))
		{
			refund += r.Best;
			r.Best = 0;
			r.Value = 1;
			Save(r);
		}
		if (refund > 0)
		{
			Give(u, TypeMiniGameCoin, 0, (int)refund, bundle);
		}
		return Ok(new MiniGameSurvivalCharUpgradeResetResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSurvivalRanking(string data, string uid)
	{
		long u = long.Parse(uid);
		MiniGameRecordDao best = Rec(u, "survival", 0, 0);
		MiniGameSurvivalRankingResponse resp = new MiniGameSurvivalRankingResponse { UserRankInfo = new MiniGameSurvivalRankDBInfo { Rank = best.Best > 0 ? 1 : 0, OwnerIndex = u, UserId = UserName(u), Point = best.Best } };
		if (best.Best > 0)
		{
			resp.RankInfo.Add(resp.UserRankInfo);
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSurvivalUserRecordInfo(string data, string uid)
	{
		long u = long.Parse(uid);
		MiniGameRecordDao best = Rec(u, "survival", 0, 0);
		return Ok(new MiniGameSurvivalUserRecordInfoResponse { RecordInfo = new MiniGameSurvivalUserRecordDBInfo { Point = best.Best, TopPercent = TopPercent(best.Best) } });
	}

	// ---------- Sichuan (parejas) ----------

	private sealed class SichuanState
	{
		public Dictionary<string, List<int>> Challenge = new Dictionary<string, List<int>>();

		public List<string> Rewards = new List<string>();
	}

	private MiniGameSichuanScheduleInfo SichuanInfo(long uid, int schedule)
	{
		MiniGameRecordDao r = Rec(uid, "sichuan", schedule, 0);
		SichuanState st = Get<SichuanState>(r);
		MiniGameSichuanScheduleInfo info = new MiniGameSichuanScheduleInfo { EventScheduleId = schedule, BestRecordValue = r.Best };
		if (r.Best > 0)
		{
			info.WorldBestRecordOwnerIndex = uid;
			info.WorldBestRecordUserId = UserName(uid);
			info.WorldBestRecordValue = r.Best;
		}
		foreach (KeyValuePair<string, List<int>> c in st.Challenge)
		{
			string[] k = c.Key.Split(':');
			MiniGameSichuanDBInfo d = new MiniGameSichuanDBInfo { GroupId = int.Parse(k[0]), Id = int.Parse(k[1]) };
			d.ChallengeIndex.AddRange(c.Value);
			info.Info.Add(d);
		}
		foreach (string k in st.Rewards)
		{
			string[] p = k.Split(':');
			info.RewardInfo.Add(new MiniGameSichuanRewardInfo { GroupId = int.Parse(p[0]), Id = int.Parse(p[1]) });
		}
		// Una fase está activa si es la primera de su grupo o la anterior ya se superó.
		foreach (IGrouping<int, D.SichuanEventTable> g in DesignCache.Get("SichuanEventTable", D.SichuanEventTable.Parser).GroupBy(x => x.GroupId))
		{
			foreach (D.SichuanEventTable e in g.OrderBy(x => x.Id))
			{
				bool active = e.Id == g.Min(x => x.Id) || st.Challenge.ContainsKey(g.Key + ":" + (e.Id - 1));
				info.ActiveInfo.Add(new MiniGameSichuanActiveInfo { GroupId = g.Key, Id = e.Id, IsActive = active });
			}
		}
		return info;
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSichuanInfo(string data, string uid)
	{
		MiniGameSichuanInfoRequest req = Parse(data, MiniGameSichuanInfoRequest.Parser);
		long u = long.Parse(uid);
		MiniGameSichuanInfoResponse resp = new MiniGameSichuanInfoResponse();
		foreach (int sid in req.EventScheduleId.DefaultIfEmpty(CurrentSchedule(11)).Where(x => x != 0))
		{
			resp.Info.Add(SichuanInfo(u, sid));
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSichuanStart(string data, string uid)
	{
		MiniGameSichuanStartRequest req = Parse(data, MiniGameSichuanStartRequest.Parser);
		long u = long.Parse(uid);
		if (!DesignCache.Get("SichuanEventTable", D.SichuanEventTable.Parser).Any(e => e.GroupId == req.GroupId && e.Id == req.Id))
		{
			return Error();
		}
		MiniGameSichuanScheduleInfo info = SichuanInfo(u, req.EventScheduleId);
		if (!info.ActiveInfo.Any(a => a.GroupId == req.GroupId && a.Id == req.Id && a.IsActive))
		{
			return Error();
		}
		SetSession(u, "sichuan", new Session { Schedule = req.EventScheduleId, Key = req.GroupId, Sub = req.Id, Start = Now });
		return Ok(new MiniGameSichuanStartResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSichuanEnd(string data, string uid)
	{
		MiniGameSichuanEndRequest req = Parse(data, MiniGameSichuanEndRequest.Parser);
		long u = long.Parse(uid);
		Session s = GetSession(u, "sichuan");
		if (s == null)
		{
			return Error();
		}
		SetSession(u, "sichuan", null);
		MiniGameRecordDao r = Rec(u, "sichuan", s.Schedule, 0);
		SichuanState st = Get<SichuanState>(r);
		MiniGameSichuanEndResponse resp = new MiniGameSichuanEndResponse { RewardInfoBundle = new RewardDBInfoBundle(), IsBlock = req.IsBlock };
		if (!req.IsForceEnd)
		{
			D.SichuanEventTable ev = DesignCache.Get("SichuanEventTable", D.SichuanEventTable.Parser).First(e => e.GroupId == s.Key && e.Id == s.Sub);
			D.SichuanStageTable stage = DesignCache.Get("SichuanStageTable", D.SichuanStageTable.Parser).FirstOrDefault(x => x.Id == ev.StageId);
			string key = s.Key + ":" + s.Sub;
			if (!st.Challenge.TryGetValue(key, out var done))
			{
				done = new List<int>();
				st.Challenge[key] = done;
			}
			// Retos de tiempo: terminar por debajo de cada límite (en centésimas).
			long elapsed = (Now - s.Start) / 10;
			if (stage != null)
			{
				for (int i = 0; i < stage.LimitTime.Count; i++)
				{
					if (elapsed <= stage.LimitTime[i] && !done.Contains(i))
					{
						done.Add(i);
					}
				}
			}
			r.Best = Math.Max(r.Best, req.Score);
			int cleared = st.Challenge.Keys.Count(k => k.StartsWith(s.Key + ":"));
			foreach (D.SichuanRewardTable rw in DesignCache.Get("SichuanRewardTable", D.SichuanRewardTable.Parser).Where(x => x.GroupId == s.Key && x.MissionCount <= cleared))
			{
				string rk = rw.GroupId + ":" + rw.Id;
				if (!st.Rewards.Contains(rk))
				{
					st.Rewards.Add(rk);
					Give(u, rw.RewardType, rw.RewardId, rw.RewardCount, resp.RewardInfoBundle);
				}
			}
		}
		Put(r, st);
		Save(r);
		if (r.Best > 0)
		{
			resp.WorldBestRecordOwnerIndex = u;
			resp.WorldBestRecordUserId = UserName(u);
			resp.WorldBestRecordValue = r.Best;
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSichuanRanking(string data, string uid)
	{
		MiniGameSichuanRankingRequest req = Parse(data, MiniGameSichuanRankingRequest.Parser);
		long u = long.Parse(uid);
		MiniGameRecordDao r = Rec(u, "sichuan", req.EventScheduleId, 0);
		MiniGameSichuanRankingResponse resp = new MiniGameSichuanRankingResponse();
		if (r.Best > 0)
		{
			UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == u);
			resp.UserRankingInfo.Add(new MiniGameSichuanRankDBInfo { OwnerIndex = u, UserId = user?.UserId ?? "", Rank = 1, Score = r.Best, GuildBaseInfo = new GuildBaseDBInfo() });
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameSichuanUserRecordInfo(string data, string uid)
	{
		MiniGameSichuanUserRecordInfoRequest req = Parse(data, MiniGameSichuanUserRecordInfoRequest.Parser);
		MiniGameRecordDao r = Rec(long.Parse(uid), "sichuan", req.EventScheduleId, 0);
		return Ok(new MiniGameSichuanUserRecordInfoResponse { RecordInfo = new MiniGameSichuanUserRecordDBInfo { Score = r.Best, TopPercent = TopPercent(r.Best) } });
	}

	// ---------- ritmo ----------

	private static int RhythmKey(int musicId, int mode)
	{
		return musicId * 10 + mode;
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRhythmInfo(string data, string uid)
	{
		MiniGameRhythmInfoRequest req = Parse(data, MiniGameRhythmInfoRequest.Parser);
		long u = long.Parse(uid);
		MiniGameRhythmInfoResponse resp = new MiniGameRhythmInfoResponse { RewardInfoBundle = new RewardDBInfoBundle() };
		foreach (MiniGameRecordDao r in Recs(u, "rhythm", req.EventScheduleId))
		{
			MiniGameRhythmPlayDBInfo p = Get<MiniGameRhythmPlayDBInfo>(r);
			resp.PlayInfo.Add(p);
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRhythmPlayStart(string data, string uid)
	{
		MiniGameRhythmPlayStartRequest req = Parse(data, MiniGameRhythmPlayStartRequest.Parser);
		if (!DesignCache.Get("RhythmGameMusicTable", D.RhythmGameMusicTable.Parser).Any(m => m.Id == req.Id))
		{
			return Error();
		}
		SetSession(long.Parse(uid), "rhythm", new Session { Schedule = req.EventScheduleId, Key = req.Id, Sub = req.ModeType, Start = Now });
		return Ok(new MiniGameRhythmPlayStartResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRhythmPlayEnd(string data, string uid)
	{
		MiniGameRhythmPlayEndRequest req = Parse(data, MiniGameRhythmPlayEndRequest.Parser);
		long u = long.Parse(uid);
		Session s = GetSession(u, "rhythm");
		if (s == null)
		{
			return Error();
		}
		SetSession(u, "rhythm", null);
		D.RhythmGameMusicTable music = DesignCache.Get("RhythmGameMusicTable", D.RhythmGameMusicTable.Parser).First(m => m.Id == s.Key);
		// La puntuación no puede pasar del máximo de la canción en ese modo.
		int max = s.Sub switch { 1 => music.NormalMaxScore, 2 => music.HardMaxScore, _ => music.ChallengeMaxScore };
		int score = Math.Clamp(req.Score, 0, max > 0 ? max : int.MaxValue);
		MiniGameRecordDao r = Rec(u, "rhythm", s.Schedule, RhythmKey(s.Key, s.Sub));
		MiniGameRhythmPlayDBInfo p = Get<MiniGameRhythmPlayDBInfo>(r);
		p.Id = s.Key;
		p.ModeType = s.Sub;
		if (!req.IsGameOver && score >= p.BestRecordValue)
		{
			p.BestRecordValue = score;
			p.BestGradeType = req.GradeType;
			p.BestComboType = Math.Max(p.BestComboType, req.ComboType);
			r.Best = score;
		}
		Put(r, p);
		Save(r);
		return Ok(new MiniGameRhythmPlayEndResponse { PlayInfo = p });
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRhythmRanking(string data, string uid)
	{
		MiniGameRhythmRankingRequest req = Parse(data, MiniGameRhythmRankingRequest.Parser);
		long u = long.Parse(uid);
		MiniGameRecordDao r = Rec(u, "rhythm", req.EventScheduleId, RhythmKey(req.Id, req.ModeType));
		MiniGameRhythmRankingResponse resp = new MiniGameRhythmRankingResponse { UserRankInfo = new MiniGameRhythmRankDBInfo { Rank = r.Best > 0 ? 1 : 0, OwnerIndex = u, UserId = UserName(u), Point = r.Best } };
		if (r.Best > 0)
		{
			resp.RankInfo.Add(resp.UserRankInfo);
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRhythmUserRecordInfo(string data, string uid)
	{
		MiniGameRhythmUserRecordInfoRequest req = Parse(data, MiniGameRhythmUserRecordInfoRequest.Parser);
		MiniGameRecordDao r = Rec(long.Parse(uid), "rhythm", req.EventScheduleId, RhythmKey(req.Id, req.ModeType));
		return Ok(new MiniGameRhythmUserRecordInfoResponse { RecordInfo = new MiniGameRhythmUserRecordDBInfo { Point = r.Best, RhythmGameId = req.Id, TopPercent = TopPercent(r.Best) } });
	}

	// ---------- PackMan ----------

	[BatchEndpoint(null)]
	public GameActionResult MiniGamePackManInfo(string data, string uid)
	{
		MiniGamePackManInfoRequest req = Parse(data, MiniGamePackManInfoRequest.Parser);
		MiniGameRecordDao r = Rec(long.Parse(uid), "packman", req.EventScheduleId, 0);
		return Ok(new MiniGamePackManInfoResponse { BestRecord = (int)r.Best });
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGamePackManStart(string data, string uid)
	{
		MiniGamePackManStartRequest req = Parse(data, MiniGamePackManStartRequest.Parser);
		if (!DesignCache.Get("PackManModeTable", D.PackManModeTable.Parser).Any(m => m.ModeType == req.Mode || m.Id == req.Mode))
		{
			return Error();
		}
		SetSession(long.Parse(uid), "packman", new Session { Schedule = req.EventScheduleId, Key = req.Mode, Start = Now });
		return Ok(new MiniGamePackManStartResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGamePackManStageClear(string data, string uid)
	{
		MiniGamePackManStageClearRequest req = Parse(data, MiniGamePackManStageClearRequest.Parser);
		long u = long.Parse(uid);
		Session s = GetSession(u, "packman");
		if (s == null)
		{
			return Error();
		}
		s.Sub = Math.Max(s.Sub, req.StageId);
		SetSession(u, "packman", s);
		return Ok(new MiniGamePackManStageClearResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGamePackManEnd(string data, string uid)
	{
		MiniGamePackManEndRequest req = Parse(data, MiniGamePackManEndRequest.Parser);
		long u = long.Parse(uid);
		Session s = GetSession(u, "packman");
		if (s == null)
		{
			return Error();
		}
		SetSession(u, "packman", null);
		MiniGameRecordDao r = Rec(u, "packman", s.Schedule, 0);
		bool isNew = req.Score > r.Best;
		if (isNew)
		{
			r.Best = req.Score;
			Save(r);
		}
		return Ok(new MiniGamePackManEndResponse { IsNewRecord = isNew, RewardInfoBundle = new RewardDBInfoBundle() });
	}

	// ---------- Hopscotch (capturar área) ----------

	private sealed class HopState
	{
		public List<int> Gallery = new List<int>();

		public List<int> Played = new List<int>();

		public List<int> Cleared = new List<int>();

		public List<int> Rewards = new List<int>();

		public Dictionary<int, int[]> Best = new Dictionary<int, int[]>();
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameHopscotchInfo(string data, string uid)
	{
		MiniGameHopscotchInfoRequest req = Parse(data, MiniGameHopscotchInfoRequest.Parser);
		HopState st = Get<HopState>(Rec(long.Parse(uid), "hopscotch", req.EventScheduleId, 0));
		MiniGameHopscotchInfoResponse resp = new MiniGameHopscotchInfoResponse();
		resp.GalleryId.AddRange(st.Gallery);
		resp.RewardId.AddRange(st.Rewards);
		foreach (int p in st.Played)
		{
			resp.StageInfo.Add(new MiniGameHopscotchStageDBInfo { StageId = p, IsClear = st.Cleared.Contains(p) });
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameHopscotchGameStart(string data, string uid)
	{
		MiniGameHopscotchGameStartRequest req = Parse(data, MiniGameHopscotchGameStartRequest.Parser);
		if (!DesignCache.Get("HopscotchStageTable", D.HopscotchStageTable.Parser).Any(x => x.Id == req.StageId))
		{
			return Error();
		}
		SetSession(long.Parse(uid), "hopscotch", new Session { Schedule = req.EventScheduleId, Key = req.StageId, Start = Now });
		return Ok(new MiniGameHopscotchGameStartResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameHopscotchGameEnd(string data, string uid)
	{
		MiniGameHopscotchGameEndRequest req = Parse(data, MiniGameHopscotchGameEndRequest.Parser);
		long u = long.Parse(uid);
		Session s = GetSession(u, "hopscotch");
		if (s == null)
		{
			return Error();
		}
		SetSession(u, "hopscotch", null);
		D.HopscotchDefaultTable def = DesignCache.Get("HopscotchDefaultTable", D.HopscotchDefaultTable.Parser).First();
		List<D.HopscotchStageTable> stages = DesignCache.Get("HopscotchStageTable", D.HopscotchStageTable.Parser);
		D.HopscotchStageTable stage = stages.First(x => x.Id == s.Key);
		MiniGameRecordDao r = Rec(u, "hopscotch", s.Schedule, 0);
		HopState st = Get<HopState>(r);
		MiniGameHopscotchGameEndResponse resp = new MiniGameHopscotchGameEndResponse { RewardBundleInfo = new RewardDBInfoBundle() };
		void Unlock(int galleryId)
		{
			if (galleryId != 0 && !st.Gallery.Contains(galleryId))
			{
				st.Gallery.Add(galleryId);
				resp.AcquiredGalleryId.Add(galleryId);
			}
		}
		if (!st.Played.Contains(stage.Id))
		{
			st.Played.Add(stage.Id);
		}
		Unlock(stage.PlayGalleryUnlockId);
		bool clear = req.CapturedArea >= def.ClearValue;
		if (clear)
		{
			if (!st.Cleared.Contains(stage.Id))
			{
				st.Cleared.Add(stage.Id);
			}
			Unlock(stage.ClearGalleryUnlockId);
			int[] best = st.Best.GetValueOrDefault(stage.Id);
			if (best == null || req.CapturedArea > best[0] || (req.CapturedArea == best[0] && req.ClearTime < best[1]))
			{
				st.Best[stage.Id] = new[] { req.CapturedArea, req.ClearTime };
			}
		}
		if (stages.All(x => st.Played.Contains(x.Id)))
		{
			Unlock(def.AllStagePlayGalleryUnlockId);
		}
		if (stages.All(x => st.Cleared.Contains(x.Id)))
		{
			Unlock(def.AllStageClearAllGalleryUnlockId);
		}
		// Logros: 1 = jugar la fase N, 2 = superar la fase N, 3 = jugar todas, 4 = superar todas.
		foreach (D.HopscotchRewardTable rw in DesignCache.Get("HopscotchRewardTable", D.HopscotchRewardTable.Parser))
		{
			bool met = rw.ConditionType switch
			{
				1 => st.Played.Contains(rw.ConditionSubType),
				2 => st.Cleared.Contains(rw.ConditionSubType),
				3 => stages.All(x => st.Played.Contains(x.Id)),
				4 => stages.All(x => st.Cleared.Contains(x.Id)),
				_ => false
			};
			if (met && !st.Rewards.Contains(rw.Id))
			{
				st.Rewards.Add(rw.Id);
				resp.RewardId.Add(rw.Id);
				for (int i = 0; i < rw.RewardType.Count; i++)
				{
					Give(u, rw.RewardType[i], rw.RewardId[i], rw.RewardCount[i], resp.RewardBundleInfo);
				}
			}
		}
		Put(r, st);
		Save(r);
		resp.StageInfo = new MiniGameHopscotchStageDBInfo { StageId = stage.Id, IsClear = st.Cleared.Contains(stage.Id) };
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameHopscotchRankingInfo(string data, string uid)
	{
		MiniGameHopscotchRankingInfoRequest req = Parse(data, MiniGameHopscotchRankingInfoRequest.Parser);
		long u = long.Parse(uid);
		HopState st = Get<HopState>(Rec(u, "hopscotch", req.EventScheduleId, 0));
		MiniGameHopscotchRankingInfoResponse resp = new MiniGameHopscotchRankingInfoResponse();
		if (st.Best.TryGetValue(req.StageId, out var b))
		{
			resp.RankingInfo.Add(new MiniGameHopscotchRankingDBInfo { Rank = 1, OwnerIndex = u, UserId = UserName(u), CapturedArea = b[0], ClearTime = b[1] });
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameHopscotchUserRecordInfo(string data, string uid)
	{
		MiniGameHopscotchUserRecordInfoRequest req = Parse(data, MiniGameHopscotchUserRecordInfoRequest.Parser);
		HopState st = Get<HopState>(Rec(long.Parse(uid), "hopscotch", req.EventScheduleId, 0));
		int[] b = st.Best.GetValueOrDefault(req.StageId) ?? new int[2];
		return Ok(new MiniGameHopscotchUserRecordInfoResponse { RecordInfo = new MiniGameHopscotchUserRecordDBInfo { StageId = req.StageId, CapturedArea = b[0], ClearTime = b[1], TopPercent = TopPercent(b[0]) } });
	}

	// ---------- acción (jefes) ----------

	[BatchEndpoint(null)]
	public GameActionResult MiniGameActionInfo(string data, string uid)
	{
		long u = long.Parse(uid);
		int sid = CurrentSchedule(11);
		MiniGameActionInfoResponse resp = new MiniGameActionInfoResponse { EventScheduleId = sid };
		foreach (MiniGameRecordDao r in Recs(u, "action", sid))
		{
			resp.MyBestRecord.Add(new MiniGameActionMyBestRecord { MonsterId = r.Key, Record = r.Best });
		}
		resp.ClearMissionId.AddRange(Get<List<int>>(Rec(u, "action:mission", sid, 0)));
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameActionStart(string data, string uid)
	{
		SetSession(long.Parse(uid), "action", new Session { Schedule = CurrentSchedule(11), Start = Now });
		return Ok(new MiniGameActionStartResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameActionEnd(string data, string uid)
	{
		MiniGameActionEndRequest req = Parse(data, MiniGameActionEndRequest.Parser);
		long u = long.Parse(uid);
		Session s = GetSession(u, "action");
		if (s == null)
		{
			return Error();
		}
		SetSession(u, "action", null);
		MiniGameRecordDao r = Rec(u, "action", s.Schedule, req.ActionMonster);
		r.Best = Math.Max(r.Best, req.Score);
		Save(r);
		return Ok(new MiniGameActionEndResponse { MyBestRecord = r.Best, RewardInfoBundle = new RewardDBInfoBundle() });
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameActionRanking(string data, string uid)
	{
		MiniGameActionRankingRequest req = Parse(data, MiniGameActionRankingRequest.Parser);
		long u = long.Parse(uid);
		MiniGameRecordDao r = Rec(u, "action", req.EventScheduleId, req.ActionMonster);
		MiniGameActionRankingResponse resp = new MiniGameActionRankingResponse
		{
			SingleMyRankingInfo = new MiniGameActionSingleRankDBInfo { OwnerIndex = u, UserId = UserName(u), Rank = r.Best > 0 ? 1 : 0, Score = r.Best },
			MultiMyRankingInfo = new MiniGameActionMultiRankDBInfo()
		};
		if (r.Best > 0)
		{
			resp.SingleUserRankingInfo.Add(resp.SingleMyRankingInfo);
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameActionUserRecordInfo(string data, string uid)
	{
		MiniGameActionUserRecordInfoRequest req = Parse(data, MiniGameActionUserRecordInfoRequest.Parser);
		long u = long.Parse(uid);
		MiniGameActionUserRecordInfoResponse resp = new MiniGameActionUserRecordInfoResponse();
		foreach (MiniGameRecordDao r in Recs(u, "action", req.EventScheduleId))
		{
			MiniGameActionUserRecordDBInfo d = new MiniGameActionUserRecordDBInfo { ActionMonster = r.Key, Score = r.Best, TopPercent = TopPercent(r.Best) };
			d.UserInfo.Add(new MiniGameActionUserDBInfo { OwnerIndex = u, UserId = UserName(u) });
			resp.RecordInfo.Add(d);
		}
		return Ok(resp);
	}

	// ---------- defensa (multijugador: en este servidor se juega solo) ----------

	[BatchEndpoint(null)]
	public GameActionResult MiniGameDefenseMatching(string data, string uid)
	{
		MiniGameDefenseMatchingRequest req = Parse(data, MiniGameDefenseMatchingRequest.Parser);
		long u = long.Parse(uid);
		MiniGameDefenseInfoDao d = _db.Queryable<MiniGameDefenseInfoDao>().First(x => x.Uid == u);
		if (d == null)
		{
			_db.Insertable(new MiniGameDefenseInfoDao { Uid = u, EventScheduleId = req.EventScheduleId, RewardInfo = "[]" }).ExecuteCommand();
		}
		else if (d.EventScheduleId != req.EventScheduleId)
		{
			d.EventScheduleId = req.EventScheduleId;
			_db.Updateable(d).ExecuteCommand();
		}
		return Ok(new MiniGameDefenseMatchingResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameDefenseStart(string data, string uid)
	{
		long u = long.Parse(uid);
		MiniGameDefenseInfoDao d = _db.Queryable<MiniGameDefenseInfoDao>().First(x => x.Uid == u);
		SetSession(u, "defense", new Session { Schedule = d?.EventScheduleId ?? 0, Start = Now });
		return Ok(new MiniGameDefenseStartResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameDefenseEnd(string data, string uid)
	{
		MiniGameDefenseEndRequest req = Parse(data, MiniGameDefenseEndRequest.Parser);
		long u = long.Parse(uid);
		if (GetSession(u, "defense") == null)
		{
			return Error();
		}
		SetSession(u, "defense", null);
		MiniGameDefenseInfoDao d = _db.Queryable<MiniGameDefenseInfoDao>().First(x => x.Uid == u);
		List<int> got = string.IsNullOrEmpty(d?.RewardInfo) ? new List<int>() : (JsonConvert.DeserializeObject<List<int>>(d.RewardInfo) ?? new List<int>());
		MiniGameDefenseEndResponse resp = new MiniGameDefenseEndResponse { RewardInfoBundle = new RewardDBInfoBundle() };
		// Recompensas por oleada máxima alcanzada (tabla de puntos del evento), una vez cada una.
		foreach (D.FieldMiniGameRewardTable row in DesignCache.Get("FieldMiniGameRewardTable", D.FieldMiniGameRewardTable.Parser).Where(x => x.GroupId == Content(d?.EventScheduleId ?? 0) && x.Point <= req.SpawnMaxLevel))
		{
			if (got.Contains(row.Id))
			{
				continue;
			}
			got.Add(row.Id);
			resp.RewardInfo.Add(row.Id);
			for (int i = 0; i < row.RewardType.Count; i++)
			{
				Give(u, row.RewardType[i], row.RewardId[i], row.RewardCount[i], resp.RewardInfoBundle);
			}
		}
		if (d != null)
		{
			d.RewardInfo = JsonConvert.SerializeObject(got);
			_db.Updateable(d).ExecuteCommand();
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRelayServerInfo(string data, string uid)
	{
		return Ok(new MiniGameRelayServerInfoResponse());
	}

	// ---------- resumen de récords ----------

	[BatchEndpoint(null)]
	public GameActionResult MiniGameRanking(string data, string uid)
	{
		long u = long.Parse(uid);
		string name = UserName(u);
		MiniGameRankingResponse resp = new MiniGameRankingResponse();
		MiniGameRecordDao surv = Rec(u, "survival", 0, 0);
		if (surv.Best > 0)
		{
			resp.SurvivalRanking = new MiniGameBasicRankDBInfo { UserId = name, Point = surv.Best };
		}
		MiniGameRecordDao sich = _db.Queryable<MiniGameRecordDao>().Where(x => x.Uid == u && x.Game == "sichuan").OrderByDescending(x => x.Best).First();
		if (sich != null && sich.Best > 0)
		{
			resp.SichuanRanking = new MiniGameSichuanRankingRankDBInfo { UserId = name, Score = sich.Best };
		}
		foreach (MiniGameRecordDao r in _db.Queryable<MiniGameRecordDao>().Where(x => x.Uid == u && x.Game == "action" && x.Best > 0).ToList())
		{
			resp.ActionSingleRankingList.Add(new MiniGameActionSingleRankingRankDBInfo { UserId = name, Score = r.Best, ActionMonster = r.Key });
		}
		foreach (MiniGameRecordDao r in _db.Queryable<MiniGameRecordDao>().Where(x => x.Uid == u && x.Game == "rhythm" && x.Best > 0).ToList())
		{
			resp.RhythmRankingList.Add(new MiniGameRhythmRankingRankDBInfo { UserId = name, Point = r.Best, RhythmGameId = r.Key / 10 });
		}
		foreach (MiniGameRecordDao r in _db.Queryable<MiniGameRecordDao>().Where(x => x.Uid == u && x.Game == "hopscotch").ToList())
		{
			foreach (KeyValuePair<int, int[]> b in Get<HopState>(r).Best)
			{
				resp.HopscotchRankingList.Add(new MiniGameHopscotchRankingRankDBInfo { StageId = b.Key, UserId = name, CapturedArea = b.Value[0], ClearTime = b.Value[1] });
			}
		}
		return Ok(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniGameUserRecordInfo(string data, string uid)
	{
		long u = long.Parse(uid);
		MiniGameUserRecordInfoResponse resp = new MiniGameUserRecordInfoResponse();
		MiniGameRecordDao surv = Rec(u, "survival", 0, 0);
		resp.SurvivalRecord = new MiniGameSurvivalUserRecordDBInfo { Point = surv.Best, TopPercent = TopPercent(surv.Best) };
		long sich = _db.Queryable<MiniGameRecordDao>().Where(x => x.Uid == u && x.Game == "sichuan").ToList().Select(x => x.Best).DefaultIfEmpty(0).Max();
		resp.SichuanRecord = new MiniGameSichuanUserRecordDBInfo { Score = sich, TopPercent = TopPercent(sich) };
		foreach (MiniGameRecordDao r in _db.Queryable<MiniGameRecordDao>().Where(x => x.Uid == u && x.Game == "action" && x.Best > 0).ToList())
		{
			resp.ActionSingleRecord.Add(new MiniGameActionUserRecordDBInfo { ActionMonster = r.Key, Score = r.Best, TopPercent = 1 });
		}
		foreach (MiniGameRecordDao r in _db.Queryable<MiniGameRecordDao>().Where(x => x.Uid == u && x.Game == "rhythm" && x.Best > 0).ToList())
		{
			resp.RhythmRecord.Add(new MiniGameRhythmUserRecordDBInfo { Point = r.Best, RhythmGameId = r.Key / 10, TopPercent = 1 });
		}
		foreach (MiniGameRecordDao r in _db.Queryable<MiniGameRecordDao>().Where(x => x.Uid == u && x.Game == "hopscotch").ToList())
		{
			foreach (KeyValuePair<int, int[]> b in Get<HopState>(r).Best)
			{
				resp.HopscotchRecord.Add(new MiniGameHopscotchUserRecordDBInfo { StageId = b.Key, CapturedArea = b.Value[0], ClearTime = b.Value[1], TopPercent = 1 });
			}
		}
		return Ok(resp);
	}
}
