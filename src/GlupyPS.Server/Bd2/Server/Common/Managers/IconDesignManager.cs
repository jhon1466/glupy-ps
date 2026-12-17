using System;
using System.Collections.Generic;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

public static class IconDesignManager
{
	private static readonly Lazy<IconStore> Store = new(Load);

	private sealed class IconStore
	{
		public Dictionary<int, (string Icon, string Face)> Costumes { get; } = new();
		public Dictionary<int, string> Equips { get; } = new();
		public Dictionary<(int Type, int Id), string> Items { get; } = new();
	}

	private static IconStore Load()
	{
		var s = new IconStore();
		try
		{
			foreach (var d in DesignDbHelper.LoadFromCommon("CostumeDesignTable", CostumeDesignTable.Parser))
			{
				string icon = !string.IsNullOrWhiteSpace(d.IconSpriteName) ? d.IconSpriteName : d.FaceIconName ?? "";
				string face = !string.IsNullOrWhiteSpace(d.InventoryIllustName) ? d.InventoryIllustName : icon;
				if (string.IsNullOrWhiteSpace(icon) && string.IsNullOrWhiteSpace(face)) continue;
				if (d.CostumeId != 0 && !s.Costumes.ContainsKey(d.CostumeId))
					s.Costumes[d.CostumeId] = (icon, face);
				if (d.Id != 0 && !s.Costumes.ContainsKey(d.Id))
					s.Costumes[d.Id] = (icon, face);
			}
		}
		catch { }

		try
		{
			foreach (var e in DesignDbHelper.LoadFromCommon("EquipmentTable", EquipmentTable.Parser))
				if (e.Id != 0 && !string.IsNullOrWhiteSpace(e.IconSpriteName))
					s.Equips[e.Id] = e.IconSpriteName;
		}
		catch { }

		AddItems(s.Items, 8, "ResourceTable", ResourceTable.Parser, x => (x.Id, x.IconSpriteName));
		AddItems(s.Items, 5, "FoodTable", FoodTable.Parser, x => (x.Id, x.IconSpriteName));
		AddItems(s.Items, 13, "QuestItemTable", QuestItemTable.Parser, x => (x.Id, x.IconSpriteName));
		AddItems(s.Items, 14, "UseItemTable", UseItemTable.Parser, x => (x.Id, x.IconSpriteName));
		AddItems(s.Items, 17, "CollectionTable", CollectionTable.Parser, x => (x.Id, x.IconSpriteName));
		AddItems(s.Items, 29, "InstantUseItemTable", InstantUseItemTable.Parser, x => (x.Id, x.ItemSpriteName));
		AddItems(s.Items, 1, "CurrencyTable", CurrencyTable.Parser, x => (x.Id, !string.IsNullOrWhiteSpace(x.IconSpriteNameSmall) ? x.IconSpriteNameSmall : x.IconSpriteNameLarge));
		AddItems(s.Items, 9, "RandomBoxTable", RandomBoxTable.Parser, x => (x.Id, x.IconSpriteName));
		return s;
	}

	private static void AddItems<T>(
		Dictionary<(int, int), string> target,
		int type,
		string tableName,
		Google.Protobuf.MessageParser<T> parser,
		Func<T, (int Id, string Sprite)> selector) where T : Google.Protobuf.IMessage<T>
	{
		try
		{
			foreach (var row in DesignDbHelper.LoadFromCommon(tableName, parser))
			{
				var (id, sprite) = selector(row);
				if (id != 0 && !string.IsNullOrWhiteSpace(sprite))
					target[(type, id)] = sprite;
			}
		}
		catch { }
	}

	public static string GetCostumeIcon(int costumeId) =>
		Store.Value.Costumes.TryGetValue(costumeId, out var v) ? v.Icon : "";

	public static string GetCostumeFace(int costumeId) =>
		Store.Value.Costumes.TryGetValue(costumeId, out var v) ? v.Face : "";

	public static string GetCharIcon(int charId)
	{
		CharTable? ch = CharManager.GetCharData(charId);
		if (ch == null) return "";
		if (ch.DefaultCostumeId > 0)
		{
			string icon = GetCostumeIcon(ch.DefaultCostumeId);
			if (!string.IsNullOrEmpty(icon)) return icon;
		}
		foreach (var c in CostumeManager.GetAll())
		{
			if (c.UseUniqueCharId == ch.UniqueCharId)
			{
				string icon = GetCostumeIcon(c.Id);
				if (!string.IsNullOrEmpty(icon)) return icon;
			}
		}
		return "";
	}

	public static string GetCharFace(int charId)
	{
		CharTable? ch = CharManager.GetCharData(charId);
		if (ch == null) return "";
		if (ch.DefaultCostumeId > 0)
		{
			string face = GetCostumeFace(ch.DefaultCostumeId);
			if (!string.IsNullOrEmpty(face)) return face;
		}
		return GetCharIcon(charId);
	}

	public static string GetEquipmentIcon(int equipId) =>
		Store.Value.Equips.TryGetValue(equipId, out var v) ? v : "";

	public static string GetItemIcon(int type, int id)
	{
		if (type == 11) return GetCostumeIcon(id);
		if (type == 10) return GetEquipmentIcon(id);
		return Store.Value.Items.TryGetValue((type, id), out var v) ? v : "";
	}
}
