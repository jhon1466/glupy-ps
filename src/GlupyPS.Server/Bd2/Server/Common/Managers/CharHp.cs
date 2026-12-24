using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.DAO.Game;
using Newtonsoft.Json;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

// Vida máxima calculada igual que el juego: el cliente muestra CharDBInfo.Hp tal cual junto a su propio máximo,
// así que cualquier otra fórmula deja la barra a medias (o por encima del máximo).
//   base  = vida del personaje × (1 + CharLevelTable.health del nivel, que ya es acumulado)
//   total = (base + sumas fijas) × (1 + sumas en porcentaje), sin decimales
// Las sumas salen del equipo puesto, los nodos de potencial de los trajes, el despertar y la bonificación de cuenta.
public static class CharHp
{
	// Bonificación de cuenta que AllCharRefresh envía al juego.
	public const double AccountBonus = 0.8;

	private const int Flat = 1, Percent = 2; // Define_CharStatOption: HEALTH_VALUE y HEALTH_PERCENT

	private sealed class Sum
	{
		public decimal Flat, Percent = (decimal)AccountBonus;

		public void Add(int stat, double value)
		{
			if (stat == CharHp.Flat) Flat += (decimal)value;
			else if (stat == CharHp.Percent) Percent += (decimal)value;
		}
	}

	private sealed class Option
	{
		public int GroupId { get; set; }
		public int Id { get; set; }
	}

	public static long Max(ISqlSugarClient db, CharInfoDao ch)
	{
		D.CharTable table = CharManager.GetCharData(ch.Id);
		if (table == null) return Math.Max(1, ch.Hp);
		int group = DesignCache.Get("CharGrowthTable", D.CharGrowthTable.Parser).FirstOrDefault(x => x.Id == table.CharGrowthId)?.CharLevelGroupId ?? table.CharGrowthId;
		double growth = DesignCache.Get("CharLevelTable", D.CharLevelTable.Parser).FirstOrDefault(x => x.GroupId == group && x.Id == ch.Level)?.Health ?? 0;
		decimal hp = Math.Truncate((decimal)((double)table.HealthValue * (1 + growth)));

		Sum sum = new Sum();
		foreach (EquipInfoDao e in db.Queryable<EquipInfoDao>().Where(x => x.Uid == ch.Uid && x.UseChar == ch.InvenIndex).ToList())
		{
			AddEquip(sum, e);
		}
		AddCostumes(sum, db, ch, table.UniqueCharId);
		AddAwake(sum, db, ch.Uid, table.UniqueCharId);
		return Math.Max(1, (long)Math.Truncate((hp + sum.Flat) * (1 + sum.Percent)));
	}

	// Deja la vida al máximo (subir de nivel, revivir, curación completa).
	public static void Fill(ISqlSugarClient db, CharInfoDao ch)
	{
		ch.Hp = Max(db, ch);
		db.Updateable(ch).UpdateColumns(x => new { x.Hp }).ExecuteCommand();
	}

	// Guarda la vida con la que terminó, sin pasar del máximo.
	public static void Save(ISqlSugarClient db, long uid, long invenIndex, long hp)
	{
		CharInfoDao ch = db.Queryable<CharInfoDao>().First(x => x.Uid == uid && x.InvenIndex == invenIndex);
		if (ch == null) return;
		ch.Hp = Math.Clamp(hp, 0, Max(db, ch));
		db.Updateable(ch).UpdateColumns(x => new { x.Hp }).ExecuteCommand();
	}

	// Al entrar todos empiezan con la vida completa; repara también la vida mal guardada de cuentas antiguas.
	public static int FillAll(ISqlSugarClient db, long uid)
	{
		int n = 0;
		foreach (CharInfoDao ch in db.Queryable<CharInfoDao>().Where(x => x.Uid == uid).ToList())
		{
			long max = Max(db, ch);
			if (ch.Hp == max) continue;
			ch.Hp = max;
			db.Updateable(ch).UpdateColumns(x => new { x.Hp }).ExecuteCommand();
			n++;
		}
		return n;
	}

	// Puntos que cura una comida: la favorita del personaje (foodType 1) usa su propio valor; recoveryType 1 es porcentaje.
	public static long FoodPoints(ISqlSugarClient db, CharInfoDao ch, int foodId)
	{
		D.FoodTable food = DesignCache.Get("FoodTable", D.FoodTable.Parser).FirstOrDefault(x => x.Id == foodId);
		if (food == null) return 0;
		int unique = CharManager.GetCharData(ch.Id)?.UniqueCharId ?? 0;
		double point = food.FoodType == 1 && food.FavoriteUniqueCharId.Contains(unique) ? food.FavoriteRecoveryPoint : food.RecoveryPoint;
		return (long)(food.RecoveryType == 1 ? Max(db, ch) * point / 100 : point);
	}

