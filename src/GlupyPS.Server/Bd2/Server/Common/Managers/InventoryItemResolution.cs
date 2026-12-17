namespace Bd2.Server.Common.Managers;

public sealed record InventoryItemResolution(bool IsValid, int RequestedType, int ItemId, InventoryItemCategory Category, string Name, string DesignTable, bool CanEnterNormalBag, bool IsUnlockCredential);
