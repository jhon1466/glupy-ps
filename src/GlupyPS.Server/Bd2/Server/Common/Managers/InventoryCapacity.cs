using Bd2.Server.DAO.Game;
using SqlSugar;

namespace Bd2.Server.Common.Managers;

// El juego cuenta un hueco por cada objeto distinto (tope normal: 500) y, con el inventario lleno, no deja
// cambiar de zona ni seguir algunas misiones. "Todos los materiales" de GM Tools añade más de 600 objetos
// distintos, así que la capacidad se amplía cuando no queda margen. Nunca se reduce.
public static class InventoryCapacity
{
	private const int MinFree = 50;
	private const int Margin = 200;

	public static bool Ensure(ISqlSugarClient db, long uid)
	{
		UserInfoDao user = db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid);
		if (user == null) return false;
		// Estos tipos no ocupan hueco en el juego.
		int items = db.Queryable<ItemInfoDao>().Where(x => x.Uid == uid && x.Type != 13 && x.Type != 17 && x.Type != 46 && x.Type != 63).Count();
		int equips = db.Queryable<EquipInfoDao>().Where(x => x.Uid == uid).Count();
		bool changed = false;
		if (items + MinFree > user.InvenSlot) { user.InvenSlot = items + Margin; changed = true; }
		if (equips + MinFree > user.EquipSlot) { user.EquipSlot = equips + Margin; changed = true; }
		if (changed) db.Updateable(user).UpdateColumns(x => new { x.InvenSlot, x.EquipSlot }).ExecuteCommand();
		return changed;
	}
}
