using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameIbService : IBatchEndpointService
{
	GameActionResult IbMainInfo(string data, string uid);
	GameActionResult IbDungeonEnter(string data, string uid);
	GameActionResult IbDungeonGiveUp(string data, string uid);
	GameActionResult IbDeckInfo(string data, string uid);
	GameActionResult IbDeckSave(string data, string uid);
	GameActionResult IbItemInfo(string data, string uid);
	GameActionResult IbItemSell(string data, string uid);
	GameActionResult IbItemUpgrade(string data, string uid);
	GameActionResult IbShopInfo(string data, string uid);
	GameActionResult IbShopBuy(string data, string uid);
	GameActionResult IbShopItemReserve(string data, string uid);
	GameActionResult IbShopRefresh(string data, string uid);
	GameActionResult IbStageStart(string data, string uid);
	GameActionResult IbStageEnd(string data, string uid);
}
