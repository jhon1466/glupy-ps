using Bd2.Server.Common.Proto.Net;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameFishingInfoService : IBatchEndpointService
{
	GameActionResult FishingItemInfo(string data, string uid);

	GameActionResult FishingInfo(string data, string uid);

	GameActionResult FishingCollectionInfo(string data, string uid);

	GameActionResult FishingTrapInfo(string data, string uid);

	GameActionResult FishingUserInfo(string data, string uid);

	GameActionResult FishingMultiRoomInfo(string data, string uid);

	GameActionResult FishingVoyageStart(string data, string uid);

	GameActionResult FishingVoyageEnd(string data, string uid);

	GameActionResult FishingCasting(string data, string uid);

	GameActionResult FishingBiteStart(string data, string uid);

	GameActionResult FishingBiteStartCheat(string data, string uid);

	GameActionResult FishingBiteFishHpUpdate(string data, string uid);

	GameActionResult FishingBiteFishStaminaUpdate(string data, string uid);

	GameActionResult FishingBiteEnd(string data, string uid);

	GameActionResult FishingFishAuto(string data, string uid);

	GameActionResult FishingBaitUse(string data, string uid);

	GameActionResult FishingRodSet(string data, string uid);

	GameActionResult FishingMapBuy(string data, string uid);

	GameActionResult FishingBoatUpgrade(string data, string uid);

	GameActionResult FishingBoatSkinBuy(string data, string uid);

	GameActionResult FishingBoatSkinSet(string data, string uid);

	GameActionResult FishingTrapCumulativeReward(string data, string uid);

	GameActionResult FishingFishLock(string data, string uid);

	GameActionResult FishingFishInvenSlotAdd(string data, string uid);

	GameActionResult FishingShopBuyInfo(string data, string uid);

	GameActionResult FishingShopBuy(string data, string uid);

	GameActionResult FishingShopSell(string data, string uid);

	FishingInfoDao Load(long uid);

	void FillUser(long uid, UserDBInfo user);
}
