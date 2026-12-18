using System.Collections.Generic;
using System.Linq;
using Bd2.Server.DAO.Game;
using SqlSugar;

namespace Bd2.Server.Common.Managers;

// Formación sin posiciones: en una cuenta nueva el juego guarda la formación inicial con todos
// los personajes en Position = -1 (sin colocar). Con eso la historia no puede seguir.
// Si TODOS los personajes están sin colocar, se les asignan casillas libres 0..n-1 en orden.
public static class DeckFix
{
	public static bool AssignPositions(List<DeckInfoDao> rows)
	{
		if (rows.Count == 0 || rows.Any(r => r.Position >= 0)) return false;
		int pos = 0;
		foreach (DeckInfoDao r in rows.OrderBy(r => r.Sequence)) r.Position = pos++;
		return true;
	}

	public static bool Normalize(ISqlSugarClient db, long uid, List<DeckInfoDao> rows)
	{
		if (!AssignPositions(rows)) return false;
		db.Updateable(rows).UpdateColumns(x => new { x.Position }).ExecuteCommand();
		return true;
	}
}
