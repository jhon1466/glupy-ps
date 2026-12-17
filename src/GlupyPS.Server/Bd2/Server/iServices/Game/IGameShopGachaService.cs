using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameShopGachaService : IBatchEndpointService
{
	GameActionResult ShopOpen(string data, string uid);
	GameActionResult ShopInfo(string data, string uid);
	GameActionResult ShopBuy(string data, string uid);
	GameActionResult ShopSell(string data, string uid);
	GameActionResult ShopFavoriteSave(string data, string uid);
	GameActionResult ShopFavoriteMigration(string data, string uid);
	GameActionResult ShopReputationInfo(string data, string uid);
	GameActionResult ReputationInfo(string data, string uid);
	GameActionResult CashShopPurchaseCountInfo(string data, string uid);
	GameActionResult CashShopBuy(string data, string uid);
	GameActionResult CashBonusReward(string data, string uid);
	GameActionResult ClearPackageReward(string data, string uid);
	GameActionResult CustomPackageSelectionInfo(string data, string uid);
	GameActionResult CustomPackageSelectionSave(string data, string uid);
	GameActionResult GachaLog(string data, string uid);
	GameActionResult GachaMultiBuy(string data, string uid);
	GameActionResult GachaBuyPreview(string data, string uid);
	GameActionResult GachaBuyPreviewLock(string data, string uid);
	GameActionResult GachaPointExchange(string data, string uid);
	GameActionResult GachaPointManualExchange(string data, string uid);
	GameActionResult GachaSelectionSave(string data, string uid);
	GameActionResult MercenaryScout(string data, string uid);
	GameActionResult CookingResearch(string data, string uid);
}
