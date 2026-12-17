using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

public static class ItemDesignManager
{
	private static readonly Dictionary<(int Type, int Id), int> NameTextIds = Load();

	public static string GetName(ItemInfoType type, int id, string language = "zh-CN")
	{
		return GetName((int)type, id, language);
	}

	public static string GetName(int type, int id, string language = "zh-CN")
	{
		if (!NameTextIds.TryGetValue((type, id), out var value))
		{
			return $"ID:{id}";
		}
		return NameTextManager.GetText(value, language);
	}

	public static IEnumerable<(int Type, int Id, string Name)> Search(string query, int limit, string language = "zh-CN", int? type = null)
	{
		return (from x in NameTextIds
			where !type.HasValue || x.Key.Type == type.Value
			select (Type: x.Key.Type, Id: x.Key.Id, Name: NameTextManager.GetText(x.Value, language)) into x
			where x.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
			select x).Take(Math.Clamp(limit, 1, 100));
	}

	private static Dictionary<(int Type, int Id), int> Load()
	{
		Dictionary<(int, int), int> dictionary = new Dictionary<(int, int), int>();
		Add(dictionary, 8, DesignDbHelper.LoadFromCommon<ResourceTable>("ResourceTable", ResourceTable.Parser), (ResourceTable x) => (Id: x.Id, TextId: x.ItemNameTextId));
		Add(dictionary, 5, DesignDbHelper.LoadFromCommon<FoodTable>("FoodTable", FoodTable.Parser), (FoodTable x) => (Id: x.Id, TextId: x.ItemNameTextId));
		Add(dictionary, 13, DesignDbHelper.LoadFromCommon<QuestItemTable>("QuestItemTable", QuestItemTable.Parser), (QuestItemTable x) => (Id: x.Id, TextId: x.ItemNameTextId));
		Add(dictionary, 14, DesignDbHelper.LoadFromCommon<UseItemTable>("UseItemTable", UseItemTable.Parser), (UseItemTable x) => (Id: x.Id, TextId: x.ItemNameTextId));
		Add(dictionary, 17, DesignDbHelper.LoadFromCommon<CollectionTable>("CollectionTable", CollectionTable.Parser), (CollectionTable x) => (Id: x.Id, TextId: x.ItemNameTextId));
		Add(dictionary, 29, DesignDbHelper.LoadFromCommon<InstantUseItemTable>("InstantUseItemTable", InstantUseItemTable.Parser), (InstantUseItemTable x) => (Id: x.Id, TextId: x.ItemNameTextId));
		Add(dictionary, 1, DesignDbHelper.LoadFromCommon<CurrencyTable>("CurrencyTable", CurrencyTable.Parser), (CurrencyTable x) => (Id: x.Id, TextId: x.ItemNameTextId));
		Add(dictionary, 9, DesignDbHelper.LoadFromCommon<RandomBoxTable>("RandomBoxTable", RandomBoxTable.Parser), (RandomBoxTable x) => (Id: x.Id, TextId: x.ItemNameRandomBoxTextId));
		return dictionary;
	}

	private static void Add<T>(Dictionary<(int, int), int> target, int type, IEnumerable<T> rows, Func<T, (int Id, int TextId)> selector)
	{
		foreach (T row in rows)
		{
			(int, int) tuple = selector(row);
			if (tuple.Item2 != 0)
			{
				target[(type, tuple.Item1)] = tuple.Item2;
			}
		}
	}
}
