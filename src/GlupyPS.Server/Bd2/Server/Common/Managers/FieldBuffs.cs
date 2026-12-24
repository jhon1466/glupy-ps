using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.DAO.Game;
using Bd2.Server.Services.Game;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

// Objetos del mapa con efecto (jarras de curación, velocidad): su grupo apunta a FieldBuffTable con buffId.
public static class FieldBuffs
{
	private const int HealPoints = 2, HealRatio = 3, DamagePoints = 4, DamageRatio = 5; // FieldBuffTable.buffType

	// Grupo del objeto (FieldRewardObjectGroupTable: 1=buffId, 9=resetType, 10=rewardGroupId).
	// El cliente puede mandar el grupo vacío: se saca del propio objeto (FieldRewardObjectTable, campo 3).
	public static Dictionary<int, long> ObjectGroup(int packId, int groupId, int objectId)
	{
		Dictionary<int, long> group = PackRaw.Row(packId, "FieldRewardObjectGroupTable", groupId);
		if (group != null) return group;
		int own = (int)PackRaw.Get(PackRaw.Row(packId, "FieldRewardObjectTable", objectId), 3);
		return own > 0 ? PackRaw.Row(packId, "FieldRewardObjectGroupTable", own) : null;
	}

	// Con efecto y sin periodo de reinicio: el juego no lo recuerda como recogido.
	public static bool IsReusable(int packId, int groupId, int objectId)
	{
		Dictionary<int, long> group = ObjectGroup(packId, groupId, objectId);
		return PackRaw.Get(group, 1) > 0 && PackRaw.Get(group, 9) == 0 && PackRaw.Get(group, 10) == 0;
	}

	// Aplica el efecto y rellena la respuesta: el juego necesita fieldBuffInfo para mostrarlo y charInfo con la vida nueva.
	public static void Apply(ISqlSugarClient db, long uid, int buffId, FieldObjectRewardResponse res)
	{
		D.FieldBuffTable buff = DesignCache.Get("FieldBuffTable", D.FieldBuffTable.Parser).FirstOrDefault(x => x.Id == buffId);
		if (buff == null) return;
		res.FieldBuffInfo.Add(new FieldBuffDBInfo
		{
			BuffId = buffId,
			BuffCount = 1,
			EndTime = (long)buff.BuffTime // el juego lo usa como segundos que quedan, no como fecha
		});
		int type = (int)buff.BuffType;
		if (type < HealPoints || type > DamageRatio) return;
		foreach (CharInfoDao ch in Targets(db, uid, (int)buff.TargetType))
		{
			long max = CharHp.Max(db, ch);
			// Igual que el juego: el porcentaje va sobre la vida máxima, sin decimales.
			long amount = type is HealRatio or DamageRatio ? (long)Math.Truncate((decimal)max * (decimal)buff.Value) : (long)buff.Value;
			ch.Hp = Math.Clamp(type is HealPoints or HealRatio ? ch.Hp + amount : ch.Hp - amount, 0, max);
			db.Updateable(ch).UpdateColumns(x => new { x.Hp }).ExecuteCommand();
			res.CharInfo.Add(GameCharExtraService.ToCharDb(ch));
		}
	}

	// targetType: 0 = quien va delante, 1 = equipo de campo, 2 = equipo de combate.
	private static List<CharInfoDao> Targets(ISqlSugarClient db, long uid, int target)
	{
		List<long> combat = db.Queryable<DeckInfoDao>().Where(x => x.Uid == uid).OrderBy(x => x.Sequence).Select(x => x.CharInvenIndex).ToList();
		List<long> ids = target == 2 ? combat : db.Queryable<FieldDeckInfoDao>().Where(x => x.Uid == uid).OrderBy(x => x.Sequence).Select(x => x.CharInvenIndex).ToList();
		if (ids.Count == 0) ids = combat;
		if (target == 0) ids = ids.Take(1).ToList();
		return db.Queryable<CharInfoDao>().Where(x => x.Uid == uid && ids.Contains(x.InvenIndex)).ToList();
	}
}
