using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.DAO.Game;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

// Contenidos de varios pasos (Amistad 23, Citas 19): el juego comprueba cada ticket del grupo y, si falta
// uno (p. ej. el 42 de Amistad paso 2), repite el prólogo para siempre. Si la cuenta ya tiene algún ticket
// del grupo se completan los que falten, y se quitan los tickets repetidos.
public static class ContentTicketFix
{
	private static readonly int[] Groups = { 19, 23 };

	public static int Ensure(ISqlSugarClient db, long uid)
	{
		int n = 0;
		List<ItemSpecialInfoDao> owned = db.Queryable<ItemSpecialInfoDao>().Where(x => x.Uid == uid && x.Type == 19).ToList();
		foreach (var dup in owned.GroupBy(x => x.Id).Where(g => g.Count() > 1))
		{
			foreach (var extra in dup.OrderBy(x => x.Index).Skip(1))
			{
				db.Deleteable<ItemSpecialInfoDao>().Where(x => x.Index == extra.Index).ExecuteCommand();
				n++;
			}
		}
		HashSet<int> have = owned.Select(x => x.Id).ToHashSet();
		var table = DesignCache.Get("ContentOpenTable", D.ContentOpenTable.Parser);
		foreach (int g in Groups)
		{
			var tickets = table.Where(x => x.GroupId == g && x.TicketId > 0).Select(x => x.TicketId).Distinct().ToList();
			if (!tickets.Any(have.Contains)) continue;
			foreach (int t in tickets.Where(t => !have.Contains(t)))
			{
				db.Insertable(new ItemSpecialInfoDao { Uid = uid, Id = t, Type = 19, Count = 1, ExpiryTime = 0L }).ExecuteCommand();
				have.Add(t);
				n++;
			}
		}
		return n;
	}
}
