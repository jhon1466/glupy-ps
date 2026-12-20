using System.Linq;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.DAO.Game;
using SqlSugar;

namespace Bd2.Server.Common.Managers;

// Todo personaje necesita su traje base (CostumeInfo con UseChar y CharInfo.UseCostume). Los personajes
// añadidos desde GM Tools se creaban sin él y las escenas de la historia que usan a ese personaje se
// quedaban esperando. Se crea el traje base (id = personaje*10+1, o el primero de su personaje).
public static class CharCostumeFix
{
	public static CostumeTable? BaseCostume(int charId, int uniqueCharId)
	{
		CostumeTable? c = null;
		try { c = CostumeManager.GetCostume(charId * 10 + 1); } catch { }
		if (c != null && c.UseUniqueCharId == uniqueCharId) return c;
		return CostumeManager.GetAll().Where(x => x.UseUniqueCharId == uniqueCharId).OrderBy(x => x.Id).FirstOrDefault();
	}

	public static bool Ensure(ISqlSugarClient db, CharInfoDao ch)
	{
		if (ch.UseCostume > 0 && db.Queryable<CostumeInfoDao>().Any(x => x.Uid == ch.Uid && x.InvenIndex == ch.UseCostume)) return false;
		CostumeTable? table = BaseCostume(ch.Id, ch.UniqueCharId);
		if (table == null) return false;
		CostumeInfoDao? cos = db.Queryable<CostumeInfoDao>().First(x => x.Uid == ch.Uid && x.Id == table.Id);
		if (cos == null)
		{
			cos = new CostumeInfoDao { Uid = ch.Uid, Id = table.Id, Level = 1, UseChar = ch.InvenIndex, SortId = 0, UseMyRoomCount = 0 };
			cos.InvenIndex = db.Insertable(cos).ExecuteReturnIdentity();
		}
		else
		{
			cos.UseChar = ch.InvenIndex;
			db.Updateable(cos).UpdateColumns(x => new { x.UseChar }).ExecuteCommand();
		}
		ch.UseCostume = cos.InvenIndex;
		if (ch.ConnectPotentialCostume == 0) ch.ConnectPotentialCostume = table.SkillGroupId;
		if (ch.SolidarityReward == 0) ch.SolidarityReward = 1;
		db.Updateable(ch).UpdateColumns(x => new { x.UseCostume, x.ConnectPotentialCostume, x.SolidarityReward }).ExecuteCommand();
		return true;
	}

	public static int EnsureAll(ISqlSugarClient db, long uid)
	{
		int n = 0;
		foreach (CharInfoDao ch in db.Queryable<CharInfoDao>().Where(x => x.Uid == uid && x.UseCostume <= 0).ToList())
		{
			if (Ensure(db, ch)) n++;
		}
		return n;
	}
}
