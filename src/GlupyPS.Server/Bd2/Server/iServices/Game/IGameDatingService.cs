using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameDatingService : IBatchEndpointService
{
	GameActionResult DatingApBuy(string data, string uid);
	GameActionResult DatingEpisodeClear(string data, string uid);
	GameActionResult DatingMessageUpdate(string data, string uid);
	GameActionResult DatingMessageReward(string data, string uid);
}
