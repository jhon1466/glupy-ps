using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameLifeActionService : IBatchEndpointService
{
	GameActionResult LifeActionInfo(string data, string uid);

	GameActionResult LifeActionBattleEnter(string data, string uid);

	GameActionResult LifeActionBattleEnd(string data, string uid);

	GameActionResult LifeActionAbortedReward(string data, string uid);

	GameActionResult LifeActionArtifactEquip(string data, string uid);

	GameActionResult LifeActionArtifactUnequip(string data, string uid);

	GameActionResult LifeActionArtifactSwap(string data, string uid);

	GameActionResult LifeActionArtifactLock(string data, string uid);

	GameActionResult LifeActionArtifactUpgrade(string data, string uid);

	GameActionResult LifeActionArtifactCombine(string data, string uid);

	GameActionResult LifeActionArtifactSplit(string data, string uid);

	GameActionResult LifeActionSkillUpgrade(string data, string uid);
}
