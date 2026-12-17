using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameLifeService : IBatchEndpointService
{
	GameActionResult LifeInfo(string data, string uid);

	GameActionResult LifeUserInfo(string data, string uid);

	GameActionResult LifeWorldChoice(string data, string uid);

	GameActionResult LifeWorldChunkExpand(string data, string uid);

	GameActionResult LifeWorldObjectPlaceSave(string data, string uid);

	GameActionResult LifeWorldObjectUnplaceSave(string data, string uid);

	GameActionResult LifeWorldObjectPositionSave(string data, string uid);

	GameActionResult LifeWorldObjectPositionDeltaSave(string data, string uid);

	GameActionResult LifeWorldObjectStatusSave(string data, string uid);

	GameActionResult LifeWorldObjectDecoSave(string data, string uid);

	GameActionResult LifeWorldObjectBuildCompleted(string data, string uid);

	GameActionResult LifeWorldObjectGathering(string data, string uid);

	GameActionResult LifeSeeding(string data, string uid);

	GameActionResult LifeStatSave(string data, string uid);

	GameActionResult LifeToolUpgrade(string data, string uid);

	GameActionResult LifeCooking(string data, string uid);

	GameActionResult LifeCrafting(string data, string uid);

	GameActionResult LifeEatFood(string data, string uid);

	GameActionResult LifeShopBuyInfo(string data, string uid);

	GameActionResult LifeShopBuy(string data, string uid);

	GameActionResult LifeShopSell(string data, string uid);

	GameActionResult LifeCitizenRecruit(string data, string uid);

	GameActionResult LifeCitizenAvatarSave(string data, string uid);

	GameActionResult LifeHelperGacha(string data, string uid);

	GameActionResult LifeHelperGachaDelete(string data, string uid);

	GameActionResult LifeHelperRecruit(string data, string uid);

	GameActionResult LifeHelperFire(string data, string uid);

	GameActionResult LifeHelperReName(string data, string uid);

	GameActionResult LifeHelperAssign(string data, string uid);

	GameActionResult LifeHelperReconnect(string data, string uid);

	GameActionResult LifeHelperRewardInfo(string data, string uid);

	GameActionResult LifeHelperReward(string data, string uid);

	GameActionResult LifeCheatBuildComplete(string data, string uid);

	GameActionResult LifeCheatGrowth(string data, string uid);

	GameActionResult LifeCheatRegen(string data, string uid);

	long LifeCoin(long uid);
}
