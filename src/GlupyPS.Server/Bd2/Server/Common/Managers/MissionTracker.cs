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

// El juego no envía el progreso de las misiones diarias y semanales (nunca manda MissionUpdate): el servidor
// lo cuenta a partir de las acciones que sí recibe. Las diarias (GroupType 0) se reinician cada día y las
// semanales (GroupType 1) cada lunes; al reiniciar se borran su progreso y sus cobros.
public static class MissionTracker
{
	// Acción del juego -> tipo de condición (Define_MissionConditionType).
	private static readonly Dictionary<string, int[]> ByAction = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase)
	{
		["TodayQuestClear"] = new[] { 1 },
		["FieldObjectReward"] = new[] { 3 },
		["FieldObjectResearch"] = new[] { 3 },
		["WaypointUse"] = new[] { 4 },
		["TalentSkillUse"] = new[] { 6 },
		["HuntingGroundEnter"] = new[] { 7 },
		["CharGrowth"] = new[] { 13 },
		["CharLevelUp"] = new[] { 13 },
		["EquipUpgrade"] = new[] { 14 },
		["EquipSequenceUpgrade"] = new[] { 14 },
		["EquipSmelting"] = new[] { 21 },
		["EquipSequenceSmelting"] = new[] { 21 },
		["HuntDispatch"] = new[] { 23 },
		["HuntDispatchStart"] = new[] { 23 },
		["HuntDispatchMulti"] = new[] { 23 },
		["TalentSkillUpgrade"] = new[] { 29 },
		["CafeteriaCumulativeReward"] = new[] { 33 },
		["MyRoomUserInfo"] = new[] { 34 },
		["DatingEpisodeClear"] = new[] { 40 },
	};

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
				string marker = $"mperiod:{gt}:{PeriodKey(gt, DateTime.Now)}";
				if (keys.Contains(marker)) continue;
				keys.RemoveWhere(k => k.StartsWith($"mperiod:{gt}:") || k.StartsWith($"mission:{gt}:") || (gt == 0 && k.StartsWith("mconnect:")));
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

	public static void Add(ISqlSugarClient db, long uid, int condition, int amount = 1, int subType = -1)
	{
		if (amount <= 0) return;
		Reset(db, uid);
		lock (Gate)
		{
			foreach (D.MissionTable m in Missions().Where(x => x.ConditionType == condition && (x.ConditionSubType == 0 || subType < 0 || x.ConditionSubType == subType)))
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

	// Conectarse cuenta una vez al día.
	public static void Connect(ISqlSugarClient db, long uid)
	{
		Reset(db, uid);
		string key = "mconnect:" + PeriodKey(0, DateTime.Now);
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
			if (name.Equals("LoginUser", StringComparison.OrdinalIgnoreCase)) { Connect(db, uid); return; }
			if (name.Equals("BattleEnd", StringComparison.OrdinalIgnoreCase))
			{
				if (Int(req, "BattleResult") == 1)
				{
					Add(db, uid, 10);
					Add(db, uid, 2);
				}
				return;
			}
			if (name.Equals("GachaBuy", StringComparison.OrdinalIgnoreCase) || name.Equals("GachaMultiBuy", StringComparison.OrdinalIgnoreCase))
			{
				int id = Int(req, "Id");
				Add(db, uid, 9, id >= 100 && id % 2 == 1 ? 10 : 1);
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
	public static void OnMissionClaimed(ISqlSugarClient db, long uid, int count)
	{
		Add(db, uid, 30, count);
		Add(db, uid, 31, count);
	}

	private static int Int(IMessage m, string prop)
	{
		if (m == null) return 0;
		object v = m.GetType().GetProperty(prop)?.GetValue(m);
		return v == null ? 0 : Convert.ToInt32(v);
	}
}
