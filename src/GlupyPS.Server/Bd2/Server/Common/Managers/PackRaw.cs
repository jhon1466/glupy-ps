using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using Bd2.Server.Common.DB;

namespace Bd2.Server.Common.Managers;

// Tablas de mapa (packN_v1.db) para las que el servidor no tiene decodificador: se leen los campos por número.
// FieldRewardObjectGroupTable: 5=id, 10=rewardGroupId. FieldResearchObjectTable: 5=id, 14=count, 15=itemId, 16=itemType.
public static class PackRaw
{
	private static readonly ConcurrentDictionary<string, Dictionary<int, Dictionary<int, long>>> Cache = new ConcurrentDictionary<string, Dictionary<int, Dictionary<int, long>>>();

	public static Dictionary<int, long> Row(int packId, string table, int id)
	{
		Dictionary<int, Dictionary<int, long>> t = Cache.GetOrAdd(packId + ":" + table, _ => Load(packId, table));
		return t.TryGetValue(id, out Dictionary<int, long> r) ? r : null;
	}

	public static long Get(Dictionary<int, long> row, int field)
	{
		return row != null && row.TryGetValue(field, out long v) ? v : 0;
	}

	// Premio de un monstruo de campo. FieldMonsterTable ganó un campo en la 2.41 y la clase generada lo lee corrido:
	// 27=cantidad, 28=objeto, 29=tipo.
	public static (int type, int id, int count) FieldMonsterReward(int packId, int monsterId)
	{
		Dictionary<int, long> m = packId == 0 ? null : Row(packId, "FieldMonsterTable", monsterId);
		return ((int)Get(m, 29), (int)Get(m, 28), (int)Get(m, 27));
	}

	private static Dictionary<int, Dictionary<int, long>> Load(int packId, string table)
	{
		Dictionary<int, Dictionary<int, long>> result = new Dictionary<int, Dictionary<int, long>>();
		string path = DesignDbHelper.GetPackDbPath(packId);
		if (!File.Exists(path))
		{
			return result;
		}
		try
		{
			using SQLiteConnection con = new SQLiteConnection("Data Source=" + path + ";Read Only=True");
			con.Open();
			using SQLiteCommand cmd = new SQLiteCommand("SELECT id, ProtoBuf FROM [" + table + "]", con);
			using SQLiteDataReader rd = cmd.ExecuteReader();
			while (rd.Read())
			{
				result[Convert.ToInt32(rd["id"])] = Decode((byte[])rd["ProtoBuf"]);
			}
		}
		catch (Exception)
		{
		}
		return result;
	}

	private static Dictionary<int, long> Decode(byte[] b)
	{
		Dictionary<int, long> d = new Dictionary<int, long>();
		int i = 0;
		while (i < b.Length)
		{
			long key = Varint(b, ref i);
			int field = (int)(key >> 3);
			int wire = (int)(key & 7);
			if (wire == 0)
			{
				d[field] = Varint(b, ref i);
			}
			else if (wire == 2)
			{
				int len = (int)Varint(b, ref i); // en dos pasos: "i += Varint(ref i)" usa el i de antes de leer la longitud
				i += len;
			}
			else if (wire == 5)
			{
				d[field] = BitConverter.ToInt32(b, i);
				i += 4;
			}
			else if (wire == 1)
			{
				d[field] = BitConverter.ToInt64(b, i);
				i += 8;
			}
			else
			{
				break;
			}
		}
		return d;
	}

	private static long Varint(byte[] b, ref int i)
	{
		long r = 0;
		int s = 0;
		while (i < b.Length)
		{
			byte x = b[i++];
			r |= (long)(x & 0x7F) << s;
			s += 7;
			if (x < 0x80)
			{
				break;
			}
		}
		return r;
	}
}
