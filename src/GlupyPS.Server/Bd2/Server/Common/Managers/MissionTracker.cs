using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bd2.Server.DAO.Game;
using Google.Protobuf;
using Newtonsoft.Json;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

// El juego solo cuenta por su cuenta lo que ocurre en pantalla (abrir ventanas) y lo manda con MissionUpdate; el
// resto lo cuenta el servidor a partir de las acciones que recibe. El día empieza a las 00:00 UTC, como ResetTimes. Las diarias (GroupType 0) se reinician cada día y las
// semanales (GroupType 1) cada lunes; al reiniciar se borran su progreso y sus cobros.
public static class MissionTracker
{
	// Acción del juego -> tipo de condición (Define_MissionConditionType).
	private static readonly Dictionary<string, int[]> ByAction = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase)
	{
		["FieldObjectReward"] = new[] { 3 },
		["FieldObjectResearch"] = new[] { 3 },
		["WaypointUse"] = new[] { 4 },
		["CharGrowth"] = new[] { 13 },
		["CharLevelUp"] = new[] { 13 },
		["EquipUpgrade"] = new[] { 14 },
		["EquipSequenceUpgrade"] = new[] { 14 },
		["EquipSmelting"] = new[] { 21, 217 },
		["EquipSequenceSmelting"] = new[] { 21, 217 },
		["HuntDispatch"] = new[] { 23 },
		["HuntDispatchStart"] = new[] { 23 },
		["HuntDispatchMulti"] = new[] { 23 },
		["TalentSkillUpgrade"] = new[] { 29 },
		["CafeteriaCumulativeReward"] = new[] { 33 },
		["TotalWarBattleStart"] = new[] { 280 },
		["FishingBiteEnd"] = new[] { 341 },
		["SquareReward"] = new[] { 344 },
		["DatingEpisodeClear"] = new[] { 40 },
	};

	// Habilidades de talento con petición propia -> subtipo (Define_TalentSkillType).
	private static readonly Dictionary<string, int> TalentByAction = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
	{
		["Cooking"] = 7,
		["Alchemy"] = 8,
		["EquipMaking"] = 9,
	};

	// Define_BattleModeType: combates del mapa de la historia (misión, monstruos, cofres con combate y eventos del pack).
	private static readonly HashSet<int> PackModes = new HashSet<int> { 0, 1, 2, 3, 17 };
	private const int HuntingMode = 5;

	private static readonly object Gate = new object();

	public static string PeriodKey(int groupType, DateTime now)
	{
		if (groupType == 0) return now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
		DateTime monday = now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7));
		return "w" + monday.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
	}

	private static List<D.MissionTable> Missions() =>
		TableReward.T("MissionTable", D.MissionTable.Parser).Where(x => x.GroupType == 0 || x.GroupType == 1).ToList();

	private static UserMiscStateDao Misc(ISqlSugarClient db, long uid)
	{
		UserMiscStateDao s = db.Queryable<UserMiscStateDao>().First(x => x.Uid == uid);
		if (s == null)
		{
			s = new UserMiscStateDao { Uid = uid, ClaimedKeysJson = "[]" };
			s.Index = db.Insertable(s).ExecuteReturnIdentity();
		}
		return s;
	}

	private static HashSet<string> Keys(UserMiscStateDao s)
	{
		try { return JsonConvert.DeserializeObject<HashSet<string>>(s.ClaimedKeysJson ?? "[]") ?? new HashSet<string>(); }
		catch { return new HashSet<string>(); }
	}

	// Reinicia las misiones diarias/semanales si cambió el día o la semana.
	public static void Reset(ISqlSugarClient db, long uid)
	{
		lock (Gate)
		{
			UserMiscStateDao s = Misc(db, uid);
			HashSet<string> keys = Keys(s);
			bool changed = false;
			HashSet<int> groups = Missions().Select(x => x.GroupId).ToHashSet();
			foreach (int gt in new[] { 0, 1 })
			{
				string marker = $"mperiod:{gt}:{PeriodKey(gt, DateTime.UtcNow)}";
				if (keys.Contains(marker)) continue;
				keys.RemoveWhere(k => k.StartsWith($"mperiod:{gt}:") || k.StartsWith($"mission:{gt}:") || k.StartsWith($"msection:{gt}:") || (gt == 0 && k.StartsWith("mconnect:")));
				keys.Add(marker);
				HashSet<int> gtGroups = Missions().Where(x => x.GroupType == gt).Select(x => x.GroupId).ToHashSet();
				db.Deleteable<MissionProgressDao>().Where(x => x.Uid == uid && x.GroupType == gt).ExecuteCommand();
				db.Deleteable<MissionInfoDao>().Where(x => x.Uid == uid && gtGroups.Contains(x.GroupId)).ExecuteCommand();
				changed = true;
			}
			if (changed)
			{
				s.ClaimedKeysJson = JsonConvert.SerializeObject(keys);
				db.Updateable(s).UpdateColumns(x => new { x.ClaimedKeysJson }).ExecuteCommand();
			}
		}
	}

	public static void Add(ISqlSugarClient db, long uid, int condition, int amount = 1, int subType = 0, int groupId = 0)
	{
		if (amount <= 0) return;
		Reset(db, uid);
		lock (Gate)
		{
			foreach (D.MissionTable m in Missions().Where(x => x.ConditionType == condition && (x.ConditionSubType == 0 || x.ConditionSubType == subType) && (groupId == 0 || x.GroupId == groupId)))
			{
				MissionProgressDao row = db.Queryable<MissionProgressDao>().First(x => x.Uid == uid && x.GroupId == m.GroupId && x.MissionId == m.Id);
				if (row == null)
				{
					int v = Math.Min(amount, m.ConditionValue);
					db.Insertable(new MissionProgressDao { Uid = uid, GroupType = m.GroupType, GroupId = m.GroupId, MissionId = m.Id, Value = v, IsComplete = v >= m.ConditionValue }).ExecuteCommand();
				}
				else if (row.Value < m.ConditionValue)
				{
					row.Value = Math.Min(row.Value + amount, m.ConditionValue);
					row.IsComplete = row.Value >= m.ConditionValue;
					db.Updateable(row).UpdateColumns(x => new { x.Value, x.IsComplete }).ExecuteCommand();
				}
			}
		}
	}

	// Como Add, pero un fallo al contar nunca corta la acción del jugador.
	public static void Count(ISqlSugarClient db, long uid, int condition, int amount = 1, int subType = 0)
	{
		try { Add(db, uid, condition, amount, subType); }
		catch (Exception ex) { Console.WriteLine("MissionTracker " + condition + ": " + ex.Message); }
	}

	// Combate ganado: el modo dice si fue de la historia o de la zona de caza; packId es el subtipo de "combate de pack".
	public static void OnBattleWon(ISqlSugarClient db, long uid, int battleMode, int packId, int times = 1)
	{
		Count(db, uid, 2, times);
		if (battleMode == HuntingMode) Count(db, uid, 7, times);
		else if (PackModes.Contains(battleMode)) Count(db, uid, 10, times, packId);
	}

	// Premios de sección ya cobrados en este periodo.
	public static List<(int groupType, int id)> ClaimedSections(ISqlSugarClient db, long uid) =>
		Keys(Misc(db, uid)).Where(k => k.StartsWith("msection:")).Select(k => k.Split(':')).Where(p => p.Length == 3).Select(p => (int.Parse(p[1]), int.Parse(p[2]))).ToList();

	// Misiones cobradas en este periodo (lo que piden los premios de sección).
	public static int ClaimedMissions(ISqlSugarClient db, long uid, int groupType)
	{
		Reset(db, uid);
		return Keys(Misc(db, uid)).Count(k => k.StartsWith($"mission:{groupType}:"));
	}

	// Conectarse cuenta una vez al día.
	public static void Connect(ISqlSugarClient db, long uid)
	{
		try { ConnectOnce(db, uid); }
		catch (Exception ex) { Console.WriteLine("MissionTracker connect: " + ex.Message); }
	}

	private static void ConnectOnce(ISqlSugarClient db, long uid)
	{
		Reset(db, uid);
		string key = "mconnect:" + PeriodKey(0, DateTime.UtcNow);
		lock (Gate)
		{
			UserMiscStateDao s = Misc(db, uid);
			HashSet<string> keys = Keys(s);
			if (!keys.Add(key)) return;
			s.ClaimedKeysJson = JsonConvert.SerializeObject(keys);
			db.Updateable(s).UpdateColumns(x => new { x.ClaimedKeysJson }).ExecuteCommand();
		}
		Add(db, uid, 0);
	}

	// Llamado tras cada acción del juego que terminó bien.
	public static void OnAction(ISqlSugarClient db, long uid, string name, IMessage req)
	{
		if (db == null || uid <= 0 || string.IsNullOrEmpty(name)) return;
		try
		{
			if (TalentByAction.TryGetValue(name, out int talent)) { Add(db, uid, 6, 1, talent); return; }
			if (name.Equals("QuickBattle", StringComparison.OrdinalIgnoreCase))
			{
				OnBattleWon(db, uid, Int(req, "BattleMode"), 0, Math.Max(1, Int(req, "BattleCount")));
				return;
			}
			if (name.Equals("MyRoomUserInfo", StringComparison.OrdinalIgnoreCase))
			{
				Add(db, uid, 34);
				long target = Convert.ToInt64(req?.GetType().GetProperty("TargetOwnerIndex")?.GetValue(req) ?? 0L);
				if (target > 0 && target != uid) Add(db, uid, 312);
				return;
			}
			if (ByAction.TryGetValue(name, out int[] conds))
				foreach (int c in conds) Add(db, uid, c);
		}
		catch (Exception ex)
		{
			Console.WriteLine("MissionTracker " + name + ": " + ex.Message);
		}
	}

	// Al cobrar una misión: cuenta para "completa N misiones del mismo grupo / de otro grupo".
	public static void OnMissionClaimed(ISqlSugarClient db, long uid, int groupId, int count)
	{
		Add(db, uid, 30, count, 0, groupId);
		Add(db, uid, 31, count, groupId);
	}

	private static int Int(IMessage m, string prop)
	{
		if (m == null) return 0;
		object v = m.GetType().GetProperty(prop)?.GetValue(m);
		return v == null ? 0 : Convert.ToInt32(v);
	}
}
