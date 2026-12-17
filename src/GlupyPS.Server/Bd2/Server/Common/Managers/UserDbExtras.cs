using System;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.DAO.Game;
using Bd2.Server.Services.Game;
using Microsoft.Extensions.Logging.Abstractions;
using SqlSugar;

namespace Bd2.Server.Common.Managers;

// Rellena en UserDBInfo los datos de la 2.40.16 que no están en la tabla UserInfo:
// monedas que se guardan como objetos (tipo, id 0), datos de pesca y título.
public static class UserDbExtras
{
	private static int Bal(ISqlSugarClient db, long uid, int type)
	{
		return (int)Math.Min(int.MaxValue, InventoryOps.GetBalance(db, uid, type, 0));
	}

	public static void Fill(ISqlSugarClient db, long uid, UserDBInfo u)
	{
		if (u == null)
		{
			return;
		}
		try
		{
			u.GuildCoin = Bal(db, uid, 39);
			u.DatingApFree = Bal(db, uid, 41);
			u.DatingApStack = Bal(db, uid, 42);
			u.MiniGameCoin = Bal(db, uid, 43);
			u.MyRoomDecoCoin = Bal(db, uid, 44);
			u.ColosseumApFree = Bal(db, uid, 52);
			u.ColosseumAp = Bal(db, uid, 53);
			u.ColosseumCoin = Bal(db, uid, 60);
			u.EquipMileage = Bal(db, uid, 68);
			u.IbGold = Bal(db, uid, 70);
			new GameFishingInfoService(NullLogger<GameFishingInfoService>.Instance, db).FillUser(uid, u);
			UserProfileDao p = db.Queryable<UserProfileDao>().First(x => x.Uid == uid);
			if (p != null)
			{
				u.TitleId = p.TitleId;
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[UserDbExtras] " + ex.Message);
		}
	}
}
