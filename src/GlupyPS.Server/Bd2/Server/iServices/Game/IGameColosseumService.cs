using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameColosseumService : IBatchEndpointService
{
	GameActionResult ColosseumApBuy(string data, string uid);
	GameActionResult ColosseumBattleCountReset(string data, string uid);
	GameActionResult ColosseumBattleEnd(string data, string uid);
	GameActionResult ColosseumBattleHistory(string data, string uid);
	GameActionResult ColosseumBattleMatching(string data, string uid);
	GameActionResult ColosseumBattleReplayInfo(string data, string uid);
	GameActionResult ColosseumBattleStart(string data, string uid);
	GameActionResult ColosseumBlessInfo(string data, string uid);
	GameActionResult ColosseumBlessSave(string data, string uid);
	GameActionResult ColosseumContentsItemRenew(string data, string uid);
	GameActionResult ColosseumDeckInfo(string data, string uid);
	GameActionResult ColosseumDeckSave(string data, string uid);
	GameActionResult ColosseumPresetDelete(string data, string uid);
	GameActionResult ColosseumPresetInfo(string data, string uid);
	GameActionResult ColosseumPresetInfoChange(string data, string uid);
	GameActionResult ColosseumPresetSave(string data, string uid);
	GameActionResult ColosseumPresetSlotAdd(string data, string uid);
	GameActionResult ColosseumPresetUse(string data, string uid);
	GameActionResult ColosseumPromotionRewardInfo(string data, string uid);
	GameActionResult ColosseumRankDetail(string data, string uid);
	GameActionResult ColosseumRanking(string data, string uid);
	GameActionResult ColosseumSeasonReward(string data, string uid);
}
