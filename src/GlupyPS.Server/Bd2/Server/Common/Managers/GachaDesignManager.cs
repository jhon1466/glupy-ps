using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Bd2.Server.Common.DB;

namespace Bd2.Server.Common.Managers;

public static class GachaDesignManager
{
	public sealed record GachaGroup(int RowId, int Id, int NameTextId, int Type, int OneTimeGachaId, int TenTimeGachaId, int PickUpItemId, int ScheduleType, int SortId, string BannerImage);

	public static List<GachaGroup> LoadGroups()
	{
		return (from row in DesignDbHelper.LoadRawFromCommon("GachaGroupTable")
			select ParseGroup(row.Id, row.ProtoBuf) into x
			where x.RowId > 0
			select x).ToList();
	}

	public static HashSet<int> LoadGachaIds()
	{
		return (from row in DesignDbHelper.LoadRawFromCommon("GachaTable")
			select ReadIntField(row.ProtoBuf, 9) into x
			where x > 0
			select x).ToHashSet();
	}

	private static GachaGroup ParseGroup(long rowId, byte[] data)
	{
		Dictionary<int, int> values = ReadIntFields(data);
		Dictionary<int, string> values2 = ReadStringFields(data);
		return new GachaGroup(checked((int)rowId), GetInt(values, 18), GetInt(values, 14), GetInt(values, 17), GetInt(values, 24), GetInt(values, 33), GetInt(values, 26), GetInt(values, 28), GetInt(values, 32), GetString(values2, 12));
	}

	private static Dictionary<int, int> ReadIntFields(byte[] data)
	{
		Dictionary<int, int> result = new Dictionary<int, int>();
		ReadFields(data, (int field, int wire, ulong value, string? text) =>
		{
			if (wire == 0 && value <= int.MaxValue)
			{
				result[field] = (int)value;
			}
		});
		return result;
	}

	private static Dictionary<int, string> ReadStringFields(byte[] data)
	{
		Dictionary<int, string> result = new Dictionary<int, string>();
		ReadFields(data, (int field, int wire, ulong value, string? text) =>
		{
			if (wire == 2 && text != null)
			{
				result[field] = text;
			}
		});
		return result;
	}

	private static int ReadIntField(byte[] data, int field)
	{
		Dictionary<int, int> values = ReadIntFields(data);
		return GetInt(values, field);
	}

	private static int GetInt(Dictionary<int, int> values, int field)
	{
		if (!values.TryGetValue(field, out var value))
		{
			return 0;
		}
		return value;
	}

	private static string GetString(Dictionary<int, string> values, int field)
	{
		if (!values.TryGetValue(field, out var value))
		{
			return "";
		}
		return value;
	}

	private static void ReadFields(byte[] data, Action<int, int, ulong, string?> callback)
	{
		int offset = 0;
		while (offset < data.Length)
		{
			ulong num = ReadVarint(data, ref offset);
			int num2 = checked((int)(num >> 3));
			int num3 = (int)(num & 7);
			switch (num3)
			{
			case 0:
				callback(num2, num3, ReadVarint(data, ref offset), null);
				break;
			case 1:
				EnsureAvailable(data, offset, 8);
				offset += 8;
				callback(num2, num3, 0uL, null);
				break;
			case 2:
			{
				int num4 = checked((int)ReadVarint(data, ref offset));
				EnsureAvailable(data, offset, num4);
				callback(num2, num3, 0uL, Encoding.UTF8.GetString(data, offset, num4));
				offset += num4;
				break;
			}
			case 5:
				EnsureAvailable(data, offset, 4);
				offset += 4;
				callback(num2, num3, 0uL, null);
				break;
			default:
				throw new InvalidOperationException($"Unsupported protobuf wire type {num3} for field {num2}.");
			}
		}
	}

	private static ulong ReadVarint(byte[] data, ref int offset)
	{
		ulong num = 0uL;
		int num2 = 0;
		while (offset < data.Length && num2 < 64)
		{
			byte b = data[offset++];
			num |= (ulong)((long)(b & 0x7F) << num2);
			if ((b & 0x80) == 0)
			{
				return num;
			}
			num2 += 7;
		}
		throw new InvalidOperationException("Invalid protobuf varint.");
	}

	private static void EnsureAvailable(byte[] data, int offset, int length)
	{
		if (length < 0 || offset > data.Length - length)
		{
			throw new InvalidOperationException("Invalid protobuf field length.");
		}
	}
}