	private static void AddEquip(Sum sum, EquipInfoDao e)
	{
		List<int> rank = Parse<List<int>>(e.Rank) ?? new List<int>();
		List<Option> grown = Parse<List<Option>>(e.MainOption) ?? new List<Option>();
		Option own = Parse<Option>(e.PrivateOption);
		if (own != null) grown.Add(own);
		foreach (Option o in grown)
		{
			D.EquipmentOptionTable t = OptionRow(o);
			if (t == null) continue;
			double level = e.Level >= 0 && e.Level < t.LevelValue.Count ? t.LevelValue[e.Level] : 0;
			double value = (level + At(t.RankValue1, rank, 0) + At(t.RankValue2, rank, 1) + At(t.RankValue3, rank, 2) + t.GrowthValue);
			sum.Add(o.Id, Cut(o.Id, t.DefaultValue * value + t.DefaultValue));
		}
		foreach (Option o in Parse<List<Option>>(e.SubOption) ?? new List<Option>())
		{
			D.EquipmentOptionTable t = OptionRow(o);
			if (t != null) sum.Add(o.Id, Cut(o.Id, t.DefaultValue));
		}
	}

	private static D.EquipmentOptionTable OptionRow(Option o)
	{
		if (o.Id != Flat && o.Id != Percent) return null;
		return DesignCache.Get("EquipmentOptionTable", D.EquipmentOptionTable.Parser).FirstOrDefault(x => x.GroupId == o.GroupId && x.Id == o.Id);
	}

	private static double At(IList<float> values, List<int> rank, int slot)
	{
		int i = slot < rank.Count ? rank[slot] - 1 : -1;
		return i >= 0 && i < values.Count ? values[i] : 0;
	}

	// Nodos de potencial: los de tipo 2 valen siempre; los de tipo 1 solo con ese traje conectado.
	private static void AddCostumes(Sum sum, ISqlSugarClient db, CharInfoDao ch, int unique)
	{
		HashSet<int> own = DesignCache.Get("CostumeNodeGroupTable", D.CostumeNodeGroupTable.Parser).Where(x => x.CharUniqueId == unique).Select(x => x.Id).ToHashSet();
		foreach (CostumeInfoDao c in db.Queryable<CostumeInfoDao>().Where(x => x.Uid == ch.Uid).ToList())
		{
			if (!own.Contains(c.Id)) continue;
			List<int> active = Parse<List<int>>(c.PotentialId);
			if (active == null || active.Count == 0) continue;
			List<int> locked = Parse<List<int>>(c.PotentialLockId) ?? new List<int>();
			foreach (D.CostumeNodeTable node in DesignCache.Get("CostumeNodeTable", D.CostumeNodeTable.Parser).Where(x => x.GroupId == c.Id && active.Contains(x.Id) && !locked.Contains(x.Id)))
			{
				if ((int)node.NodeType == 2 || ((int)node.NodeType == 1 && ch.ConnectPotentialCostume == c.Id)) sum.Add((int)node.StatType, node.StatValue);
			}
		}
	}

	private static void AddAwake(Sum sum, ISqlSugarClient db, long uid, int unique)
	{
		D.CharAwakeTable table = DesignCache.Get("CharAwakeTable", D.CharAwakeTable.Parser).FirstOrDefault(x => x.Id == unique && x.Active == 1);
		CharAwakeInfoDao info = table == null ? null : db.Queryable<CharAwakeInfoDao>().First(x => x.OwnerIndex == uid && x.UniqueCharId == unique);
		if (info == null) return;
		List<int> growth = new List<int>();
		foreach ((int slot, int level) in new[] { (table.ImprintSlot1, info.ImprintSlot1Level), (table.ImprintSlot2, info.ImprintSlot2Level), (table.ImprintSlot3, info.ImprintSlot3Level) })
		{
			D.CharImprintTable imprint = DesignCache.Get("CharImprintTable", D.CharImprintTable.Parser).FirstOrDefault(x => x.Id == slot);
			if (imprint != null && level > 0 && level <= imprint.GrowthId.Count) growth.Add(imprint.GrowthId[level - 1]);
		}
		if (info.IsAwake > 0) growth.AddRange(table.GrowthId);
		foreach (int id in growth)
		{
			D.CharAwakeGrowthTable g = DesignCache.Get("CharAwakeGrowthTable", D.CharAwakeGrowthTable.Parser).FirstOrDefault(x => x.Id == id);
			if (g != null) sum.Add((int)g.StatType, g.StatValue);
		}
	}

	// El juego trunca: sin decimales en valores fijos y con 4 en porcentajes. El margen evita perder una unidad por el float.
	private static double Cut(int stat, double value)
	{
		double scale = stat == Percent ? 10000 : 1;
		return Math.Truncate(value * scale + 0.001) / scale;
	}

	private static T Parse<T>(string json) where T : class
	{
		if (string.IsNullOrWhiteSpace(json)) return null;
		try { return JsonConvert.DeserializeObject<T>(json); }
		catch (JsonException) { return null; }
	}
}
