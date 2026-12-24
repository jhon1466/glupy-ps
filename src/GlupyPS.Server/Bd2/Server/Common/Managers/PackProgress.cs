using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.DAO.Game;
using SqlSugar;

namespace Bd2.Server.Common.Managers;

// Capítulos que tiene el jugador: cada uno es una fila de QuestInfo. Si falta la fila del capítulo en el que está,
// el juego se cierra con "Data not found (PackDBInfo)".
public static class PackProgress
{
	private static readonly object Gate = new object();

	// Abre un capítulo por primera vez y da su premio de apertura (PackTable.BuyReward). false = no existe o ya lo tenía.
	public static bool Open(ISqlSugarClient db, long uid, int packId, RewardDBInfoBundle bundle = null)
	{
		PackTable pack = PackManager.Get(packId);
		if (pack == null) return false;
		lock (Gate)
		{
			if (db.Queryable<QuestInfoDao>().Any(x => x.Uid == uid && x.PackId == packId)) return false;
			db.Insertable(new QuestInfoDao { Uid = uid, PackId = packId, QuestId = 1, QuestClear = "[]", IsPackComplete = 0 }).ExecuteCommand();
		}
		for (int i = 0; i < pack.BuyRewardType.Count; i++)
		{
			int type = pack.BuyRewardType[i];
			int id = i < pack.BuyRewardId.Count ? pack.BuyRewardId[i] : 0;
			int count = i < pack.BuyRewardCount.Count ? pack.BuyRewardCount[i] : 0;
			if (type == 19) GiveTicket(db, uid, id, bundle);
			else TableReward.Give(db, uid, type, id, count, bundle ?? new RewardDBInfoBundle());
		}
		return true;
	}

	// Cuentas a las que no se les guardó el capítulo siguiente al terminar uno, o que ya están dentro de él.
	public static int Repair(ISqlSugarClient db, long uid)
	{
		int n = 0;
		List<int> done = db.Queryable<QuestInfoDao>().Where(x => x.Uid == uid && x.IsPackComplete == 1).Select(x => x.PackId).ToList();
		foreach (int id in done)
		{
			int next = PackManager.Get(id)?.NextPackId ?? 0;
			if (next != 0 && Open(db, uid, next)) n++;
		}
		int last = db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid)?.LastPlayPackId ?? 0;
		if (last != 0 && Open(db, uid, last)) n++;
		return n;
	}

	private static void GiveTicket(ISqlSugarClient db, long uid, int id, RewardDBInfoBundle bundle)
	{
		if (InventoryOps.Owns(db, uid, 19, id)) return;
		long idx = db.Insertable(new ItemSpecialInfoDao { Uid = uid, Id = id, Type = 19, Count = 1, ExpiryTime = 0L }).ExecuteReturnIdentity();
		ItemDBInfo item = new ItemDBInfo { InvenIndex = idx + ItemSpecialInfoDao.InvenIndexOffset, Id = id, Type = 19, Count = 1 };
		bundle?.ItemInfo.Add(item);
		bundle?.ViewItemInfo.Add(new ItemDBInfo { Id = id, Type = 19, Count = 1 });
	}
}
