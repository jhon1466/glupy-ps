using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameFriendService : IBatchEndpointService
{
	GameActionResult FriendSend(string data, string uid);
	GameActionResult FriendSendList(string data, string uid);
	GameActionResult FriendSendRemove(string data, string uid);
	GameActionResult FriendReceiveList(string data, string uid);
	GameActionResult FriendAccept(string data, string uid);
	GameActionResult FriendRefuse(string data, string uid);
	GameActionResult FriendRemove(string data, string uid);
	GameActionResult FriendSearch(string data, string uid);
	GameActionResult FriendRecommend(string data, string uid);
}
