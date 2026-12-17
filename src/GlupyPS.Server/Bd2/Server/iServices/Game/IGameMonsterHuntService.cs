using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameMonsterHuntService : IBatchEndpointService
{
	GameActionResult HuntDispatchStart(string data, string uid);
	GameActionResult HuntDispatchRewardPreview(string data, string uid);
	GameActionResult HuntDispatchEnd(string data, string uid);
	GameActionResult HuntDispatchMulti(string data, string uid);
	GameActionResult HuntingGroundEnter(string data, string uid);
	GameActionResult MonsterHuntChangeTeam(string data, string uid);
	GameActionResult MonsterHuntDeckSave(string data, string uid);
	GameActionResult MonsterHuntPresetInfo(string data, string uid);
	GameActionResult MonsterHuntPresetSave(string data, string uid);
	GameActionResult MonsterHuntPresetInfoChange(string data, string uid);
	GameActionResult MonsterHuntPresetDelete(string data, string uid);
	GameActionResult MonsterHuntPresetSlotAdd(string data, string uid);
	GameActionResult MonsterHuntPresetUse(string data, string uid);
	GameActionResult MonsterHuntQuickBattle(string data, string uid);
	GameActionResult MonsterHuntRankInfo(string data, string uid);
	GameActionResult MonsterHuntSeasonReward(string data, string uid);
}
