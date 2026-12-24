using System;
using System.Collections.Generic;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

public static class PackManager
{
	private static readonly Dictionary<int, PackTable> Packs;

	static PackManager()
	{
		Packs = new Dictionary<int, PackTable>();
		foreach (DesignDbHelper.RawTableRow item in DesignDbHelper.LoadRawFromCommon("PackTable"))
		{
			try
			{
				PackTable packTable = PackTable.Parser.ParseFrom(item.ProtoBuf);
				Packs[(int)((packTable.Id != 0) ? packTable.Id : item.Id)] = packTable;
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[PackManager] skipped PackTable row {item.Id}: {ex.Message}");
			}
		}
	}

	public static PackTable Get(int packId) => Packs.TryGetValue(packId, out PackTable p) ? p : null;

	public static string GetName(int packId, string language = "zh-CN")
	{
		if (!Packs.TryGetValue(packId, out var value))
		{
			return $"Pack {packId}";
		}
		int num = ((value.PackNameTextId != 0) ? value.PackNameTextId : value.PackDescNameTextId);
		string text = ((num == 0) ? "" : NameTextManager.GetText(num, language));
		if (text.StartsWith("#") && num != 0)
		{
			text = LocalTextManager.GetText(num, language);
		}
		if (string.IsNullOrWhiteSpace(text) || text.StartsWith("#"))
		{
			return $"Pack {packId}";
		}
		return text;
	}
}
