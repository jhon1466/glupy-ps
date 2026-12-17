using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGamePvpService : IBatchEndpointService
{
	GameActionResult PvpBattleDeckInfo(string data, string uid);
	GameActionResult PvpBattleDeckSave(string data, string uid);
	GameActionResult PvpBattleMatching(string data, string uid);
	GameActionResult PvpBattleStart(string data, string uid);
	GameActionResult PvpBattleEnd(string data, string uid);
	GameActionResult PvpBattleHistory(string data, string uid);
	GameActionResult PvpBattleHistoryDeckInfo(string data, string uid);
	GameActionResult PvpBattleOnceRewardInfo(string data, string uid);
	GameActionResult PvpBattleRankUserDetail(string data, string uid);
	GameActionResult PvpBattleRanking(string data, string uid);
	GameActionResult PvpBattleReplayInfo(string data, string uid);
	GameActionResult PvpBattleReset(string data, string uid);
	GameActionResult PvpBattleReward(string data, string uid);
	GameActionResult PvpContentsItemRenew(string data, string uid);
	GameActionResult PvpPresetInfo(string data, string uid);
	GameActionResult PvpPresetSave(string data, string uid);
	GameActionResult PvpPresetInfoChange(string data, string uid);
	GameActionResult PvpPresetDelete(string data, string uid);
	GameActionResult PvpPresetSlotAdd(string data, string uid);
	GameActionResult PvpSeasonReward(string data, string uid);
	GameActionResult TotalWarContentsItemRenew(string data, string uid);
	GameActionResult TotalWarDeckPresetSlotAdd(string data, string uid);
	GameActionResult TotalWarEquipSave(string data, string uid);
	GameActionResult TotalWarPresetDelete(string data, string uid);
	GameActionResult TotalWarPresetInfoChange(string data, string uid);
	GameActionResult TotalWarReward(string data, string uid);
}
