using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameEvilCastleService : IBatchEndpointService
{
	GameActionResult EvilCastleRogueLikeInfo(string data, string uid);

	GameActionResult EvilCastleRogueLikeAllUserScoreInfo(string data, string uid);

	GameActionResult EvilCastleRogueLikeEnter(string data, string uid);

	GameActionResult EvilCastleRogueLikeRewardReRoll(string data, string uid);

	GameActionResult EvilCastleRogueLikeSelectReward(string data, string uid);

	GameActionResult EvilCastleRogueLikeMoveFloor(string data, string uid);

	GameActionResult EvilCastleRogueLikeRoomEnter(string data, string uid);

	GameActionResult EvilCastleRogueLikeBattleEndPreview(string data, string uid);

	GameActionResult EvilCastleRogueLikeBattleSkip(string data, string uid);

	GameActionResult EvilCastleRogueLikeDeckSave(string data, string uid);

	GameActionResult EvilCastleRogueLikeBattleCharChange(string data, string uid);

	GameActionResult EvilCastleRogueLikeCharRevival(string data, string uid);

	GameActionResult EvilCastleRogueLikeCostumeUpgrade(string data, string uid);

	GameActionResult EvilCastleRogueLikeCostumeBurstUpgrade(string data, string uid);

	GameActionResult EvilCastleRogueLikeRelicMix(string data, string uid);

	GameActionResult EvilCastleRogueLikeShopBuy(string data, string uid);

	GameActionResult EvilCastleRogueLikeShopReRoll(string data, string uid);

	GameActionResult EvilCastleRogueLikeShopExit(string data, string uid);

	GameActionResult EvilCastleRogueLikeEventSelect(string data, string uid);

	GameActionResult EvilCastleRogueLikeEventChoice(string data, string uid);

	GameActionResult EvilCastleRogueLikeEditEvent(string data, string uid);

	GameActionResult EvilCastleRogueLikeGiveUpInfo(string data, string uid);

	GameActionResult EvilCastleRogueLikeGiveUp(string data, string uid);

	GameActionResult EvilCastleRogueLikeGrowth(string data, string uid);

	GameActionResult EvilCastleRogueLikeQuickBattle(string data, string uid);

	GameActionResult EvilCastleRogueLikeRankInfo(string data, string uid);

	GameActionResult EvilCastleRogueLikeSeasonReward(string data, string uid);

	GameActionResult EvilCastleInfo(string data, string uid);

	GameActionResult EvilCastlePing(string data, string uid);

	GameActionResult EvilCastleGiveUp(string data, string uid);

	GameActionResult EvilCastleStageClearReward(string data, string uid);

	GameActionResult EvilCastleRankingInfo(string data, string uid);

	GameActionResult EvilCastleStageRankingInfo(string data, string uid);

	GameActionResult EvilCastleDailyRewardState(string data, string uid);

	GameActionResult EvilCastleDailyReward(string data, string uid);
}
