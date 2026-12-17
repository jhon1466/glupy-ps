using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameEquipExtraService : IBatchEndpointService
{
	GameActionResult EquipAddSlot(string data, string uid);
	GameActionResult EquipStorageAddSlot(string data, string uid);
	GameActionResult PresetAddSlot(string data, string uid);
	GameActionResult EquipLock(string data, string uid);
	GameActionResult EquipMarkSet(string data, string uid);
	GameActionResult EquipMarkDelete(string data, string uid);
	GameActionResult EquipMainOptChange(string data, string uid);
	GameActionResult EquipStorageInfo(string data, string uid);
	GameActionResult EquipStoragePut(string data, string uid);
	GameActionResult EquipStorageOut(string data, string uid);
	GameActionResult EquipsUse(string data, string uid);
	GameActionResult EquipsClear(string data, string uid);
	GameActionResult PresetUse(string data, string uid);
	GameActionResult EquipPresetSave(string data, string uid);
	GameActionResult EquipPresetNameChange(string data, string uid);
	GameActionResult EquipRankUpgradeBuy(string data, string uid);
	GameActionResult EquipFromMakingToUpgrade(string data, string uid);
	GameActionResult EquipFromMakingToBreak(string data, string uid);
	GameActionResult EquipFromUpgradeToBreak(string data, string uid);
	GameActionResult EquipMakingToBreakAuto(string data, string uid);
	GameActionResult EquipUpgradeToBreakAuto(string data, string uid);
}
