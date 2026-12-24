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

// Evil Castle completo:
//  - Castillo clásico (modo 7): puntos por etapa según EvilCastleTimeAttackTable, récords, ranking entre las
//    cuentas del servidor, recompensa por superar la etapa y recompensa diaria por puntuación total.
//  - Torres de la Codicia/Ira/Envidia (modos 16/19/20): piso más alto superado y retos de combate.
//  - Torre de la Salvación (roguelike, modo 21/27): pisos y salas generados con RLFloorTable/RLRoomTable,
//    elección de trajes y reliquias, eventos (RLEventTable), tienda, mejoras, fusión de reliquias,
//    puntuación final (RLScoreTable), obsidiana, crecimiento permanente (RLGrowthTable), batalla rápida,
//    ranking y recompensas de temporada.
public class GameEvilCastleService : IGameEvilCastleService, IBatchEndpointService
{
	// Define_EvilCastleRogueLikeStateType
	private const int StNone = 0;
	private const int StChoiceCostume = 1;
	private const int StChoiceRelic = 2;
	private const int StBattle = 3;
	private const int StShop = 4;
	private const int StEvent = 5;
	private const int StSelectChangeRelic = 6;
	private const int StSelectRemoveRelic = 7;
	private const int StCrystalBattle = 9;

	// Define_EvilCastleRogueLikeRoomType
	private const int RoomNormal = 1;
	private const int RoomElite = 2;
	private const int RoomBoss = 3;
	private const int RoomRelic = 4;
	private const int RoomEvent = 5;
	private const int RoomShop = 6;
	private const int RoomCrystal = 7;

	// Define_EvilCastleRogueLikeChoiceType
	private const int ChCostume = 1;
	private const int ChRelic = 2;
	private const int ChHeal = 3;

	public const int ModeEvilCastle = 7;
	public const int ModeGreed = 16;
	public const int ModeRage = 19;
	public const int ModeEnvy = 20;
	public const int ModeRogueLike = 21;
	public const int ModeRogueLikeCrystal = 27;

	private const int RoomsPerFloor = 3;
	private const int ChoiceOptions = 3;
	private const int PartyMax = 5;
	private const int MaxBurst = 5;

	private readonly ISqlSugarClient _db;

	public GameEvilCastleService(ISqlSugarClient db)
	{
		_db = db;
	}

	// ======================================================================
	// utilidades
	// ======================================================================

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

	private static long Today => new DateTimeOffset(DateTime.UtcNow.Date).ToUnixTimeMilliseconds();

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

	private static T Pick<T>(IList<T> list)
	{
		return list[Random.Shared.Next(list.Count)];
	}

	private static D.RLDefaultTable Def => DesignCache.Get("RLDefaultTable", D.RLDefaultTable.Parser).First();

	private static D.RLLevelTable LevelRow(int level)
	{
		return DesignCache.Get("RLLevelTable", D.RLLevelTable.Parser).FirstOrDefault(x => x.Id == level);
	}

	private static List<D.RLRoomTable> Rooms => DesignCache.Get("RLRoomTable", D.RLRoomTable.Parser);

	private static D.RLRoomTable Room(int groupId, int id)
	{
		return Rooms.FirstOrDefault(x => x.GroupId == groupId && x.Id == id);
	}

	private static List<D.RLRelicTable> Relics => DesignCache.Get("RLRelicTable", D.RLRelicTable.Parser);

	private static D.RLRelicTable Relic(int id)
	{
		return Relics.FirstOrDefault(x => x.Id == id);
	}

	private void Grant(long uid, int type, int id, int count, RewardDBInfoBundle bundle)
	{
		if (count > 0 && type > 0)
		{
			InventoryOps.GrantReward(_db, uid, type, id, count, bundle);
		}
	}

	// ======================================================================
	// perfil del roguelike (permanente) y partida en curso
	// ======================================================================

	private class RunMeta
	{
		public int NextIndex = 1;
		public int FloorsCleared;
		public int EliteWins;
		public int BossWins;
		public int Events;
		public long GoldEarned;
		public long CrystalDamage;
		public int ShopRerolls;
		public int StartPicks;
		public int PendingChoices;
		public int RoomType;
		public int RoomGroup;
		public int RoomId;
		public int BattleGold;
		public double BattleRecovery;
		public bool Finished;
		public int PendingEffect;
		public int PendingEffectValue;
		public Dictionary<long, long> MaxHp = new Dictionary<long, long>();
		public List<int> ShopCostumeIds = new List<int>();
	}

	private EvilCastleRogueLikeInfoDao Profile(long uid)
	{
		EvilCastleRogueLikeInfoDao p = _db.Queryable<EvilCastleRogueLikeInfoDao>().First(x => x.Uid == uid);
		if (p == null)
		{
			p = new EvilCastleRogueLikeInfoDao
			{
				Uid = uid,
				Level = 1,
				MaxTryLevel = 1,
				Season = 1,
				RegularSeason = 1,
				Obsidian = Def.SeasonDefaultObsidian,
				Growth = "{}",
				BestScore = 0,
				TotalScore = 0,
				ApDate = 0,
				RewardClaim = 0,
				CrystalDamage = 0
			};
			p.Index = _db.Insertable(p).ExecuteReturnBigIdentity();
		}
		if (p.MaxTryLevel <= 0)
		{
			p.MaxTryLevel = 1;
		}
		return p;
	}

	private void SaveProfile(EvilCastleRogueLikeInfoDao p)
	{
		_db.Updateable(p).ExecuteCommand();
	}

	private static Dictionary<int, int> Growth(EvilCastleRogueLikeInfoDao p)
	{
		return JsonConvert.DeserializeObject<Dictionary<int, int>>(string.IsNullOrEmpty(p.Growth) ? "{}" : p.Growth) ?? new Dictionary<int, int>();
	}

	private static double GrowthValue(EvilCastleRogueLikeInfoDao p, int type)
	{
		int lv = Growth(p).GetValueOrDefault(type);
		if (lv <= 0)
		{
			return 0;
		}
		D.RLGrowthTable row = DesignCache.Get("RLGrowthTable", D.RLGrowthTable.Parser).Where(x => x.GroupId == type).OrderBy(x => x.Id).Skip(lv - 1).FirstOrDefault();
		return row == null ? 0 : Convert.ToDouble(row.GrowthValue);
	}

