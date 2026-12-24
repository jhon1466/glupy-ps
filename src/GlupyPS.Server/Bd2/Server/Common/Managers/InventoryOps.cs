using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.DAO.Game;
using SqlSugar;

namespace Bd2.Server.Common.Managers;

// Operaciones de inventario compartidas por las funciones nuevas (cobrar monedas, entregar objetos).
// Tipos según Define_ItemType del protocolo 2.40.16.
public static class InventoryOps
{
	public const int Jewelry = 2;
	public const int FreeJewelry = 3;
	public const int Gold = 4;
	public const int EvilCastleCoin = 18;
	public const int Catalyst = 12;
	public const int Mileage = 20;
	public const int HopePowder = 22;
	public const int Recipe = 7;

	public class SpendResult
	{
		public bool Ok;
		public string Error = "";
		// Cantidades gastadas. El juego ya resta los costes por su cuenta: solo sirve para ConsumeItemInfo, nunca como premio.
		public List<ItemDBInfo> Spent = new List<ItemDBInfo>();
	}

	private static long Now()
	{
		return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
	}

	public static long GetBalance(ISqlSugarClient db, long uid, int type, int id)
	{
		UserInfoDao user = db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid);
		switch (type)
		{
		case Jewelry:
			return user?.Jewelry ?? 0;
		case FreeJewelry:
			return (user?.FreeJewelry ?? 0) + (user?.Jewelry ?? 0);
		case Gold:
			return user?.Gold ?? 0;
		case EvilCastleCoin:
			return user?.EvilCastleCoin ?? 0;
		case Catalyst:
			return user?.Catalyst ?? 0;
		case Mileage:
			return user?.Mileage ?? 0;
		case HopePowder:
			return user?.HopePowder ?? 0;
		default:
		{
			long a = db.Queryable<ItemInfoDao>().Where(x => x.Uid == uid && x.Type == type && x.Id == id).Sum(x => x.Count);
			long b = db.Queryable<ItemSpecialInfoDao>().Where(x => x.Uid == uid && x.Type == type && x.Id == id).Sum(x => x.Count);
			return a + b;
		}
		}
	}

	// Cobra 'count' unidades. Las gemas gratis (3) se gastan primero y luego las de pago.
	public static SpendResult Spend(ISqlSugarClient db, long uid, int type, int id, long count)
	{
		SpendResult result = new SpendResult();
		if (count <= 0 || type == 0)
		{
			result.Ok = true;
			return result;
		}
		if (GetBalance(db, uid, type, id) < count)
		{
			result.Error = $"saldo insuficiente type={type} id={id} necesita={count}";
			return result;
		}
		UserInfoDao user = db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid);
		switch (type)
		{
		case Jewelry:
			user.Jewelry -= count;
			db.Updateable(user).UpdateColumns(x => new { x.Jewelry }).ExecuteCommand();
			result.Spent.Add(new ItemDBInfo { Type = Jewelry, Count = (int)count });
			break;
		case FreeJewelry:
		{
			long fromFree = Math.Min(user.FreeJewelry, count);
			user.FreeJewelry -= fromFree;
			user.Jewelry -= count - fromFree;
			db.Updateable(user).UpdateColumns(x => new { x.FreeJewelry, x.Jewelry }).ExecuteCommand();
			if (fromFree > 0) result.Spent.Add(new ItemDBInfo { Type = FreeJewelry, Count = (int)fromFree });
			if (count > fromFree) result.Spent.Add(new ItemDBInfo { Type = Jewelry, Count = (int)(count - fromFree) });
			break;
		}
		case Gold:
			user.Gold -= count;
			db.Updateable(user).UpdateColumns(x => new { x.Gold }).ExecuteCommand();
			result.Spent.Add(new ItemDBInfo { Type = Gold, Count = (int)count });
			break;
		case EvilCastleCoin:
			user.EvilCastleCoin -= (int)count;
			db.Updateable(user).UpdateColumns(x => new { x.EvilCastleCoin }).ExecuteCommand();
			result.Spent.Add(new ItemDBInfo { Type = EvilCastleCoin, Count = (int)count });
			break;
		case Catalyst:
		case Mileage:
		case HopePowder:
			AddCurrency(db, user, type, -count);
			result.Spent.Add(new ItemDBInfo { Type = type, Count = (int)count });
			break;
		default:
		{
			long left = count;
			foreach (ItemInfoDao row in db.Queryable<ItemInfoDao>().Where(x => x.Uid == uid && x.Type == type && x.Id == id).OrderBy(x => x.InvenIndex).ToList())
			{
				if (left <= 0)
				{
					break;
				}
				int take = (int)Math.Min(row.Count, left);
				row.Count -= take;
				left -= take;
				db.Updateable(row).UpdateColumns(x => new { x.Count }).ExecuteCommand();
				result.Spent.Add(ToDb(row, take));
			}
			foreach (ItemSpecialInfoDao row in db.Queryable<ItemSpecialInfoDao>().Where(x => x.Uid == uid && x.Type == type && x.Id == id).ToList())
			{
				if (left <= 0)
				{
					break;
				}
				int take = (int)Math.Min(row.Count, left);
				row.Count -= take;
				left -= take;
				db.Updateable(row).UpdateColumns(x => new { x.Count }).ExecuteCommand();
				result.Spent.Add(new ItemDBInfo { InvenIndex = row.Index, Id = row.Id, Type = row.Type, Count = take });
			}
			break;
		}
		}
		result.Ok = true;
		return result;
	}

	// Monedas con columna propia en UserInfo: es de donde las lee el juego.
	private static ItemDBInfo AddCurrency(ISqlSugarClient db, UserInfoDao user, int type, long count)
	{
		if (type == Catalyst) user.Catalyst += count;
		else if (type == Mileage) user.Mileage += (int)count;
		else user.HopePowder += (int)count;
		db.Updateable(user).UpdateColumns(x => new { x.Catalyst, x.Mileage, x.HopePowder }).ExecuteCommand();
		return new ItemDBInfo { Type = type, Count = (int)count };
	}

	// Entrega un objeto. Monedas en UserInfo; el resto se apila en ItemInfo (mismo Id y Type).
	// Devuelve lo entregado, no el total: el juego suma a su inventario la cantidad que recibe.
	public static ItemDBInfo Grant(ISqlSugarClient db, long uid, int type, int id, int count)
	{
		if (count <= 0)
		{
			return null;
		}
		if (type == Recipe)
		{
			CookingLogic.Learn(db, uid, id);
			return new ItemDBInfo { Type = type, Id = id, Count = 1 };
		}
		if (type == Catalyst || type == Mileage || type == HopePowder)
		{
			return AddCurrency(db, db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid), type, count);
		}
		if (type == EvilCastleCoin)
		{
			UserInfoDao u = db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid);
			u.EvilCastleCoin += count;
			db.Updateable(u).UpdateColumns(x => new { x.EvilCastleCoin }).ExecuteCommand();
			return new ItemDBInfo { Type = type, Count = count };
		}
		switch (type)
		{
		case Jewelry:
		case FreeJewelry:
		case Gold:
		{
			UserInfoDao user = db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid);
			if (type == Jewelry)
			{
				user.Jewelry += count;
			}
			else if (type == FreeJewelry)
			{
				user.FreeJewelry += count;
			}
			else
			{
				user.Gold += count;
			}
			db.Updateable(user).UpdateColumns(x => new { x.Jewelry, x.FreeJewelry, x.Gold }).ExecuteCommand();
			return new ItemDBInfo { Type = type, Count = count };
		}
		}
		ItemInfoDao row = db.Queryable<ItemInfoDao>().First(x => x.Uid == uid && x.Type == type && x.Id == id);
		if (row == null)
		{
			row = new ItemInfoDao { Uid = uid, Type = type, Id = id, Count = count, TimeValue = Now() };
			row.InvenIndex = db.Insertable(row).ExecuteReturnIdentity();
		}
		else
		{
			row.Count += count;
			db.Updateable(row).UpdateColumns(x => new { x.Count }).ExecuteCommand();
		}
		return ToDb(row, count);
	}

	// Entrega cualquier recompensa de tabla al paquete: trajes (11) como traje de su personaje, el resto como objeto.
	public static void GrantReward(ISqlSugarClient db, long uid, int type, int id, int count, RewardDBInfoBundle bundle)
	{
		if (type == 0 || count <= 0)
		{
			return;
		}
		if (type == 11)
		{
			if (!db.Queryable<CostumeInfoDao>().Any(x => x.Uid == uid && x.Id == id))
			{
				Bd2.Server.Common.Proto.Design.common.CostumeTable costume = CostumeManager.GetCostume(id);
				CharInfoDao owner = (costume == null) ? null : db.Queryable<CharInfoDao>().Where(x => x.Uid == uid).ToList().FirstOrDefault(x => CharManager.GetCharData(x.Id)?.UniqueCharId == costume.UseUniqueCharId);
				CostumeInfoDao row = new CostumeInfoDao { Uid = uid, Id = id, Level = 1, UseChar = owner?.InvenIndex, SortId = 0, UseMyRoomCount = 0 };
				row.InvenIndex = db.Insertable(row).ExecuteReturnIdentity();
				bundle?.CostumeInfo.Add(new CostumeDBInfo { InvenIndex = row.InvenIndex, Id = id, Level = 1, UseChar = owner?.InvenIndex ?? 0 });
			}
			bundle?.ViewItemInfo.Add(new ItemDBInfo { Type = type, Id = id, Count = 1 });
			return;
		}
		ItemDBInfo got = Grant(db, uid, type, id, count);
		if (bundle != null && got != null)
		{
			bundle.ItemInfo.Add(got);
			bundle.ViewItemInfo.Add(new ItemDBInfo { Type = type, Id = id, Count = count });
		}
	}

	public static bool Owns(ISqlSugarClient db, long uid, int type, int id)
	{
		return db.Queryable<ItemInfoDao>().Any(x => x.Uid == uid && x.Type == type && x.Id == id && x.Count > 0)
			|| db.Queryable<ItemSpecialInfoDao>().Any(x => x.Uid == uid && x.Type == type && x.Id == id && x.Count > 0);
	}

	// count: cantidad ganada o gastada en vez del total guardado.
	public static ItemDBInfo ToDb(ItemInfoDao row, int? count = null)
	{
		return new ItemDBInfo
		{
			InvenIndex = row.InvenIndex,
			Id = row.Id,
			Type = row.Type,
			Count = count ?? row.Count,
			KeepFlag = row.KeepFlag,
			TimeValue = row.TimeValue,
			ExpiryTime = row.ExpiryTime,
			SortId = row.SortId,
			UseCount = row.UseCount
		};
	}

	// Cobra una lista de costes de golpe: primero comprueba todos los saldos y, si falta algo, no cobra nada.
	public static SpendResult SpendAll(ISqlSugarClient db, long uid, IEnumerable<(int Type, int Id, long Count)> costs)
	{
		SpendResult result = new SpendResult();
		List<(int Type, int Id, long Count)> merged = costs.Where(c => c.Type != 0 && c.Count > 0)
			.GroupBy(c => (c.Type, c.Type == Gold || c.Type == Jewelry || c.Type == FreeJewelry || c.Type == EvilCastleCoin ? 0 : c.Id))
			.Select(g => (g.Key.Item1, g.Key.Item2, g.Sum(x => x.Count))).ToList();
		foreach ((int t, int id, long n) in merged)
		{
			if (GetBalance(db, uid, t, id) < n)
			{
				result.Error = $"saldo insuficiente type={t} id={id} necesita={n}";
				return result;
			}
		}
		foreach ((int t, int id, long n) in merged)
		{
			result.Spent.AddRange(Spend(db, uid, t, id, n).Spent);
		}
		result.Ok = true;
		return result;
	}

	// Costes que declara el cliente (ItemDBInfo con lo que gasta). Si solo trae InvenIndex se busca el objeto.
	public static SpendResult SpendDeclared(ISqlSugarClient db, long uid, IEnumerable<ItemDBInfo> items)
	{
		List<(int, int, long)> costs = new List<(int, int, long)>();
		foreach (ItemDBInfo it in items ?? Enumerable.Empty<ItemDBInfo>())
		{
			int type = it.Type;
			int id = it.Id;
			if ((type == 0 || id == 0) && it.InvenIndex > 0 && type != Gold)
			{
				ItemInfoDao row = db.Queryable<ItemInfoDao>().First(x => x.Uid == uid && x.InvenIndex == it.InvenIndex);
				if (row != null)
				{
					type = row.Type;
					id = row.Id;
				}
			}
			costs.Add((type, id, it.Count));
		}
		return SpendAll(db, uid, costs);
	}

	public static IEnumerable<(int, int, long)> Costs(IList<int> types, IList<int> ids, IList<int> counts, long times = 1)
	{
		for (int i = 0; i < types.Count; i++)
		{
			yield return (types[i], i < ids.Count ? ids[i] : 0, (i < counts.Count ? counts[i] : 0) * times);
		}
	}
}
