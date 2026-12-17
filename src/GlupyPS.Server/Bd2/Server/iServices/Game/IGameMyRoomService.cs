using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameMyRoomService : IBatchEndpointService
{
	GameActionResult MyRoomUserInfo(string data, string uid);
	GameActionResult MyRoomExpand(string data, string uid);
	GameActionResult MyRoomSave(string data, string uid);
	GameActionResult MyRoomNameChange(string data, string uid);
	GameActionResult MyRoomHide(string data, string uid);
	GameActionResult MyRoomMove(string data, string uid);
	GameActionResult MyRoomPrimaryChange(string data, string uid);
	GameActionResult MyRoomShareOptionUpdate(string data, string uid);
	GameActionResult MyRoomLike(string data, string uid);
	GameActionResult MyRoomPresetInfo(string data, string uid);
	GameActionResult MyRoomPresetSave(string data, string uid);
	GameActionResult MyRoomPresetNameChange(string data, string uid);
	GameActionResult MyRoomPresetDelete(string data, string uid);
	GameActionResult MyRoomShopInfo(string data, string uid);
	GameActionResult MyRoomShopBuy(string data, string uid);
	GameActionResult MyRoomShopMultiBuy(string data, string uid);
	GameActionResult MyRoomSearchFriend(string data, string uid);
	GameActionResult MyRoomSearchGuild(string data, string uid);
	GameActionResult MyRoomSearchRecommend(string data, string uid);
}
