using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.DAO.Game;
using Newtonsoft.Json;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

public static class AchievementProgress
{
	// Contenido (ContentsGroup) al que pertenece un grupo de logros; el juego busca el logro por los dos números.
	public static int ContentsGroup(int groupId)
	{
		List<int> cg = TableReward.T("AchievementTable", D.AchievementTable.Parser).Where(x => x.GroupId == groupId).Select(x => x.ContentsGroup).Distinct().ToList();
		return cg.Count == 0 || cg.Contains(0) ? 0 : cg[0];
	}

	// Cuentas anteriores: los logros cobrados solo se apuntaban como "ach:contenido:grupo:nivel" y volvían a salir sin
	// cobrar al entrar. Se pasan una vez a MaxClearId.
	public static void Repair(ISqlSugarClient db, long uid)
	{
		MigrateKeys(db, uid);
		// La experiencia de cuenta solo sale de los logros cobrados; antes no se guardaba. Si falta, se devuelve.
		List<D.AchievementTable> all = TableReward.T("AchievementTable", D.AchievementTable.Parser);
		int earned = 0;
		foreach (AchievementInfoDao a in db.Queryable<AchievementInfoDao>().Where(x => x.Uid == uid && x.MaxClearId > 0).ToList())
		{
			int cg = ContentsGroup(a.GroupId);
			earned += all.Where(x => x.GroupId == a.GroupId && x.ContentsGroup == cg && x.Id <= a.MaxClearId).Sum(x => x.Exp);
		}
		if (earned > 0) db.Updateable<UserInfoDao>().SetColumns(x => x.Exp == earned).Where(x => x.OwnerIndex == uid && x.Exp < earned).ExecuteCommand();
	}

	// Nivel de cuenta con esa experiencia, como lo calcula el juego: el primero cuya suma de NeedEXP la supera.
	public static int Level(long exp)
	{
		List<D.AchievementLevelTable> levels = TableReward.T("AchievementLevelTable", D.AchievementLevelTable.Parser).OrderBy(x => x.Id).ToList();
		long acc = 0;
		foreach (D.AchievementLevelTable l in levels)
		{
			acc += l.NeedEXP;
			if (acc > exp) return l.Id;
		}
		return levels.Count == 0 ? 1 : levels[^1].Id;
	}

	private static void MigrateKeys(ISqlSugarClient db, long uid)
	{
		UserMiscStateDao s = db.Queryable<UserMiscStateDao>().First(x => x.Uid == uid);
		if (s?.ClaimedKeysJson == null || !s.ClaimedKeysJson.Contains("\"ach:")) return;
		HashSet<string> keys = JsonConvert.DeserializeObject<HashSet<string>>(s.ClaimedKeysJson) ?? new HashSet<string>();
		foreach (var g in keys.Where(k => k.StartsWith("ach:")).Select(k => k.Split(':')).Where(p => p.Length == 4)
			.Select(p => (group: int.Parse(p[2]), id: int.Parse(p[3]))).GroupBy(x => x.group).ToList())
		{
			int max = g.Max(x => x.id);
			AchievementInfoDao row = db.Queryable<AchievementInfoDao>().First(x => x.Uid == uid && x.GroupId == g.Key);
			if (row == null)
				db.Insertable(new AchievementInfoDao { Uid = uid, GroupId = g.Key, Value = 0, MaxClearId = max }).ExecuteCommand();
			else if (row.MaxClearId < max)
			{
				row.MaxClearId = max;
				db.Updateable(row).UpdateColumns(x => new { x.MaxClearId }).ExecuteCommand();
			}
		}
		keys.RemoveWhere(k => k.StartsWith("ach:"));
		s.ClaimedKeysJson = JsonConvert.SerializeObject(keys);
		db.Updateable(s).UpdateColumns(x => new { x.ClaimedKeysJson }).ExecuteCommand();
	}
}
