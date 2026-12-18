using System;
using System.Linq;
using Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

public static class InventoryItemResolver
{
	private static readonly System.Lazy<System.Collections.Generic.HashSet<int>> MyRoomItemIds = new System.Lazy<System.Collections.Generic.HashSet<int>>(() => System.Linq.Enumerable.ToHashSet(System.Linq.Enumerable.Select(Bd2.Server.Common.DB.DesignDbHelper.LoadRawFromCommon("MyRoomItemTable"), (r) => checked((int)r.Id))));

	public static bool IsPlayerCostume(int id)
	{
		return Resolve(11, id).Category == InventoryItemCategory.PlayerCostume;
	}

	public static bool IsBossCostume(int id)
	{
		return Resolve(11, id).Category == InventoryItemCategory.BossCostume;
	}

	public static InventoryItemResolution Resolve(int type, int id, string language = "zh-CN")
	{
		if (id <= 0)
		{
			return Invalid(type, id, "ID: " + id);
		}
		switch (type)
		{
		case 11:
		{
			CostumeTable costume = CostumeManager.GetCostume(id);
			if (costume == null)
			{
				return Invalid(type, id, "ID: " + id);
			}
			CharTable charTable = CharManager.GetAll().FirstOrDefault((CharTable x) => x.Type == 0 && x.UniqueCharId == costume.UseUniqueCharId && x.DefaultCostumeId > 0);
			string text = NameTextManager.GetText(costume.CostumeNameTextId, language);
			if (charTable == null)
			{
				return new InventoryItemResolution(IsValid: true, type, id, InventoryItemCategory.BossCostume, text, "CostumeTable", CanEnterNormalBag: false, IsUnlockCredential: false);
			}
			return new InventoryItemResolution(IsValid: true, type, id, InventoryItemCategory.PlayerCostume, CharManager.GetDisplayName(charTable) + " / " + text, "CostumeTable", CanEnterNormalBag: false, IsUnlockCredential: false);
		}
		case 19:
			return new InventoryItemResolution(IsValid: true, type, id, InventoryItemCategory.ContentTicket, ItemDesignManager.GetName(type, id, language), "ContentOpenTable", CanEnterNormalBag: false, IsUnlockCredential: true);
		case 10:
			try
			{
				EquipmentTable equipmentById = EquipmentManager.GetEquipmentById(id);
				return new InventoryItemResolution(equipmentById != null, type, id, InventoryItemCategory.Equipment, $"ID:{id}", "EquipmentTable", CanEnterNormalBag: false, IsUnlockCredential: false);
			}
			catch (InvalidOperationException)
			{
				return Invalid(type, id, "ID: " + id);
			}
		case 27:
		{
			// MyRoom furniture: lives in MyRoomItemTable, not ItemDesignTable, so the default
			// name lookup rejected it and quest rewards of furniture were lost.
			bool exists = MyRoomItemIds.Value.Contains(id);
			return new InventoryItemResolution(exists, type, id, exists ? InventoryItemCategory.StackableItem : InventoryItemCategory.Unknown, ItemDesignManager.GetName(type, id, language), "MyRoomItemTable", exists, IsUnlockCredential: false);
		}
		case 25:
			return new InventoryItemResolution(IsValid: true, type, id, InventoryItemCategory.LobbyInteractionTicket, ItemDesignManager.GetName(type, id, language), "LobbySettingItemTable", CanEnterNormalBag: false, IsUnlockCredential: true);
		case 1:
		case 2:
		case 3:
		case 4:
			return new InventoryItemResolution(IsValid: true, type, id, InventoryItemCategory.Currency, ItemDesignManager.GetName(type, id, language), "CurrencyTable", CanEnterNormalBag: false, IsUnlockCredential: false);
		default:
		{
			string name = ItemDesignManager.GetName(type, id, language);
			bool isValid = !name.StartsWith("ID:", StringComparison.Ordinal);
			bool flag = type == 5 || type == 8 || type == 9 || type == 13 || type == 14 || type == 27;
			return new InventoryItemResolution(isValid, type, id, flag ? InventoryItemCategory.StackableItem : InventoryItemCategory.Unknown, name, "ItemDesignTable", flag, IsUnlockCredential: false);
		}
		}
	}

	private static InventoryItemResolution Invalid(int type, int id, string name)
	{
		return new InventoryItemResolution(IsValid: false, type, id, InventoryItemCategory.Unknown, name, "", CanEnterNormalBag: false, IsUnlockCredential: false);
	}
}