	// Los puntos de acción del roguelike se rellenan cada día hasta roguelikeApCount.
	private void RefillAp(long uid, EvilCastleRogueLikeInfoDao p)
	{
		if ((p.ApDate ?? 0) >= Today)
		{
			return;
		}
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid);
		if (u != null && u.RogueLikeAp < Def.RoguelikeApCount)
		{
			u.RogueLikeAp = Def.RoguelikeApCount;
			_db.Updateable(u).UpdateColumns(x => new { x.RogueLikeAp }).ExecuteCommand();
		}
		p.ApDate = Today;
		SaveProfile(p);
	}

	private (EvilCastleRogueLikeInfoResponse run, RunMeta meta) LoadRun(long uid)
	{
		EvilCastleRogueLikeRunDao row = _db.Queryable<EvilCastleRogueLikeRunDao>().First(x => x.Uid == uid);
		if (row == null || string.IsNullOrEmpty(row.State))
		{
			return (null, null);
		}
		EvilCastleRogueLikeInfoResponse run = EvilCastleRogueLikeInfoResponse.Parser.ParseFrom(Convert.FromBase64String(row.State));
		RunMeta meta = JsonConvert.DeserializeObject<RunMeta>(row.Meta ?? "{}") ?? new RunMeta();
		return (run, meta);
	}

	private void SaveRun(long uid, EvilCastleRogueLikeInfoResponse run, RunMeta meta)
	{
		EvilCastleRogueLikeRunDao row = new EvilCastleRogueLikeRunDao
		{
			Uid = uid,
			State = Convert.ToBase64String(run.ToByteArray()),
			Meta = JsonConvert.SerializeObject(meta)
		};
		_db.Storageable(row).ExecuteCommand();
	}

	private void DeleteRun(long uid)
	{
		_db.Deleteable<EvilCastleRogueLikeRunDao>().Where(x => x.Uid == uid).ExecuteCommand();
	}

	// ---------- personajes de la partida ----------

	private static readonly Dictionary<int, D.CharTable> _charByUnique = new Dictionary<int, D.CharTable>();

	private static D.CharTable CharForUnique(int uniqueId)
	{
		lock (_charByUnique)
		{
			if (!_charByUnique.TryGetValue(uniqueId, out D.CharTable c))
			{
				c = DesignCache.Get("CharTable", D.CharTable.Parser).Where(x => x.UniqueCharId == uniqueId).OrderByDescending(x => x.Grade).ThenByDescending(x => x.Growthgrade).FirstOrDefault();
				_charByUnique[uniqueId] = c;
			}
			return c;
		}
	}

	// Vida máxima: vida base del personaje × (1 + crecimiento acumulado por nivel) × mejora de vida del crecimiento.
	private static long MaxHp(D.CharTable c, int level, double hpBonus)
	{
		double growth = DesignCache.Get("CharLevelTable", D.CharLevelTable.Parser).FirstOrDefault(x => x.GroupId == c.CharGrowthId && x.Id == level)?.Health ?? 0; // health ya es acumulado por nivel
		return Math.Max(1, (long)Math.Round(Convert.ToDouble(c.HealthValue) * (1 + growth) * (1 + hpBonus)));
	}

	private static List<D.CostumeTable> CostumePool()
	{
		return DesignCache.Get("CostumeTable", D.CostumeTable.Parser).Where(x => x.UseRoguelike == 1 && CharForUnique(x.UseUniqueCharId) != null).ToList();
	}

	private static List<int> CostumeOptions(EvilCastleRogueLikeInfoResponse run, int count)
	{
		HashSet<int> haveUnique = new HashSet<int>(run.CharInfo.Select(c => DesignCache.Get("CharTable", D.CharTable.Parser).FirstOrDefault(x => x.Id == c.Id)?.UniqueCharId ?? 0));
		List<D.CostumeTable> pool = CostumePool().Where(x => !haveUnique.Contains(x.UseUniqueCharId)).ToList();
		if (pool.Count == 0)
		{
			pool = CostumePool();
		}
		return pool.OrderBy(_ => Random.Shared.Next()).Select(x => x.Id).Distinct().Take(count).ToList();
	}

	private CharDBInfo AddCostume(EvilCastleRogueLikeInfoResponse run, RunMeta meta, EvilCastleRogueLikeInfoDao p, int costumeId, out CostumeDBInfo costume)
	{
		costume = null;
		D.CostumeTable ct = DesignCache.Get("CostumeTable", D.CostumeTable.Parser).FirstOrDefault(x => x.Id == costumeId);
		if (ct == null)
		{
			return null;
		}
		D.CharTable c = CharForUnique(ct.UseUniqueCharId);
		if (c == null)
		{
			return null;
		}
		CharDBInfo existing = run.CharInfo.FirstOrDefault(x => x.Id == c.Id);
		long costumeIndex = meta.NextIndex++;
		costume = new CostumeDBInfo
		{
			InvenIndex = costumeIndex,
			Id = costumeId,
			Level = 1,
			DesignId = costumeId
		};
		if (existing != null)
		{
			// Mismo personaje: el traje nuevo se añade y se equipa.
			costume.UseChar = existing.InvenIndex;
			foreach (CostumeDBInfo old in run.CostumeInfo.Where(x => x.UseChar == existing.InvenIndex))
			{
				old.UseChar = 0;
			}
			existing.UseCostume = costumeIndex;
			existing.CostumeId = costumeId;
			run.CostumeInfo.Add(costume);
			return existing;
		}
		long charIndex = meta.NextIndex++;
		int level = Def.CharLevel;
		long hp = MaxHp(c, level, GrowthValue(p, 1));
		meta.MaxHp[charIndex] = hp;
		CharDBInfo ch = new CharDBInfo
		{
			InvenIndex = charIndex,
			Id = c.Id,
			Hp = hp,
			Level = level,
			CostumeId = costumeId,
			UseCostume = costumeIndex
		};
		costume.UseChar = charIndex;
		run.CharInfo.Add(ch);
		run.CostumeInfo.Add(costume);
		if (run.DeckInfo.Count < PartyMax)
		{
			int seq = Enumerable.Range(1, PartyMax).First(s => run.DeckInfo.All(d => d.Sequence != s));
			run.DeckInfo.Add(new DeckDBInfo { CharInvenIndex = charIndex, Position = -1, Sequence = seq });
		}
		return ch;
	}

	private static long MaxOf(RunMeta meta, CharDBInfo c)
	{
		return Math.Max(meta.MaxHp.GetValueOrDefault(c.InvenIndex, c.Hp), 1);
	}

	private static void HealAll(EvilCastleRogueLikeInfoResponse run, RunMeta meta, double rate, bool includeDead)
	{
		foreach (CharDBInfo c in run.CharInfo)
		{
			if (c.Hp <= 0 && !includeDead)
			{
				continue;
			}
			long max = MaxOf(meta, c);
			c.Hp = Math.Min(max, c.Hp + (long)Math.Round(max * rate));
		}
	}

	private static void DamageAll(EvilCastleRogueLikeInfoResponse run, RunMeta meta, double rate)
	{
		foreach (CharDBInfo c in run.CharInfo.Where(x => x.Hp > 0))
		{
			long max = MaxOf(meta, c);
			c.Hp = Math.Max(1, c.Hp - (long)Math.Round(max * rate));
		}
	}

	// ---------- reliquias ----------

	private RelicDBInfo AddRelic(EvilCastleRogueLikeInfoResponse run, RunMeta meta, int relicId)
	{
		if (Relic(relicId) == null)
		{
			return null;
		}
		RelicDBInfo r = new RelicDBInfo { InvenIndex = meta.NextIndex++, Id = relicId };
		run.RelicInfo.Add(r);
		return r;
	}

	// Elige reliquias según RLRelicChoiceTable: rareza por rateGrade y tipo de reliquia.
	private List<int> RelicOptions(EvilCastleRogueLikeInfoResponse run, int choiceTableId, int count)
	{
		D.RLRelicChoiceTable ch = DesignCache.Get("RLRelicChoiceTable", D.RLRelicChoiceTable.Parser).FirstOrDefault(x => x.Id == choiceTableId);
		int relicType = ch?.RelicType ?? 0;
		HashSet<int> owned = new HashSet<int>(run.RelicInfo.Select(r => r.Id));
		List<int> result = new List<int>();
		for (int guard = 0; result.Count < count && guard < 50; guard++)
		{
			int grade = ch == null ? 0 : Weighted(ch.RateGrade.ToList());
			List<D.RLRelicTable> pool = Relics.Where(x => x.RelicType == relicType && (grade < 0 || x.Grade == grade) && !owned.Contains(x.Id) && !result.Contains(x.Id)).ToList();
			if (pool.Count == 0)
			{
				pool = Relics.Where(x => x.RelicType == relicType && !owned.Contains(x.Id) && !result.Contains(x.Id)).ToList();
			}
			if (pool.Count == 0)
			{
				break;
			}
			result.Add(Pick(pool).Id);
		}
		return result;
	}

	// ---------- mapa ----------

	private static int RoomGroupForType(D.RLFloorTable f, int type)
	{
		// roomGroupId: [normal, élite, jefe, reliquia, evento, tienda]
		int idx = type switch
		{
			RoomNormal => 0,
			RoomElite => 1,
			RoomBoss => 2,
			RoomRelic => 3,
			RoomEvent => 4,
			RoomShop => 5,
			_ => -1
		};
		return idx >= 0 && idx < f.RoomGroupId.Count ? f.RoomGroupId[idx] : 0;
	}

	private static int BattleLevelFor(D.RLFloorTable f, int type)
	{
		(int min, int max) = type switch
		{
			RoomElite => (f.EliteBattleLevelMin, f.EliteBattleLevelMax),
			RoomBoss => (f.BossBattleLevelMin, f.BossBattleLevelMax),
			RoomEvent => (f.EventBattleLevelMin, f.EventBattleLevelMax),
			_ => (f.NormalBattleLevelMin, f.NormalBattleLevelMax)
		};
		if (max < min)
		{
			max = min;
		}
		return Random.Shared.Next(min, max + 1);
	}

	private static D.RLFloorTable FloorRow(int levelGroup, int floor)
	{
		return DesignCache.Get("RLFloorTable", D.RLFloorTable.Parser).FirstOrDefault(x => x.GroupId == levelGroup && x.Id == floor);
	}

	private static EvilCastleRogueLikeRoomInfo MakeRoom(int number, int type, int groupId, int battleLevel)
	{
		int id = 1;
		if (type == RoomNormal || type == RoomElite || type == RoomBoss || type == RoomEvent)
		{
			int maxId = Rooms.Where(x => x.GroupId == groupId).Select(x => x.Id).DefaultIfEmpty(1).Max();
			id = Math.Clamp(battleLevel, 1, maxId);
		}
		return new EvilCastleRogueLikeRoomInfo { Number = number, GroupId = groupId, Id = id, IsClear = 0 };
	}

	private List<EvilCastleRogueLikeFloorInfo> GenerateFloors(int level)
	{
		D.RLLevelTable lv = LevelRow(level);
		List<EvilCastleRogueLikeFloorInfo> floors = new List<EvilCastleRogueLikeFloorInfo>();
		int count = lv?.FloorCount ?? 10;
		HashSet<int> bossFloors = new HashSet<int>(lv?.BossRoom ?? (IEnumerable<int>)new[] { count });
		for (int n = 1; n <= count; n++)
		{
			D.RLFloorTable f = FloorRow(level, n) ?? FloorRow(1, Math.Min(n, 10));
			EvilCastleRogueLikeFloorInfo fi = new EvilCastleRogueLikeFloorInfo { Number = n };
			if (bossFloors.Contains(n))
			{
				int g = RoomGroupForType(f, RoomBoss);
				fi.RoomInfo.Add(MakeRoom(1, RoomBoss, g, BattleLevelFor(f, RoomBoss)));
			}
			else
			{
				List<int> ratios = f.RoomRatio.ToList();
				for (int r = 1; r <= RoomsPerFloor; r++)
				{
					int idx = Weighted(ratios);
					int type = idx switch
					{
						0 => RoomNormal,
						1 => RoomElite,
						2 => RoomBoss,
						3 => RoomRelic,
						4 => RoomEvent,
						5 => RoomShop,
						_ => RoomNormal
					};
					// El primer piso siempre empieza con combates normales.
					if (n == 1)
					{
						type = RoomNormal;
					}
					int g = RoomGroupForType(f, type);
					if (g == 0)
					{
						type = RoomNormal;
						g = RoomGroupForType(f, RoomNormal);
					}
					fi.RoomInfo.Add(MakeRoom(r, type, g, BattleLevelFor(f, type)));
				}
			}
			floors.Add(fi);
		}
		// Sala de cristal: aparece al final a partir del nivel indicado.
		if (level >= Def.CrystalAppearLevel && Room(Def.CrystalRoomGroupId, Def.CrystalRoomId) != null)
		{
			EvilCastleRogueLikeFloorInfo cf = new EvilCastleRogueLikeFloorInfo { Number = count + 1 };
			cf.RoomInfo.Add(new EvilCastleRogueLikeRoomInfo { Number = 1, GroupId = Def.CrystalRoomGroupId, Id = Def.CrystalRoomId });
			floors.Add(cf);
		}
		return floors;
	}

	private static EvilCastleRogueLikeRoomInfo CurrentRoom(EvilCastleRogueLikeInfoResponse run)
	{
		return run.FloorInfo.FirstOrDefault(f => f.Number == run.StateInfo.Floor)?.RoomInfo.FirstOrDefault(r => r.Number == run.StateInfo.Room);
	}

	private static int ClearFloor(EvilCastleRogueLikeInfoResponse run)
	{
		int cleared = 0;
		foreach (EvilCastleRogueLikeFloorInfo f in run.FloorInfo.OrderBy(x => x.Number))
		{
			if (f.RoomInfo.Any(r => r.IsClear == 1))
			{
				cleared = f.Number;
				continue;
			}
			break;
		}
		return cleared;
	}

	private static int RoomType(EvilCastleRogueLikeRoomInfo room)
	{
		return Room(room.GroupId, room.Id)?.Type ?? 0;
	}

	// Marca la sala actual como superada y vuelve al mapa. Devuelve si la partida termina (último piso).
	private bool ClearCurrentRoom(EvilCastleRogueLikeInfoResponse run, RunMeta meta)
	{
		EvilCastleRogueLikeRoomInfo room = CurrentRoom(run);
		if (room != null && room.IsClear == 0)
		{
			room.IsClear = 1;
			meta.FloorsCleared = Math.Max(meta.FloorsCleared, run.StateInfo.Floor);
		}
		run.StateInfo.State = StNone;
		run.ChoiceInfo = new EvilCastleRogueLikeChoiceInfo();
		run.EventInfo = new EvilCastleRogueLikeEventInfo();
		run.ShopInfo = new EvilCastleRogueLikeShopDBInfo();
		return run.StateInfo.Floor >= run.FloorInfo.Select(f => f.Number).DefaultIfEmpty(0).Max();
	}

	// ======================================================================
	// puntuación final
	// ======================================================================

	private EvilCastleRogueLikeScoreInfo FinishRun(long uid, EvilCastleRogueLikeInfoResponse run, RunMeta meta, bool cleared, bool giveUp)
	{
		EvilCastleRogueLikeInfoDao p = Profile(uid);
		D.RLLevelTable lv = LevelRow(run.Level);
		EvilCastleRogueLikeScoreInfo s = Score(run, meta);
		double bonus = lv == null ? 1 : Convert.ToDouble(lv.ScoreBonusRate);
		int total = (int)Math.Round(s.ScoreItemInfo.Sum(x => (long)x.Score) * bonus);
		double obs = total * Convert.ToDouble(Def.ObsidianChangeRate);
		if (giveUp)
		{
			obs *= 1 - Convert.ToDouble(Def.GiveUpPenalty);
		}
		s.TotalScore = total;
		s.Obsidian = (int)Math.Round(obs);
		p.Obsidian += s.Obsidian;
		p.BestScore = Math.Max(p.BestScore ?? 0, total);
		p.TotalScore = (p.TotalScore ?? 0) + total;
		p.CrystalDamage = Math.Max(p.CrystalDamage ?? 0, meta.CrystalDamage);
		if (cleared)
		{
			p.MaxTryLevel = Math.Max(p.MaxTryLevel, Math.Min(run.Level + 1, DesignCache.Get("RLLevelTable", D.RLLevelTable.Parser).Max(x => x.Id)));
			if (run.Level > p.MaxRewardLevel && lv != null)
			{
				RewardDBInfoBundle bundle = new RewardDBInfoBundle();
				for (int i = 0; i < lv.RewardType.Count; i++)
				{
					Grant(uid, lv.RewardType[i], lv.RewardId[i], lv.RewardCount[i], bundle);
				}
				p.MaxRewardLevel = run.Level;
			}
		}
		p.Floor = 0;
		p.Room = 0;
		p.State = 0;
		SaveProfile(p);
		s.Obsidian = p.Obsidian;
		s.AllUserTotalScore = AllUserScore();
		s.MaxTryLevel = p.MaxTryLevel;
		s.MaxRewardLevel = p.MaxRewardLevel;
		s.CrystalDamage = meta.CrystalDamage;
		DeleteRun(uid);
		return s;
	}

	private static EvilCastleRogueLikeScoreInfo Score(EvilCastleRogueLikeInfoResponse run, RunMeta meta)
	{
		EvilCastleRogueLikeScoreInfo s = new EvilCastleRogueLikeScoreInfo();
		foreach (D.RLScoreTable row in DesignCache.Get("RLScoreTable", D.RLScoreTable.Parser))
		{
			long count;
			switch (row.ScoreType)
			{
			case 1:
				count = meta.FloorsCleared;
				break;
			case 2:
				count = meta.GoldEarned >= row.ScoreConditionValue ? 1 : 0;
				break;
			case 3:
				count = run.RelicInfo.Count >= row.ScoreConditionValue ? 1 : 0;
				break;
			case 4:
				count = run.CharInfo.Count <= row.ScoreConditionValue ? 1 : 0;
				break;
			case 5:
				count = run.CharInfo.Count >= row.ScoreConditionValue ? 1 : 0;
				break;
			case 6:
				count = meta.Events >= row.ScoreConditionValue ? 1 : 0;
				break;
			case 7:
				count = meta.EliteWins;
				break;
			case 8:
				count = meta.BossWins;
				break;
			case 9:
				count = Def.CrystalDamageScoreConversion > 0 ? meta.CrystalDamage / Def.CrystalDamageScoreConversion : 0;
				break;
			default:
				count = 0;
				break;
			}
			if (count <= 0)
			{
				continue;
			}
			s.ScoreItemInfo.Add(new EvilCastleRogueLikeScoreItem
			{
				Id = row.Id,
				Count = (int)Math.Min(int.MaxValue, count),
				Score = (int)Math.Min(int.MaxValue, count * row.ScoreValue)
			});
		}
		return s;
	}

	private long AllUserScore()
	{
		return _db.Queryable<EvilCastleRogueLikeInfoDao>().ToList().Sum(x => x.TotalScore ?? 0);
	}

	// ======================================================================
	// respuestas comunes del roguelike
	// ======================================================================

	private static EvilCastleRogueLikeStateInfo StateCopy(EvilCastleRogueLikeInfoResponse run)
	{
		return run.StateInfo.Clone();
	}

	private static EvilCastleRogueLikeRoomInfo RoomCopy(EvilCastleRogueLikeInfoResponse run)
	{
		return CurrentRoom(run)?.Clone() ?? new EvilCastleRogueLikeRoomInfo();
	}

	// Entra en el contenido de la sala actual.
	private void EnterRoomContent(EvilCastleRogueLikeInfoResponse run, RunMeta meta, EvilCastleRogueLikeInfoDao p)
	{
		EvilCastleRogueLikeRoomInfo room = CurrentRoom(run);
		D.RLRoomTable rt = Room(room.GroupId, room.Id);
		int type = rt?.Type ?? RoomNormal;
		meta.RoomType = type;
		meta.RoomGroup = room.GroupId;
		meta.RoomId = room.Id;
		D.RLLevelTable lv = LevelRow(run.Level);
		switch (type)
		{
		case RoomNormal:
		case RoomElite:
		case RoomBoss:
			run.StateInfo.State = StBattle;
			run.BattleLevel = room.Id;
			meta.BattleGold = (int)Math.Round((rt?.BattleRewardPoint ?? 0) * Convert.ToDouble(lv?.GetGoldRate ?? 1));
			meta.BattleRecovery = Convert.ToDouble(rt?.BattleRecoveryRate ?? 0);
			break;
		case RoomCrystal:
			run.StateInfo.State = StCrystalBattle;
			run.BattleLevel = room.Id;
			meta.BattleGold = 0;
			meta.BattleRecovery = 0;
			break;
		case RoomRelic:
		{
			run.StateInfo.State = StChoiceRelic;
			run.ChoiceInfo = new EvilCastleRogueLikeChoiceInfo { Type = ChRelic };
			run.ChoiceInfo.Id.AddRange(RelicOptions(run, rt?.RewardRelicId.FirstOrDefault() ?? 101, ChoiceOptions));
			break;
		}
		case RoomEvent:
		{
			D.RLEventChoiceTable ec = DesignCache.Get("RLEventChoiceTable", D.RLEventChoiceTable.Parser).FirstOrDefault(x => x.Id == (rt?.EventChoiceId ?? 1));
			List<int> groups = ec?.EventGroupId.ToList() ?? new List<int> { 1 };
			List<D.RLEventTable> events = DesignCache.Get("RLEventTable", D.RLEventTable.Parser).Where(x => groups.Contains(x.GroupId)).ToList();
			D.RLEventTable ev = events.Count > 0 ? Pick(events) : null;
			run.StateInfo.State = StEvent;
			run.EventInfo = new EvilCastleRogueLikeEventInfo { GroupId = ev?.GroupId ?? 0, Id = ev?.Id ?? 0 };
			D.RLFloorTable f = FloorRow(run.Level, run.StateInfo.Floor) ?? FloorRow(1, 1);
			run.BattleLevel = BattleLevelFor(f, RoomEvent);
			break;
		}
		case RoomShop:
			run.StateInfo.State = StShop;
			meta.ShopRerolls = 0;
			run.ShopInfo = MakeShop(run, meta, p, rt?.ShopTableId ?? 1);
			break;
		}
	}

	private EvilCastleRogueLikeShopDBInfo MakeShop(EvilCastleRogueLikeInfoResponse run, RunMeta meta, EvilCastleRogueLikeInfoDao p, int shopTableId)
	{
		D.RLShopTable st = DesignCache.Get("RLShopTable", D.RLShopTable.Parser).FirstOrDefault(x => x.Id == shopTableId) ?? DesignCache.Get("RLShopTable", D.RLShopTable.Parser).First();
		D.RLLevelTable lv = LevelRow(run.Level);
		double discountChance = Convert.ToDouble(lv?.ShopDiscountChance ?? 0) + GrowthValue(p, 6);
		double discountRate = Convert.ToDouble(Def.ShopDiscountRate);
		int Price(int basePrice)
		{
			return Random.Shared.NextDouble() < discountChance ? (int)Math.Round(basePrice * discountRate) : basePrice;
		}
		EvilCastleRogueLikeShopDBInfo shop = new EvilCastleRogueLikeShopDBInfo
		{
			ReRollPrice = Def.ShopRerollPrice + meta.ShopRerolls * Def.ShopRerollExpensive
		};
		// Trajes: tantos como opciones de ranura tenga la tienda.
		foreach (int cid in CostumeOptions(run, st.HaveCharCostumeSlotOption.Count))
		{
			shop.ItemInfo.Add(new EvilCastleRogueLikeShopItemInfo { Type = ChCostume, Id = cid, Price = Price(Def.ShopCharCostumePrice) });
		}
		foreach (int rid in RelicOptions(run, st.SellRelicChoiceTableId, st.SellRelicCount))
		{
			shop.ItemInfo.Add(new EvilCastleRogueLikeShopItemInfo { Type = ChRelic, Id = rid, Price = Price(Relic(rid)?.RelicPrice ?? 0) });
		}
		shop.ItemInfo.Add(new EvilCastleRogueLikeShopItemInfo { Type = ChHeal, Id = 0, Price = Price(Def.ShopHealPrice) });
		return shop;
	}

	// ======================================================================
	// endpoints del roguelike
	// ======================================================================

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeInfo(string data, string uid)
	{
		long u = long.Parse(uid);
		EvilCastleRogueLikeInfoDao p = Profile(u);
		RefillAp(u, p);
		(EvilCastleRogueLikeInfoResponse run, RunMeta _) = LoadRun(u);
		EvilCastleRogueLikeInfoResponse r = run?.Clone() ?? new EvilCastleRogueLikeInfoResponse
		{
			StateInfo = new EvilCastleRogueLikeStateInfo(),
			ChoiceInfo = new EvilCastleRogueLikeChoiceInfo(),
			EventInfo = new EvilCastleRogueLikeEventInfo(),
			ShopInfo = new EvilCastleRogueLikeShopDBInfo()
		};
		if (run == null)
		{
			r.Level = p.Level <= 0 ? 1 : p.Level;
		}
		r.GroupId = r.Level;
		r.Id = r.Level;
		r.MaxTryLevel = p.MaxTryLevel;
		r.Obsidian = p.Obsidian;
		r.Season = p.Season <= 0 ? 1 : p.Season;
		r.RegularSeason = p.RegularSeason <= 0 ? 1 : p.RegularSeason;
		r.SeasonReward = p.IsSeasonReward == 1;
		r.MaxRewardLevel = p.MaxRewardLevel;
		r.HighestCrystalDamage = p.CrystalDamage ?? 0;
		r.GrowthInfo.Clear();
		foreach (KeyValuePair<int, int> g in Growth(p).OrderBy(x => x.Key))
		{
			r.GrowthInfo.Add(new EvilCastleRogueLikeGrowthDBInfo { Type = g.Key, Level = g.Value });
		}
		return Ok(r);
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeAllUserScoreInfo(string data, string uid)
	{
		return Ok(new EvilCastleRogueLikeAllUserScoreInfoResponse { AllUserTotalScore = AllUserScore() });
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeEnter(string data, string uid)
	{
		EvilCastleRogueLikeEnterRequest req = Parse(data, EvilCastleRogueLikeEnterRequest.Parser);
		long u = long.Parse(uid);
		EvilCastleRogueLikeInfoDao p = Profile(u);
		RefillAp(u, p);
		D.RLLevelTable lv = LevelRow(req.Level);
		if (lv == null || req.Level > p.MaxTryLevel || LoadRun(u).run != null)
		{
			return Error();
		}
		UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == u);
		if (user == null || user.RogueLikeAp <= 0)
		{
			return Error();
		}
		user.RogueLikeAp -= 1;
		_db.Updateable(user).UpdateColumns(x => new { x.RogueLikeAp }).ExecuteCommand();
		RunMeta meta = new RunMeta();
		EvilCastleRogueLikeInfoResponse run = new EvilCastleRogueLikeInfoResponse
		{
			Level = req.Level,
			GroupId = req.Level,
			Id = req.Level,
			StateInfo = new EvilCastleRogueLikeStateInfo { Floor = 0, Room = 0, State = StChoiceCostume },
			RogueLikeGold = lv.StartGold,
			ReRoll = Def.StartReroll + (int)GrowthValue(p, 8),
			EventInfo = new EvilCastleRogueLikeEventInfo(),
			ShopInfo = new EvilCastleRogueLikeShopDBInfo()
		};
		run.FloorInfo.AddRange(GenerateFloors(req.Level));
		meta.PendingChoices = Def.StartCostumeCount;
		run.ChoiceInfo = new EvilCastleRogueLikeChoiceInfo { Type = ChCostume };
		run.ChoiceInfo.Id.AddRange(CostumeOptions(run, ChoiceOptions));
		p.Level = req.Level;
		SaveProfile(p);
		SaveRun(u, run, meta);
		EvilCastleRogueLikeEnterResponse r = new EvilCastleRogueLikeEnterResponse
		{
			ChoiceInfo = run.ChoiceInfo.Clone(),
			StateInfo = StateCopy(run),
			RogueLikeGold = run.RogueLikeGold,
			ReRoll = run.ReRoll
		};
		r.FloorInfo.AddRange(run.FloorInfo.Select(f => f.Clone()));
		return Ok(r);
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeRewardReRoll(string data, string uid)
	{
		long u = long.Parse(uid);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || run.ReRoll <= 0 || run.ChoiceInfo == null || run.ChoiceInfo.Id.Count == 0)
		{
			return Error();
		}
		run.ReRoll -= 1;
		int n = run.ChoiceInfo.Id.Count;
		run.ChoiceInfo.Id.Clear();
		if (run.ChoiceInfo.Type == ChCostume)
		{
			run.ChoiceInfo.Id.AddRange(CostumeOptions(run, n));
		}
		else
		{
			D.RLRoomTable rt = Room(meta.RoomGroup, meta.RoomId);
			run.ChoiceInfo.Id.AddRange(RelicOptions(run, rt?.RewardRelicId.FirstOrDefault() ?? 101, n));
		}
		SaveRun(u, run, meta);
		return Ok(new EvilCastleRogueLikeRewardReRollResponse { Count = run.ReRoll, ChoiceInfo = run.ChoiceInfo.Clone() });
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeSelectReward(string data, string uid)
	{
		EvilCastleRogueLikeSelectRewardRequest req = Parse(data, EvilCastleRogueLikeSelectRewardRequest.Parser);
		long u = long.Parse(uid);
		EvilCastleRogueLikeInfoDao p = Profile(u);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || (run.StateInfo.State != StChoiceCostume && run.StateInfo.State != StChoiceRelic))
		{
			return Error();
		}
		EvilCastleRogueLikeSelectRewardResponse r = new EvilCastleRogueLikeSelectRewardResponse();
		int choiceType = run.ChoiceInfo?.Type ?? 0;
		if (req.Type == ChHeal)
		{
			// Renunciar a la recompensa para curar al grupo.
			HealAll(run, meta, Convert.ToDouble(Def.ShopHealRate) / 100.0, false);
			r.CharInfo.AddRange(run.CharInfo.Select(c => c.Clone()));
		}
		else
		{
			if (req.Type != choiceType || !run.ChoiceInfo.Id.Contains(req.Id))
			{
				return Error();
			}
			if (choiceType == ChCostume)
			{
				CharDBInfo ch = AddCostume(run, meta, p, req.Id, out CostumeDBInfo costume);
				if (ch == null)
				{
					return Error();
				}
				r.CharInfo.Add(ch.Clone());
				r.CostumeInfo = costume;
			}
			else
			{
				RelicDBInfo rel = AddRelic(run, meta, req.Id);
				if (rel == null)
				{
					return Error();
				}
				r.RelicInfo = rel;
			}
		}
		meta.PendingChoices = Math.Max(0, meta.PendingChoices - 1);
		if (meta.PendingChoices > 0 && choiceType == ChCostume)
		{
			run.ChoiceInfo = new EvilCastleRogueLikeChoiceInfo { Type = ChCostume };
			run.ChoiceInfo.Id.AddRange(CostumeOptions(run, ChoiceOptions));
		}
		else if (run.StateInfo.Floor == 0)
		{
			// Fin de la selección inicial: al mapa.
			run.StateInfo.State = StNone;
			run.ChoiceInfo = new EvilCastleRogueLikeChoiceInfo();
		}
		else
		{
			ClearCurrentRoom(run, meta);
		}
		SaveRun(u, run, meta);
		r.StateInfo = StateCopy(run);
		r.ChoiceInfo = run.ChoiceInfo.Clone();
		r.ClearFloor = ClearFloor(run);
		r.ClearRoomInfo = RoomCopy(run);
		r.RogueLikeGold = run.RogueLikeGold;
		r.ReRoll = run.ReRoll;
		r.DeckInfo.AddRange(run.DeckInfo.Select(d => d.Clone()));
		return Ok(r);
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeMoveFloor(string data, string uid)
	{
		EvilCastleRogueLikeMoveFloorRequest req = Parse(data, EvilCastleRogueLikeMoveFloorRequest.Parser);
		long u = long.Parse(uid);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || run.StateInfo.State != StNone)
		{
			return Error();
		}
		bool currentDone = run.StateInfo.Floor == 0 || (CurrentRoom(run)?.IsClear ?? 0) == 1;
		EvilCastleRogueLikeFloorInfo target = run.FloorInfo.FirstOrDefault(f => f.Number == req.Floor);
		if (!currentDone || target == null || req.Floor != run.StateInfo.Floor + 1 || target.RoomInfo.All(x => x.Number != req.Number))
		{
			return Error();
		}
		run.StateInfo.Floor = req.Floor;
		run.StateInfo.Room = req.Number;
		SaveRun(u, run, meta);
		return Ok(new EvilCastleRogueLikeMoveFloorResponse
		{
			StateInfo = StateCopy(run),
			ClearFloor = ClearFloor(run),
			ClearRoomInfo = RoomCopy(run)
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeRoomEnter(string data, string uid)
	{
		EvilCastleRogueLikeRoomEnterRequest req = Parse(data, EvilCastleRogueLikeRoomEnterRequest.Parser);
		long u = long.Parse(uid);
		EvilCastleRogueLikeInfoDao p = Profile(u);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || run.StateInfo.State != StNone)
		{
			return Error();
		}
		// Si todavía no se eligió sala en este piso (o el anterior está superado), se avanza al siguiente.
		bool currentDone = run.StateInfo.Floor == 0 || (CurrentRoom(run)?.IsClear ?? 0) == 1;
		if (currentDone)
		{
			EvilCastleRogueLikeFloorInfo next = run.FloorInfo.FirstOrDefault(f => f.Number == run.StateInfo.Floor + 1);
			if (next == null || next.RoomInfo.All(x => x.Number != req.RoomNumber))
			{
				return Error();
			}
			run.StateInfo.Floor = next.Number;
		}
		else if (run.FloorInfo.First(f => f.Number == run.StateInfo.Floor).RoomInfo.All(x => x.Number != req.RoomNumber))
		{
			return Error();
		}
		run.StateInfo.Room = req.RoomNumber;
		EnterRoomContent(run, meta, p);
		SaveRun(u, run, meta);
		return Ok(new EvilCastleRogueLikeRoomEnterResponse
		{
			StateInfo = StateCopy(run),
			ChoiceInfo = run.ChoiceInfo?.Clone() ?? new EvilCastleRogueLikeChoiceInfo(),
			EventInfo = run.EventInfo?.Clone() ?? new EvilCastleRogueLikeEventInfo(),
			ShopInfo = run.ShopInfo?.Clone() ?? new EvilCastleRogueLikeShopDBInfo(),
			BattleLevel = run.BattleLevel,
			RogueLikeGold = run.RogueLikeGold,
			ClearFloor = ClearFloor(run),
			ClearRoomInfo = RoomCopy(run)
		});
	}

	// Resultado de un combate del roguelike (llamado desde BattleEnd).
	public void OnRogueLikeBattleEnd(long uid, BattleEndRequest req, BattleEndResponse resp)
	{
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(uid);
		if (run == null || (run.StateInfo.State != StBattle && run.StateInfo.State != StCrystalBattle))
		{
			return;
		}
		// Vida de cada personaje tras el combate.
		foreach (CharDBInfo c in req.CharInfo)
		{
			CharDBInfo mine = run.CharInfo.FirstOrDefault(x => x.InvenIndex == c.InvenIndex);
			if (mine != null)
			{
				long max = MaxOf(meta, mine);
				if (c.Hp > max)
				{
					meta.MaxHp[mine.InvenIndex] = c.Hp;
				}
				mine.Hp = Math.Max(0, c.Hp);
			}
		}
		bool win = req.BattleResult == 1;
		int type = meta.RoomType;
		if (run.StateInfo.State == StCrystalBattle)
		{
			meta.CrystalDamage = Math.Max(meta.CrystalDamage, req.TotalDamage);
			ClearCurrentRoom(run, meta);
			resp.EvilCastleRogueLikeScoreInfo = FinishRun(uid, run, meta, true, false);
			resp.RogueLikeGold = run.RogueLikeGold;
			resp.CharInfo.Clear();
			resp.CharInfo.AddRange(run.CharInfo.Select(x => x.Clone()));
			return;
		}
		if (!win || run.CharInfo.All(x => x.Hp <= 0))
		{
			resp.EvilCastleRogueLikeScoreInfo = FinishRun(uid, run, meta, false, false);
			resp.EvileCastleRogueLikeStateInfo = new EvilCastleRogueLikeStateInfo();
			resp.CharInfo.Clear();
			resp.CharInfo.AddRange(run.CharInfo.Select(x => x.Clone()));
			return;
		}
		run.RogueLikeGold += meta.BattleGold;
		meta.GoldEarned += meta.BattleGold;
		HealAll(run, meta, meta.BattleRecovery, false);
		if (type == RoomElite)
		{
			meta.EliteWins++;
		}
		if (type == RoomBoss)
		{
			meta.BossWins++;
		}
		D.RLRoomTable rt = Room(meta.RoomGroup, meta.RoomId);
		bool lastFloor = run.StateInfo.Floor >= run.FloorInfo.Where(f => RoomType(f.RoomInfo.First()) != RoomCrystal).Select(f => f.Number).DefaultIfEmpty(0).Max();
		if (type == RoomBoss && lastFloor)
		{
			ClearCurrentRoom(run, meta);
			// Con sala de cristal la partida continúa en ella; si no, termina superada.
			if (run.FloorInfo.Any(f => f.Number > run.StateInfo.Floor))
			{
				SaveRun(uid, run, meta);
			}
			else
			{
				resp.EvilCastleRogueLikeScoreInfo = FinishRun(uid, run, meta, true, false);
			}
		}
		else if (rt != null && rt.RewardRelicId.Count > 0)
		{
			run.StateInfo.State = StChoiceRelic;
			run.ChoiceInfo = new EvilCastleRogueLikeChoiceInfo { Type = ChRelic };
			run.ChoiceInfo.Id.AddRange(RelicOptions(run, rt.RewardRelicId[0], ChoiceOptions));
			meta.PendingChoices = 1;
			SaveRun(uid, run, meta);
		}
		else if (rt != null && rt.CostumeChoiceCount > 0)
		{
			run.StateInfo.State = StChoiceCostume;
			run.ChoiceInfo = new EvilCastleRogueLikeChoiceInfo { Type = ChCostume };
			run.ChoiceInfo.Id.AddRange(CostumeOptions(run, ChoiceOptions));
			meta.PendingChoices = rt.CostumeChoiceCount;
			SaveRun(uid, run, meta);
		}
		else
		{
			ClearCurrentRoom(run, meta);
			SaveRun(uid, run, meta);
		}
		resp.EvileCastleRogueLikeStateInfo = StateCopy(run);
		resp.EvileCastleRogueLikeChoiceInfo = run.ChoiceInfo?.Clone() ?? new EvilCastleRogueLikeChoiceInfo();
		resp.EvileCastleRogueLikeReRoll = run.ReRoll;
		resp.RogueLikeGold = run.RogueLikeGold;
		resp.ClearFloor = ClearFloor(run);
		resp.ClearRoomInfo = RoomCopy(run);
		resp.EvileCastleRogueLikeDeckInfo.AddRange(run.DeckInfo.Select(d => d.Clone()));
		resp.CharInfo.Clear();
		resp.CharInfo.AddRange(run.CharInfo.Select(x => x.Clone()));
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeBattleEndPreview(string data, string uid)
	{
		EvilCastleRogueLikeBattleEndPreviewRequest req = Parse(data, EvilCastleRogueLikeBattleEndPreviewRequest.Parser);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(long.Parse(uid));
		if (run == null)
		{
			return Error();
		}
		return Ok(new EvilCastleRogueLikeBattleEndPreviewResponse
		{
			BattleResult = req.BattleResult,
			RogueLikeGoldPreview = req.BattleResult == 1 ? meta.BattleGold : 0,
			CrystalDamage = run.StateInfo.State == StCrystalBattle ? req.TotalDamage : 0
		});
	}

	// Saltar combate: solo en niveles ya superados; cuenta como victoria sin daño.
	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeBattleSkip(string data, string uid)
	{
		long u = long.Parse(uid);
		EvilCastleRogueLikeInfoDao p = Profile(u);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || run.StateInfo.State != StBattle || run.Level >= p.MaxTryLevel || meta.RoomType == RoomBoss)
		{
			return Error();
		}
		BattleEndRequest fake = new BattleEndRequest { BattleResult = 1 };
		BattleEndResponse tmp = new BattleEndResponse();
		OnRogueLikeBattleEnd(u, fake, tmp);
		(run, meta) = LoadRun(u);
		if (run == null)
		{
			return Error();
		}
		return Ok(new EvilCastleRogueLikeBattleSkipResponse
		{
			StateInfo = StateCopy(run),
			ChoiceInfo = run.ChoiceInfo?.Clone() ?? new EvilCastleRogueLikeChoiceInfo(),
			ClearFloor = ClearFloor(run),
			ClearRoomInfo = RoomCopy(run)
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeDeckSave(string data, string uid)
	{
		EvilCastleRogueLikeDeckSaveRequest req = Parse(data, EvilCastleRogueLikeDeckSaveRequest.Parser);
		long u = long.Parse(uid);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || req.DeckInfo.Count > PartyMax || req.DeckInfo.Select(d => d.CharInvenIndex).Distinct().Count() != req.DeckInfo.Count)
		{
			return Error();
		}
		foreach (DeckDBInfo d in req.DeckInfo)
		{
			CharDBInfo c = run.CharInfo.FirstOrDefault(x => x.InvenIndex == d.CharInvenIndex);
			if (c == null || c.Hp <= 0)
			{
				return Error();
			}
		}
		run.DeckInfo.Clear();
		run.DeckInfo.AddRange(req.DeckInfo.Select(d => d.Clone()));
		SaveRun(u, run, meta);
		EvilCastleRogueLikeDeckSaveResponse r = new EvilCastleRogueLikeDeckSaveResponse();
		r.DeckInfo.AddRange(run.DeckInfo.Select(d => d.Clone()));
		return Ok(r);
	}

	// Cambio de miembro en mitad del combate: cuesta memberChangeSP (se paga en combate, en el cliente).
	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeBattleCharChange(string data, string uid)
	{
		EvilCastleRogueLikeBattleCharChangeRequest req = Parse(data, EvilCastleRogueLikeBattleCharChangeRequest.Parser);
		long u = long.Parse(uid);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null)
		{
			return Error();
		}
		DeckDBInfo slot = run.DeckInfo.FirstOrDefault(d => d.CharInvenIndex == req.DeckOutCharIndex);
		CharDBInfo incoming = run.CharInfo.FirstOrDefault(c => c.InvenIndex == req.DeckInCharIndex);
		if (slot == null || incoming == null || incoming.Hp <= 0 || run.DeckInfo.Any(d => d.CharInvenIndex == req.DeckInCharIndex))
		{
			return Error();
		}
		slot.CharInvenIndex = req.DeckInCharIndex;
		SaveRun(u, run, meta);
		return Ok(new EvilCastleRogueLikeBattleCharChangeResponse());
	}

	// Revivir: todos los personajes caídos vuelven con toda la vida, a precio de curación por personaje.
	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeCharRevival(string data, string uid)
	{
		long u = long.Parse(uid);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null)
		{
			return Error();
		}
		List<CharDBInfo> dead = run.CharInfo.Where(c => c.Hp <= 0).ToList();
		int cost = dead.Count * Def.ShopHealPrice;
		if (dead.Count == 0 || run.RogueLikeGold < cost)
		{
			return Error();
		}
		run.RogueLikeGold -= cost;
		foreach (CharDBInfo c in dead)
		{
			c.Hp = MaxOf(meta, c);
		}
		SaveRun(u, run, meta);
		EvilCastleRogueLikeCharRevivalResponse r = new EvilCastleRogueLikeCharRevivalResponse();
		r.CharInfo.AddRange(run.CharInfo.Select(c => c.Clone()));
		return Ok(r);
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeCostumeUpgrade(string data, string uid)
	{
		EvilCastleRogueLikeCostumeUpgradeRequest req = Parse(data, EvilCastleRogueLikeCostumeUpgradeRequest.Parser);
		return UpgradeCostume(long.Parse(uid), req.InvenIndex, req.UpgradeCount, false, out CostumeDBInfo c, out int used)
			? Ok(new EvilCastleRogueLikeCostumeUpgradeResponse { CostumeInfo = c, UsedGold = used })
			: Error();
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeCostumeBurstUpgrade(string data, string uid)
	{
		EvilCastleRogueLikeCostumeBurstUpgradeRequest req = Parse(data, EvilCastleRogueLikeCostumeBurstUpgradeRequest.Parser);
		return UpgradeCostume(long.Parse(uid), req.InvenIndex, req.UpgradeCount, true, out CostumeDBInfo c, out int used)
			? Ok(new EvilCastleRogueLikeCostumeBurstUpgradeResponse { CostumeInfo = c, UsedGold = used })
			: Error();
	}

	private bool UpgradeCostume(long u, long invenIndex, int count, bool burst, out CostumeDBInfo result, out int used)
	{
		result = null;
		used = 0;
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		CostumeDBInfo c = run?.CostumeInfo.FirstOrDefault(x => x.InvenIndex == invenIndex);
		if (c == null || count <= 0)
		{
			return false;
		}
		int max = burst ? MaxBurst : (DesignCache.Get("CostumeTable", D.CostumeTable.Parser).FirstOrDefault(x => x.Id == c.Id)?.MaxLevel ?? 5);
		int current = burst ? c.BurstLevel : c.Level;
		if (current + count > max)
		{
			return false;
		}
		used = count * (burst ? Def.BurstUpgradePrice : Def.CostumeUpgradePrice);
		if (run.RogueLikeGold < used)
		{
			return false;
		}
		run.RogueLikeGold -= used;
		if (burst)
		{
			c.BurstLevel += count;
		}
		else
		{
			c.Level += count;
		}
		SaveRun(u, run, meta);
		result = c.Clone();
		return true;
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeRelicMix(string data, string uid)
	{
		EvilCastleRogueLikeRelicMixRequest req = Parse(data, EvilCastleRogueLikeRelicMixRequest.Parser);
		long u = long.Parse(uid);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || req.InvenIndex.Count != 2 || req.InvenIndex[0] == req.InvenIndex[1])
		{
			return Error();
		}
		RelicDBInfo a = run.RelicInfo.FirstOrDefault(x => x.InvenIndex == req.InvenIndex[0]);
		RelicDBInfo b = run.RelicInfo.FirstOrDefault(x => x.InvenIndex == req.InvenIndex[1]);
		if (a == null || b == null)
		{
			return Error();
		}
		D.RLRelicMixTable mix = DesignCache.Get("RLRelicMixTable", D.RLRelicMixTable.Parser).FirstOrDefault(x => (x.MixMaterialRelicId1 == a.Id && x.MixMaterialRelicId2 == b.Id) || (x.MixMaterialRelicId1 == b.Id && x.MixMaterialRelicId2 == a.Id));
		if (mix == null)
		{
			return Error();
		}
		run.RelicInfo.Remove(a);
		run.RelicInfo.Remove(b);
		RelicDBInfo res = AddRelic(run, meta, mix.MixResultRelicId);
		SaveRun(u, run, meta);
		EvilCastleRogueLikeRelicMixResponse r = new EvilCastleRogueLikeRelicMixResponse { ReRoll = run.ReRoll };
		if (res != null)
		{
			r.AddRelicInfo.Add(res);
		}
		r.RemoveRelicInfo.Add(a);
		r.RemoveRelicInfo.Add(b);
		r.DeckInfo.AddRange(run.DeckInfo.Select(d => d.Clone()));
		return Ok(r);
	}

	// ---------- tienda ----------

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeShopBuy(string data, string uid)
	{
		EvilCastleRogueLikeShopBuyRequest req = Parse(data, EvilCastleRogueLikeShopBuyRequest.Parser);
		long u = long.Parse(uid);
		EvilCastleRogueLikeInfoDao p = Profile(u);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || run.StateInfo.State != StShop)
		{
			return Error();
		}
		EvilCastleRogueLikeShopItemInfo item = run.ShopInfo.ItemInfo.FirstOrDefault(x => x.Type == req.Type && x.Id == req.Id && x.SoldOut == 0);
		if (item == null || run.RogueLikeGold < item.Price)
		{
			return Error();
		}
		EvilCastleRogueLikeShopBuyResponse r = new EvilCastleRogueLikeShopBuyResponse();
		switch (item.Type)
		{
		case ChCostume:
		{
			CharDBInfo ch = AddCostume(run, meta, p, item.Id, out CostumeDBInfo costume);
			if (ch == null)
			{
				return Error();
			}
			r.CharInfo.Add(ch.Clone());
			r.CostumeInfo = costume;
			break;
		}
		case ChRelic:
		{
			RelicDBInfo rel = AddRelic(run, meta, item.Id);
			if (rel == null)
			{
				return Error();
			}
			r.RelicInfo = rel;
			break;
		}
		case ChHeal:
			HealAll(run, meta, Convert.ToDouble(Def.ShopHealRate) / 100.0, true);
			r.CharInfo.AddRange(run.CharInfo.Select(c => c.Clone()));
			break;
		default:
			return Error();
		}
		run.RogueLikeGold -= item.Price;
		item.SoldOut = 1;
		SaveRun(u, run, meta);
		r.UsedGold = item.Price;
		r.ReRoll = run.ReRoll;
		r.DeckInfo.AddRange(run.DeckInfo.Select(d => d.Clone()));
		return Ok(r);
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeShopReRoll(string data, string uid)
	{
		long u = long.Parse(uid);
		EvilCastleRogueLikeInfoDao p = Profile(u);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || run.StateInfo.State != StShop)
		{
			return Error();
		}
		int price = run.ShopInfo.ReRollPrice;
		if (run.RogueLikeGold < price)
		{
			return Error();
		}
		run.RogueLikeGold -= price;
		meta.ShopRerolls++;
		run.ShopInfo = MakeShop(run, meta, p, Room(meta.RoomGroup, meta.RoomId)?.ShopTableId ?? 1);
		SaveRun(u, run, meta);
		return Ok(new EvilCastleRogueLikeShopReRollResponse { ShopInfo = run.ShopInfo.Clone(), UsedGold = price });
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeShopExit(string data, string uid)
	{
		long u = long.Parse(uid);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || run.StateInfo.State != StShop)
		{
			return Error();
		}
		ClearCurrentRoom(run, meta);
		SaveRun(u, run, meta);
		return Ok(new EvilCastleRogueLikeShopExitResponse
		{
			StateInfo = StateCopy(run),
			ClearFloor = ClearFloor(run),
			ClearRoomInfo = RoomCopy(run)
		});
	}

	// ---------- eventos ----------

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeEventSelect(string data, string uid)
	{
		EvilCastleRogueLikeEventSelectRequest req = Parse(data, EvilCastleRogueLikeEventSelectRequest.Parser);
		long u = long.Parse(uid);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || run.StateInfo.State != StEvent)
		{
			return Error();
		}
		D.RLEventTable ev = DesignCache.Get("RLEventTable", D.RLEventTable.Parser).FirstOrDefault(x => x.GroupId == run.EventInfo.GroupId && x.Id == run.EventInfo.Id);
		if (ev == null)
		{
			return Error();
		}
		EvilCastleRogueLikeEventReward reward = new EvilCastleRogueLikeEventReward();
		int result;
		// choiceId 0 = salir sin elegir (solo si el evento lo permite).
		if (req.ChoiceId == 0 || req.ChoiceId > ev.ChoiceType.Count)
		{
			if (ev.ExitChoiceSwitch != 1)
			{
				return Error();
			}
			result = 0;
		}
		else
		{
			int i = req.ChoiceId - 1;
			int rate = i < ev.EventSuccessRate.Count ? ev.EventSuccessRate[i] : 100;
			bool success = Random.Shared.Next(100) < rate;
			int effect = success ? (i < ev.Choice1EffectId.Count ? ev.Choice1EffectId[i] : 0) : (i < ev.Choice1FailEffectId.Count ? ev.Choice1FailEffectId[i] : 0);
			// Si un efecto pide oro y no alcanza, la opción no se puede elegir.
			D.RLEventEffectTypeTable e1 = Effect(effect);
			if (e1 != null && e1.EffectType == 3 && run.RogueLikeGold < e1.EffectValue1)
			{
				return Error();
			}
			ApplyEffect(run, meta, effect, reward);
			if (i < ev.Choice2EffectId.Count && ev.Choice2EffectId[i] != 0)
			{
				ApplyEffect(run, meta, ev.Choice2EffectId[i], reward);
			}
			result = success ? 1 : 2;
			meta.Events++;
		}
		if (run.StateInfo.State == StEvent)
		{
			ClearCurrentRoom(run, meta);
		}
		reward.RogueLikeGold = run.RogueLikeGold;
		reward.CharInfo.AddRange(run.CharInfo.Select(c => c.Clone()));
		SaveRun(u, run, meta);
		EvilCastleRogueLikeEventSelectResponse r = new EvilCastleRogueLikeEventSelectResponse
		{
			StateInfo = StateCopy(run),
			EventResult = result,
			ClearFloor = ClearFloor(run),
			EventRewardInfo = reward,
			ClearRoomInfo = RoomCopy(run),
			ReRoll = run.ReRoll
		};
		r.DeckInfo.AddRange(run.DeckInfo.Select(d => d.Clone()));
		return Ok(r);
	}

	private static D.RLEventEffectTypeTable Effect(int id)
	{
		return id == 0 ? null : DesignCache.Get("RLEventEffectTypeTable", D.RLEventEffectTypeTable.Parser).FirstOrDefault(x => x.Id == id);
	}

	// Tipos de efecto de RLEventEffectTypeTable (según sus textos):
	// 1 combate de dificultad mayor, 2 ganar oro, 3 pagar oro, 4 curar %, 5 perder vida %, 6 obtener reliquia,
	// 7 reliquia aleatoria, 8 elegir reliquia, 9 cambiar una reliquia propia por otra, 10 convertir una reliquia
	// en una SR, 11 elegir y vender/perder una reliquia, 12 perder una reliquia al azar.
	private void ApplyEffect(EvilCastleRogueLikeInfoResponse run, RunMeta meta, int effectId, EvilCastleRogueLikeEventReward reward)
	{
		D.RLEventEffectTypeTable e = Effect(effectId);
		if (e == null)
		{
			return;
		}
		int v1 = (int)e.EffectValue1;
		int v2 = (int)e.EffectValue2;
		switch (e.EffectType)
		{
		case 1:
		{
			// Combate: el nivel sube un v1 % sobre el nivel de evento del piso.
			int lvl = (int)Math.Round(run.BattleLevel * (1 + v1 / 100.0));
			int g = CurrentRoom(run)?.GroupId ?? 51;
			int maxId = Rooms.Where(x => x.GroupId == g).Select(x => x.Id).DefaultIfEmpty(1).Max();
			run.BattleLevel = Math.Clamp(lvl, 1, maxId);
			D.RLRoomTable rt = Room(g, run.BattleLevel);
			run.StateInfo.State = StBattle;
			meta.RoomType = RoomEvent;
			meta.RoomGroup = g;
			meta.RoomId = run.BattleLevel;
			meta.BattleGold = rt?.BattleRewardPoint ?? 0;
			meta.BattleRecovery = Convert.ToDouble(rt?.BattleRecoveryRate ?? 0);
			reward.BattleLevel = run.BattleLevel;
			break;
		}
		case 2:
		{
			int gold = Random.Shared.Next(Math.Min(v1, v2), Math.Max(v1, v2) + 1);
			run.RogueLikeGold += gold;
			meta.GoldEarned += gold;
			break;
		}
		case 3:
			run.RogueLikeGold = Math.Max(0, run.RogueLikeGold - v1);
			break;
		case 4:
			HealAll(run, meta, v1 / 100.0, true);
			reward.HealRate = v1;
			break;
		case 5:
			DamageAll(run, meta, v1 / 100.0);
			reward.HealRate = -v1;
			break;
		case 6:
		{
			RelicDBInfo r = AddRelic(run, meta, v1);
			if (r != null)
			{
				reward.AddRelicInfo.Add(r);
			}
			break;
		}
		case 7:
		{
			List<int> opts = RelicOptions(run, v1, 1);
			if (opts.Count > 0)
			{
				reward.AddRelicInfo.Add(AddRelic(run, meta, opts[0]));
			}
			break;
		}
		case 8:
			run.StateInfo.State = StChoiceRelic;
			run.ChoiceInfo = new EvilCastleRogueLikeChoiceInfo { Type = ChRelic };
			run.ChoiceInfo.Id.AddRange(RelicOptions(run, v1, ChoiceOptions));
			meta.PendingChoices = 1;
			reward.ChoiceInfo = run.ChoiceInfo.Clone();
			break;
		case 9:
			if (run.RelicInfo.Count > 0)
			{
				run.StateInfo.State = StSelectChangeRelic;
				meta.PendingEffect = 9;
				meta.PendingEffectValue = v1;
			}
			break;
		case 10:
			if (run.RelicInfo.Count > 0)
			{
				RelicDBInfo old = Pick(run.RelicInfo.ToList());
				List<D.RLRelicTable> sr = Relics.Where(x => x.RelicType == 0 && x.Grade == 2 && run.RelicInfo.All(r => r.Id != x.Id)).ToList();
				if (sr.Count > 0)
				{
					run.RelicInfo.Remove(old);
					reward.RemoveRelicInfo.Add(old);
					reward.AddRelicInfo.Add(AddRelic(run, meta, Pick(sr).Id));
				}
			}
			break;
		case 11:
			if (run.RelicInfo.Count > 0)
			{
				run.StateInfo.State = StSelectRemoveRelic;
				meta.PendingEffect = 11;
				// v1 != 0 indica venta (se cobra la mitad del precio de la reliquia).
				meta.PendingEffectValue = effectId;
			}
			break;
		case 12:
			if (run.RelicInfo.Count > 0)
			{
				RelicDBInfo lost = Pick(run.RelicInfo.ToList());
				run.RelicInfo.Remove(lost);
				reward.RemoveRelicInfo.Add(lost);
			}
			break;
		}
	}

	// Elegir la reliquia propia para un efecto pendiente (cambiar, vender o perder).
	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeEventChoice(string data, string uid)
	{
		EvilCastleRogueLikeEventChoiceRequest req = Parse(data, EvilCastleRogueLikeEventChoiceRequest.Parser);
		long u = long.Parse(uid);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || (run.StateInfo.State != StSelectChangeRelic && run.StateInfo.State != StSelectRemoveRelic))
		{
			return Error();
		}
		RelicDBInfo chosen = run.RelicInfo.FirstOrDefault(x => x.InvenIndex == req.Id) ?? run.RelicInfo.FirstOrDefault(x => x.Id == req.Id);
		if (chosen == null)
		{
			return Error();
		}
		EvilCastleRogueLikeEventReward reward = new EvilCastleRogueLikeEventReward();
		run.RelicInfo.Remove(chosen);
		reward.RemoveRelicInfo.Add(chosen);
		if (run.StateInfo.State == StSelectChangeRelic)
		{
			RelicDBInfo add = AddRelic(run, meta, meta.PendingEffectValue);
			if (add != null)
			{
				reward.AddRelicInfo.Add(add);
			}
		}
		else
		{
			D.RLEventEffectTypeTable e = Effect(meta.PendingEffectValue);
			bool sell = e != null && IsSellEffect(e.EventEffectNameTextId);
			if (sell)
			{
				int gold = (int)Math.Round((Relic(chosen.Id)?.RelicPrice ?? 0) * Convert.ToDouble(Def.ShopDiscountRate));
				run.RogueLikeGold += gold;
				meta.GoldEarned += gold;
			}
		}
		meta.PendingEffect = 0;
		meta.PendingEffectValue = 0;
		ClearCurrentRoom(run, meta);
		reward.RogueLikeGold = run.RogueLikeGold;
		SaveRun(u, run, meta);
		EvilCastleRogueLikeEventChoiceResponse r = new EvilCastleRogueLikeEventChoiceResponse
		{
			StateInfo = StateCopy(run),
			EventResult = 1,
			ClearFloor = ClearFloor(run),
			EventRewardInfo = reward,
			ClearRoomInfo = RoomCopy(run),
			ReRoll = run.ReRoll
		};
		r.DeckInfo.AddRange(run.DeckInfo.Select(d => d.Clone()));
		return Ok(r);
	}

	// "Elegir y vender" frente a "elegir y perder": lo dice el texto del efecto (en inglés).
	private static bool IsSellEffect(int textId)
	{
		foreach (string lang in new[] { "en-US", "en" })
		{
			try
			{
				string t = NameTextManager.GetText(textId, lang);
				if (!string.IsNullOrEmpty(t) && !t.StartsWith("#"))
				{
					return t.Contains("sell", StringComparison.OrdinalIgnoreCase);
				}
			}
			catch
			{
			}
		}
		return false;
	}

	// Cambia el evento de la sala actual (lo usa el cliente al reintentar/editar un evento disponible).
	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeEditEvent(string data, string uid)
	{
		EvilCastleRogueLikeEditEventRequest req = Parse(data, EvilCastleRogueLikeEditEventRequest.Parser);
		long u = long.Parse(uid);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null || run.StateInfo.State != StEvent || !DesignCache.Get("RLEventTable", D.RLEventTable.Parser).Any(x => x.GroupId == req.GroupId && x.Id == req.Id))
		{
			return Error();
		}
		run.EventInfo = new EvilCastleRogueLikeEventInfo { GroupId = req.GroupId, Id = req.Id };
		SaveRun(u, run, meta);
		return Ok(new EvilCastleRogueLikeEditEventResponse());
	}

	// ---------- fin, crecimiento, batalla rápida, ranking ----------

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeGiveUpInfo(string data, string uid)
	{
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(long.Parse(uid));
		if (run == null)
		{
			return Ok(new EvilCastleRogueLikeGiveUpInfoResponse());
		}
		EvilCastleRogueLikeScoreInfo s = Score(run, meta);
		double bonus = Convert.ToDouble(LevelRow(run.Level)?.ScoreBonusRate ?? 1);
		double obs = s.ScoreItemInfo.Sum(x => (long)x.Score) * bonus * Convert.ToDouble(Def.ObsidianChangeRate) * (1 - Convert.ToDouble(Def.GiveUpPenalty));
		return Ok(new EvilCastleRogueLikeGiveUpInfoResponse { Obsidian = (int)Math.Round(obs) });
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeGiveUp(string data, string uid)
	{
		long u = long.Parse(uid);
		(EvilCastleRogueLikeInfoResponse run, RunMeta meta) = LoadRun(u);
		if (run == null)
		{
			return Error();
		}
		return Ok(new EvilCastleRogueLikeGiveUpResponse { ScoreInfo = FinishRun(u, run, meta, false, true) });
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeGrowth(string data, string uid)
	{
		EvilCastleRogueLikeGrowthRequest req = Parse(data, EvilCastleRogueLikeGrowthRequest.Parser);
		long u = long.Parse(uid);
		EvilCastleRogueLikeInfoDao p = Profile(u);
		int type = req.GrowthInfo?.Type ?? 0;
		Dictionary<int, int> g = Growth(p);
		int current = g.GetValueOrDefault(type);
		int target = req.GrowthInfo?.Level ?? current + 1;
		List<D.RLGrowthTable> rows = DesignCache.Get("RLGrowthTable", D.RLGrowthTable.Parser).Where(x => x.GroupId == type).OrderBy(x => x.Id).ToList();
		if (rows.Count == 0 || target != current + 1 || target > rows.Count)
		{
			return Error();
		}
		D.RLGrowthTable row = rows[target - 1];
		if (p.Obsidian < row.PriceCount)
		{
			return Error();
		}
		p.Obsidian -= row.PriceCount;
		g[type] = target;
		p.Growth = JsonConvert.SerializeObject(g);
		SaveProfile(p);
		return Ok(new EvilCastleRogueLikeGrowthResponse { Level = target, Obsidian = p.Obsidian });
	}

	// Batalla rápida: en niveles ya superados, gasta 1 punto por repetición y da la puntuación fija del nivel.
	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeQuickBattle(string data, string uid)
	{
		EvilCastleRogueLikeQuickBattleRequest req = Parse(data, EvilCastleRogueLikeQuickBattleRequest.Parser);
		long u = long.Parse(uid);
		EvilCastleRogueLikeInfoDao p = Profile(u);
		RefillAp(u, p);
		D.RLLevelTable lv = LevelRow(req.Level);
		int times = Math.Max(1, req.ClearCount);
		UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == u);
		if (lv == null || req.Level >= p.MaxTryLevel || user == null || user.RogueLikeAp < times)
		{
			return Error();
		}
		user.RogueLikeAp -= times;
		_db.Updateable(user).UpdateColumns(x => new { x.RogueLikeAp }).ExecuteCommand();
		int total = (int)Math.Round(lv.QuickBattleScore * times * Convert.ToDouble(lv.ScoreBonusRate));
		int obs = (int)Math.Round(total * Convert.ToDouble(Def.ObsidianChangeRate));
		p.Obsidian += obs;
		p.TotalScore = (p.TotalScore ?? 0) + total;
		SaveProfile(p);
		EvilCastleRogueLikeScoreInfo s = new EvilCastleRogueLikeScoreInfo
		{
			TotalScore = total,
			Obsidian = p.Obsidian,
			AllUserTotalScore = AllUserScore(),
			MaxTryLevel = p.MaxTryLevel,
			MaxRewardLevel = p.MaxRewardLevel
		};
		s.ScoreItemInfo.Add(new EvilCastleRogueLikeScoreItem { Id = 9999, Count = times, Score = total });
		return Ok(new EvilCastleRogueLikeQuickBattleResponse { ScoreInfo = s });
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeRankInfo(string data, string uid)
	{
		long u = long.Parse(uid);
		List<EvilCastleRogueLikeInfoDao> all = _db.Queryable<EvilCastleRogueLikeInfoDao>().ToList().Where(x => (x.BestScore ?? 0) > 0).OrderByDescending(x => x.BestScore).ThenBy(x => x.Uid).ToList();
		EvilCastleRogueLikeRankInfoResponse r = new EvilCastleRogueLikeRankInfoResponse();
		for (int i = 0; i < all.Count; i++)
		{
			EvilCastleRogueLikeRankUserInfo info = RankUser(all[i].Uid, i + 1, all[i].BestScore ?? 0, all[i].CrystalDamage ?? 0);
			r.UserRankInfo.Add(info);
			if (all[i].Uid == u)
			{
				r.MyRankInfo = info.Clone();
			}
		}
		if (r.MyRankInfo == null)
		{
			r.MyRankInfo = RankUser(u, 0, 0, 0);
		}
		return Ok(r);
	}

	private EvilCastleRogueLikeRankUserInfo RankUser(long uid, int rank, int score, long crystal)
	{
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid);
		return new EvilCastleRogueLikeRankUserInfo
		{
			OwnerIndex = uid,
			UserId = u?.UserId ?? "",
			UserExp = (int)(u?.Exp ?? 0),
			PortraitCostumeId = u?.PortraitCostumeId ?? 0,
			Rank = rank,
			Score = score,
			CrystalDamage = crystal,
			GuildBaseInfo = new GuildBaseDBInfo()
		};
	}

	// Recompensas de temporada: cada hito de puntuación total de todos los jugadores (RLRewardTable) se cobra una vez.
	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRogueLikeSeasonReward(string data, string uid)
	{
		long u = long.Parse(uid);
		EvilCastleRogueLikeInfoDao p = Profile(u);
		long all = AllUserScore();
		int claimed = p.RewardClaim ?? 0;
		List<D.RLRewardTable> rows = DesignCache.Get("RLRewardTable", D.RLRewardTable.Parser).Where(x => x.Id > claimed && x.Score <= all).OrderBy(x => x.Id).ToList();
		if (rows.Count == 0)
		{
			return Error();
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		foreach (D.RLRewardTable row in rows)
		{
			for (int i = 0; i < row.RewardType.Count; i++)
			{
				Grant(u, row.RewardType[i], row.RewardId[i], row.RewardCount[i], bundle);
			}
			claimed = row.Id;
		}
		p.RewardClaim = claimed;
		p.IsSeasonReward = 1;
		SaveProfile(p);
		int rank = _db.Queryable<EvilCastleRogueLikeInfoDao>().ToList().Count(x => (x.BestScore ?? 0) > (p.BestScore ?? 0)) + 1;
		return Ok(new EvilCastleRogueLikeSeasonRewardResponse { Rank = rank, RewardInfoBundle = bundle });
	}

	// ======================================================================
	// castillo clásico (modo 7)
	// ======================================================================

	private EvilCastleInfoDao Stage(long uid, int stageIndex)
	{
		return _db.Queryable<EvilCastleInfoDao>().First(x => x.Uid == uid && x.StageIndex == stageIndex);
	}

	private static D.EvilCastleTable StageRow(int stageIndex)
	{
		return DesignCache.Get("EvilCastleTable", D.EvilCastleTable.Parser).FirstOrDefault(x => x.Id == stageIndex);
	}

	// Puesto en la etapa entre todas las cuentas del servidor (mayor puntuación primero).
	private int StageRank(long uid, int stageIndex)
	{
		List<EvilCastleInfoDao> rows = _db.Queryable<EvilCastleInfoDao>().Where(x => x.StageIndex == stageIndex && x.Point > 0).ToList().OrderByDescending(x => x.Point).ThenBy(x => x.StageClearTime).ToList();
		int i = rows.FindIndex(x => x.Uid == uid);
		return i < 0 ? 0 : i + 1;
	}

	private (int rank, int total) TotalRank(long uid)
	{
		var totals = _db.Queryable<EvilCastleInfoDao>().ToList().GroupBy(x => x.Uid).Select(g => new { Uid = g.Key, Total = g.Where(x => x.StageIndex > 0).Sum(x => x.Point) }).Where(x => x.Total > 0).OrderByDescending(x => x.Total).ToList();
		int i = totals.FindIndex(x => x.Uid == uid);
		return (i < 0 ? 0 : i + 1, i < 0 ? 0 : totals[i].Total);
	}

	// Puntos: base + daño (proporcional hasta damageMaxLimit) + supervivencia + bonificación por victoria, con tope LimitPoint.
	private static int StagePoint(D.EvilCastleTable stage, BattleEndRequest req)
	{
		D.EvilCastleTimeAttackTable ta = DesignCache.Get("EvilCastleTimeAttackTable", D.EvilCastleTimeAttackTable.Parser).FirstOrDefault(x => x.Id == stage.TimeAttackId) ?? DesignCache.Get("EvilCastleTimeAttackTable", D.EvilCastleTimeAttackTable.Parser).FirstOrDefault();
		if (ta == null)
		{
			return 0;
		}
		double point = ta.DefaultPoint + ta.BattleDefaultPoint;
		if (ta.DamageMaxLimit > 0)
		{
			point += Math.Min(1.0, (double)req.TotalDamage / ta.DamageMaxLimit) * ta.DamageAddPoint;
		}
		int alive = req.CharInfo.Count(c => c.Hp > 0);
		if (req.CharInfo.Count > 0)
		{
			point += (double)alive / req.CharInfo.Count * ta.SurvivalAddPoint;
		}
		if (req.BattleResult == 1)
		{
			point += ta.TurnAddPoint;
		}
		if (ta.LimitPoint > 0)
		{
			point = Math.Min(point, ta.LimitPoint);
		}
		return (int)Math.Round(point);
	}

	public void OnEvilCastleBattleEnd(long uid, BattleEnterRequest enter, BattleEndRequest req, BattleEndResponse resp)
	{
		int stageIndex = enter?.GroupId ?? 0;
		D.EvilCastleTable stage = StageRow(stageIndex) ?? DesignCache.Get("EvilCastleTable", D.EvilCastleTable.Parser).FirstOrDefault(x => x.MonsterId.Contains(enter?.MonsterId ?? -1) || x.BossId == (enter?.MonsterId ?? -1));
		if (stage == null)
		{
			return;
		}
		stageIndex = stage.Id;
		int point = StagePoint(stage, req);
		EvilCastleInfoDao row = Stage(uid, stageIndex);
		if (row == null)
		{
			row = new EvilCastleInfoDao { Uid = uid, StageIndex = stageIndex, Season = 1, RegularSeason = 1 };
			row.Index = _db.Insertable(row).ExecuteReturnBigIdentity();
		}
		row.Retry += 1;
		if (point > row.Point)
		{
			row.Point = point;
			row.BestDate = Now;
			row.StageClearTime = (int)(Now / 1000);
		}
		row.SeasonHighestPoint = Math.Max(row.SeasonHighestPoint, point);
		_db.Updateable(row).ExecuteCommand();
		(int trank, int total) = TotalRank(uid);
		row.Rank = StageRank(uid, stageIndex);
		_db.Updateable(row).UpdateColumns(x => new { x.Rank }).ExecuteCommand();
		foreach (EvilCastleInfoDao r in _db.Queryable<EvilCastleInfoDao>().Where(x => x.Uid == uid).ToList())
		{
			r.TotalRank = trank;
			r.TotalPoint = total;
			_db.Updateable(r).UpdateColumns(x => new { x.TotalRank, x.TotalPoint }).ExecuteCommand();
		}
		resp.EvilCastleInfo = ToDb(row);
		resp.EvilCastleTotalInfo = new EvilCastleTotalDBInfo { Rank = trank, Point = total, IsRewarded = row.TotalIsRewarded == 1 };
		resp.Rank = row.Rank;
		RefreshDaily(uid, total);
	}

	private static EvilCastleDBInfo ToDb(EvilCastleInfoDao r)
	{
		return new EvilCastleDBInfo
		{
			Rank = r.Rank,
			StageIndex = r.StageIndex,
			Retry = r.Retry,
			Point = r.Point,
			SeasonHighestPoint = r.SeasonHighestPoint,
			IsRewarded = r.IsRewarded == 1,
			StageClearTime = r.StageClearTime
		};
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleInfo(string data, string uid)
	{
		long u = long.Parse(uid);
		EvilCastleInfoResponse r = new EvilCastleInfoResponse { Season = 1, RegularSeason = 1 };
		(int trank, int total) = TotalRank(u);
		foreach (EvilCastleInfoDao row in _db.Queryable<EvilCastleInfoDao>().Where(x => x.Uid == u && x.StageIndex > 0).ToList())
		{
			row.Rank = StageRank(u, row.StageIndex);
			r.EvilCastleInfo.Add(ToDb(row));
			r.Season = row.Season <= 0 ? 1 : row.Season;
			r.RegularSeason = row.RegularSeason <= 0 ? 1 : row.RegularSeason;
		}
		r.EvilCastleTotalInfo = new EvilCastleTotalDBInfo { Rank = trank, Point = total };
		return Ok(r);
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastlePing(string data, string uid)
	{
		EvilCastlePingRequest req = Parse(data, EvilCastlePingRequest.Parser);
		return Ok(new EvilCastlePingResponse { Point = Stage(long.Parse(uid), req.StageIndex)?.Point ?? 0 });
	}

	// Abandonar una etapa en curso: cuenta el intento sin puntos.
	[BatchEndpoint(null)]
	public GameActionResult EvilCastleGiveUp(string data, string uid)
	{
		return Ok(new EvilCastleGiveUpResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleStageClearReward(string data, string uid)
	{
		EvilCastleStageClearRewardRequest req = Parse(data, EvilCastleStageClearRewardRequest.Parser);
		long u = long.Parse(uid);
		EvilCastleInfoDao row = Stage(u, req.StageIndex);
		D.EvilCastleTable stage = StageRow(req.StageIndex);
		if (row == null || stage == null || row.Point <= 0 || (row.ClearRewarded ?? 0) == 1)
		{
			return Error();
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		for (int i = 0; i < stage.RewardType.Count; i++)
		{
			Grant(u, stage.RewardType[i], stage.RewardId[i], stage.RewardCount[i], bundle);
		}
		row.ClearRewarded = 1;
		_db.Updateable(row).UpdateColumns(x => new { x.ClearRewarded }).ExecuteCommand();
		EvilCastleStageClearRewardResponse r = new EvilCastleStageClearRewardResponse();
		r.ItemInfo.AddRange(bundle.ItemInfo);
		r.CharInfo.AddRange(bundle.CharInfo);
		r.EquipInfo.AddRange(bundle.EquipInfo);
		r.CostumeInfo.AddRange(bundle.CostumeInfo);
		return Ok(r);
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRankingInfo(string data, string uid)
	{
		EvilCastleRankingInfoRequest req = Parse(data, EvilCastleRankingInfoRequest.Parser);
		long u = long.Parse(uid);
		EvilCastleRankingInfoResponse r = new EvilCastleRankingInfoResponse();
		if (req.StageIndex > 0)
		{
			List<EvilCastleInfoDao> rows = _db.Queryable<EvilCastleInfoDao>().Where(x => x.StageIndex == req.StageIndex && x.Point > 0).ToList().OrderByDescending(x => x.Point).ThenBy(x => x.StageClearTime).ToList();
			for (int i = 0; i < rows.Count; i++)
			{
				EvilCastleRankUserInfo info = EcRankUser(rows[i].Uid, i + 1, rows[i].Point, rows[i].BestDate ?? 0);
				r.UserRankingInfo.Add(info);
				if (rows[i].Uid == u)
				{
					r.MyRankingInfo = info.Clone();
				}
			}
		}
		else
		{
			var totals = _db.Queryable<EvilCastleInfoDao>().ToList().GroupBy(x => x.Uid).Select(g => new { Uid = g.Key, Total = g.Where(x => x.StageIndex > 0).Sum(x => x.Point) }).Where(x => x.Total > 0).OrderByDescending(x => x.Total).ToList();
			for (int i = 0; i < totals.Count; i++)
			{
				EvilCastleRankUserInfo info = EcRankUser(totals[i].Uid, i + 1, totals[i].Total, 0);
				r.UserRankingInfo.Add(info);
				if (totals[i].Uid == u)
				{
					r.MyRankingInfo = info.Clone();
				}
			}
		}
		if (r.MyRankingInfo == null)
		{
			r.MyRankingInfo = EcRankUser(u, 0, 0, 0);
		}
		return Ok(r);
	}

	private EvilCastleRankUserInfo EcRankUser(long uid, int rank, int point, long date)
	{
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid);
		return new EvilCastleRankUserInfo
		{
			OwnerIndex = uid,
			UserId = u?.UserId ?? "",
			UserExp = (int)(u?.Exp ?? 0),
			PortraitCostumeId = u?.PortraitCostumeId ?? 0,
			Rank = rank,
			Point = point,
			Date = date,
			GuildBaseInfo = new GuildBaseDBInfo()
		};
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleStageRankingInfo(string data, string uid)
	{
		EvilCastleStageRankingInfoRequest req = Parse(data, EvilCastleStageRankingInfoRequest.Parser);
		long u = long.Parse(uid);
		(int trank, int total) = TotalRank(u);
		return Ok(new EvilCastleStageRankingInfoResponse
		{
			Rank = StageRank(u, req.StageIndex),
			Point = Stage(u, req.StageIndex)?.Point ?? 0,
			TotalRank = trank,
			TotalPoint = total
		});
	}

	// ---------- recompensa diaria por puntuación total ----------

	private void RefreshDaily(long uid, int total)
	{
		EvilCastleDailyRewardStateDao s = _db.Queryable<EvilCastleDailyRewardStateDao>().First(x => x.Uid == uid);
		int min = DesignCache.Get("EvilCastleDailyRewardTable", D.EvilCastleDailyRewardTable.Parser).Select(x => x.Score).DefaultIfEmpty(int.MaxValue).Min();
		bool obtainable = total >= min && (s == null || s.LastRewardDate < Today);
		if (s == null)
		{
			_db.Insertable(new EvilCastleDailyRewardStateDao { Uid = uid, IsObtainableDailyReward = obtainable ? 1 : 0 }).ExecuteCommand();
		}
		else
		{
			s.IsObtainableDailyReward = obtainable ? 1 : 0;
			_db.Updateable(s).UpdateColumns(x => new { x.IsObtainableDailyReward }).ExecuteCommand();
		}
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleDailyRewardState(string data, string uid)
	{
		long u = long.Parse(uid);
		RefreshDaily(u, TotalRank(u).total);
		EvilCastleDailyRewardStateDao s = _db.Queryable<EvilCastleDailyRewardStateDao>().First(x => x.Uid == u);
		return Ok(new EvilCastleDailyRewardStateResponse { IsObtainableDailyReward = s?.IsObtainableDailyReward == 1 });
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleDailyReward(string data, string uid)
	{
		long u = long.Parse(uid);
		int total = TotalRank(u).total;
		RefreshDaily(u, total);
		EvilCastleDailyRewardStateDao s = _db.Queryable<EvilCastleDailyRewardStateDao>().First(x => x.Uid == u);
		if (s == null || s.IsObtainableDailyReward != 1)
		{
			return Error();
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		foreach (D.EvilCastleDailyRewardTable row in DesignCache.Get("EvilCastleDailyRewardTable", D.EvilCastleDailyRewardTable.Parser).Where(x => x.Score <= total))
		{
			Grant(u, row.RewardType, row.RewardId, row.RewardCount, bundle);
		}
		s.IsObtainableDailyReward = 0;
		s.LastRewardDate = Now;
		_db.Updateable(s).ExecuteCommand();
		return Ok(new EvilCastleDailyRewardResponse { RewardInfoBundle = bundle });
	}

	// ======================================================================
	// torres (modos 16/19/20)
	// ======================================================================

	public void OnTowerBattleEnd(long uid, BattleEnterRequest enter, BattleEndRequest req, BattleEndResponse resp)
	{
		if (enter == null || req.BattleResult != 1)
		{
			return;
		}
		int mode = enter.BattleMode;
		IEnumerable<(int id, int deck)> floors = mode switch
		{
			ModeGreed => DesignCache.Get("EvilCastleGreedTowerTable", D.EvilCastleGreedTowerTable.Parser).Select(x => (x.Id, x.BattleDeckId)),
			ModeRage => DesignCache.Get("EvilCastleRageTowerTable", D.EvilCastleRageTowerTable.Parser).Select(x => (x.Id, x.BattleDeckId)),
			ModeEnvy => DesignCache.Get("EvilCastleEnvyTowerTable", D.EvilCastleEnvyTowerTable.Parser).Select(x => (x.Id, x.BattleDeckId)),
			_ => Enumerable.Empty<(int, int)>()
		};
		(int id, int deck) floor = floors.FirstOrDefault(x => x.deck == enter.BattleDeck);
		if (floor.id == 0)
		{
			return;
		}
		EvilCastleTowerInfoDao row = _db.Queryable<EvilCastleTowerInfoDao>().First(x => x.Uid == uid && x.BattleMode == mode);
		List<int> challenges = row == null || string.IsNullOrEmpty(row.BattleChallengeIndex) ? new List<int>() : (JsonConvert.DeserializeObject<List<int>>(row.BattleChallengeIndex) ?? new List<int>());
		foreach (int a in req.AchieveIndex)
		{
			if (!challenges.Contains(a))
			{
				challenges.Add(a);
			}
		}
		if (row == null)
		{
			row = new EvilCastleTowerInfoDao { Uid = uid, BattleMode = mode, TowerId = floor.id, BattleChallengeIndex = JsonConvert.SerializeObject(challenges) };
			_db.Insertable(row).ExecuteCommand();
		}
		else
		{
			row.TowerId = Math.Max(row.TowerId, floor.id);
			row.BattleChallengeIndex = JsonConvert.SerializeObject(challenges);
			_db.Updateable(row).ExecuteCommand();
		}
		EvilCastleTowerDBInfo info = new EvilCastleTowerDBInfo { Id = row.TowerId, BattleMode = mode };
		info.BattleChallengeIndex.AddRange(challenges);
		resp.EvilCastleTowerInfo = info;
	}
}
