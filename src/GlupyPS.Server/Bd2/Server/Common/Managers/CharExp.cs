using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.DAO.Game;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

// Experiencia ganada en combate (BattleDeckTable.exp): cada personaje del equipo recibe la cantidad completa.
// No asciende de clase: al llegar al nivel máximo de la suya se queda ahí y deja de acumular.
public static class CharExp
{
	public static List<CharInfoDao> Add(ISqlSugarClient db, long uid, IEnumerable<long> chars, int exp)
	{
		List<long> ids = chars.Distinct().ToList();
		List<CharInfoDao> list = db.Queryable<CharInfoDao>().Where(x => x.Uid == uid && ids.Contains(x.InvenIndex)).ToList();
		if (exp <= 0) return list;
		foreach (CharInfoDao ch in list)
		{
			D.CharTable table = CharManager.GetCharData(ch.Id);
			D.CharGrowthTable growth = table == null ? null : DesignCache.Get("CharGrowthTable", D.CharGrowthTable.Parser).FirstOrDefault(x => x.Id == table.CharGrowthId);
			if (growth == null || ch.Level >= growth.MaxLevel) continue;
			List<D.CharLevelTable> levels = DesignCache.Get("CharLevelTable", D.CharLevelTable.Parser).Where(x => x.GroupId == growth.CharLevelGroupId).ToList();
			int before = ch.Level;
			long pool = (long)ch.Exp + exp;
			while (ch.Level < growth.MaxLevel)
			{
				int need = levels.FirstOrDefault(x => x.Id == ch.Level)?.LevelupExp ?? 0;
				if (need <= 0 || pool < need) break;
				pool -= need;
				ch.Level++;
			}
			ch.Exp = ch.Level >= growth.MaxLevel ? 0 : (int)pool;
			if (ch.Level > before) ch.Hp = CharHp.Max(db, ch); // subir de nivel deja la vida completa
			db.Updateable(ch).UpdateColumns(x => new { x.Level, x.Exp, x.Hp }).ExecuteCommand();
		}
		return list;
	}
}
