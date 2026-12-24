using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.DAO.Game;
using SqlSugar;

namespace Bd2.Server.Common.Managers;

// Aplica un preajuste de formación: traje y equipo de cada personaje. El juego manda siempre las 5 ranuras de equipo
// (EquipType 0-4) y espera la respuesta en ese mismo orden, con 0 en las vacías.
public static class PresetApply
{
	private const int EquipSlots = 5;

	// Devuelve solo los personajes que la cuenta sigue teniendo, sin repetir.
	public static List<PresetDeckDBInfo> Apply(ISqlSugarClient db, long uid, IEnumerable<PresetDeckDBInfo> preset, ICollection<PresetUseEquipInfo> equips)
	{
		List<PresetDeckDBInfo> used = Owned(db, uid, preset);
		foreach (PresetDeckDBInfo d in used)
		{
			long ch = d.DeckBaseInfo.CharInvenIndex;
			SetCostume(db, uid, ch, d.CostumeInvenIndex);
			if (d.EquipInfo.Count > 0) SetEquips(db, uid, ch, d);
		}
		// Se lee al final: una pieza puede haber pasado de un personaje del preajuste a otro.
		foreach (PresetDeckDBInfo d in used)
		{
			long ch = d.DeckBaseInfo.CharInvenIndex;
			List<EquipInfoDao> worn = db.Queryable<EquipInfoDao>().Where(x => x.Uid == uid && x.UseChar == ch).ToList();
			PresetUseEquipInfo info = new PresetUseEquipInfo { CharInvenIndex = ch };
			for (int slot = 0; slot < EquipSlots; slot++) info.EquipInvenIndex.Add(worn.FirstOrDefault(x => x.SlotType == slot)?.InvenIndex ?? 0);
			equips.Add(info);
		}
		return used;
	}

	public static List<PresetDeckDBInfo> Owned(ISqlSugarClient db, long uid, IEnumerable<PresetDeckDBInfo> preset)
	{
		HashSet<long> mine = db.Queryable<CharInfoDao>().Where(x => x.Uid == uid).Select(x => x.InvenIndex).ToList().ToHashSet();
		return preset.Where(d => d.DeckBaseInfo != null && mine.Remove(d.DeckBaseInfo.CharInvenIndex)).ToList();
	}

	private static void SetCostume(ISqlSugarClient db, long uid, long ch, long costume)
	{
		if (costume <= 0 || !db.Queryable<CostumeInfoDao>().Any(x => x.Uid == uid && x.InvenIndex == costume)) return;
		db.Updateable<CostumeInfoDao>().SetColumns(x => x.UseChar == (long?)null).Where(x => x.Uid == uid && x.UseChar == (long?)ch).ExecuteCommand();
		db.Updateable<CostumeInfoDao>().SetColumns(x => x.UseChar == (long?)ch).Where(x => x.InvenIndex == costume).ExecuteCommand();
		db.Updateable<CharInfoDao>().SetColumns(x => x.UseCostume == costume).Where(x => x.Uid == uid && x.InvenIndex == ch).ExecuteCommand();
	}

	private static void SetEquips(ISqlSugarClient db, long uid, long ch, PresetDeckDBInfo d)
	{
		List<long> wanted = d.EquipInfo.Select(x => x.EquipInvenIndex).Where(x => x > 0).ToList();
		db.Updateable<EquipInfoDao>().SetColumns(x => x.UseChar == 0).Where(x => x.Uid == uid && x.UseChar == ch).ExecuteCommand();
		foreach (EquipInfoDao e in db.Queryable<EquipInfoDao>().Where(x => x.Uid == uid && wanted.Contains(x.InvenIndex)).ToList().GroupBy(x => x.SlotType).Select(g => g.First()))
		{
			e.UseChar = ch;
			e.InStorage = 0;
			db.Updateable(e).UpdateColumns(x => new { x.UseChar, x.InStorage }).ExecuteCommand();
		}
	}
}
