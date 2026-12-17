using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Net;
using Google.Protobuf;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

// Entrega recompensas tal como vienen en las tablas del juego (listas type/id/count o un RewardGroup).
public static class TableReward
{
	private static readonly Random Rng = new Random();

	public static List<T> T<T>(string table, MessageParser<T> parser) where T : IMessage<T>
	{
		return DesignCache.Get(table, parser);
	}

	public static int Give(ISqlSugarClient db, long uid, IList<int> types, IList<int> ids, IList<int> counts, RewardDBInfoBundle bundle, int times = 1)
	{
		int n = 0;
		for (int i = 0; i < types.Count; i++)
		{
			int c = (i < counts.Count ? counts[i] : 0) * times;
			if (types[i] == 0 || c <= 0)
			{
				continue;
			}
			InventoryOps.GrantReward(db, uid, types[i], i < ids.Count ? ids[i] : 0, c, bundle);
			n++;
		}
		return n;
	}

	public static int Give(ISqlSugarClient db, long uid, int type, int id, int count, RewardDBInfoBundle bundle, int times = 1)
	{
		return Give(db, uid, new[] { type }, new[] { id }, new[] { count }, bundle, times);
	}

	// RewardGroupTable: dropType 1 = todo; otro = sorteo por ratio, dropCount veces.
	public static void Group(ISqlSugarClient db, long uid, int groupId, RewardDBInfoBundle bundle, int times = 1)
	{
		D.RewardGroupTable g = T("RewardGroupTable", D.RewardGroupTable.Parser).FirstOrDefault(x => x.Id == groupId);
		if (g == null)
		{
			return;
		}
		for (int t = 0; t < Math.Max(1, times); t++)
		{
			if (g.DropType == 1)
			{
				Give(db, uid, g.ItemType, g.ItemId, g.ItemCount, bundle);
				continue;
			}
			for (int d = 0; d < Math.Max(1, g.DropCount); d++)
			{
				int i = Pick(g.Ratio);
				if (i >= 0)
				{
					Give(db, uid, g.ItemType[i], g.ItemId[i], g.ItemCount[i], bundle);
				}
			}
		}
	}

	public static int Pick(IList<int> weights)
	{
		long total = weights.Sum(x => (long)Math.Max(0, x));
		if (total <= 0)
		{
			return weights.Count > 0 ? 0 : -1;
		}
		long r = (long)(Rng.NextDouble() * total);
		for (int i = 0; i < weights.Count; i++)
		{
			r -= Math.Max(0, weights[i]);
			if (r < 0)
			{
				return i;
			}
		}
		return weights.Count - 1;
	}

	public static int Between(int min, int max)
	{
		return max <= min ? min : Rng.Next(min, max + 1);
	}
}
