using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameWorldQuestService : IBatchEndpointService
{
	GameActionResult FieldEventSpawnStart(string data, string uid);
	GameActionResult FieldEventSpawnReward(string data, string uid);
	GameActionResult FieldMonsterDamage(string data, string uid);
	GameActionResult FieldMonsterReward(string data, string uid);
	GameActionResult FieldObjectPreview(string data, string uid);
	GameActionResult FieldObjectResearch(string data, string uid);
	GameActionResult FieldObjectRespawn(string data, string uid);
	GameActionResult FieldObjectRewardList(string data, string uid);
	GameActionResult InteractionTrigger(string data, string uid);
	GameActionResult Overwhelm(string data, string uid);
	GameActionResult PackDetailInfo(string data, string uid);
	GameActionResult PackEventStoryClear(string data, string uid);
	GameActionResult PackEventStoryReplayClear(string data, string uid);
	GameActionResult PackRewardObjectCount(string data, string uid);
	GameActionResult PackSubQuestClearInfo(string data, string uid);
	GameActionResult PackSummaryInfoList(string data, string uid);
	GameActionResult QuestInfo(string data, string uid);
	GameActionResult QuestGiveUp(string data, string uid);
	GameActionResult QuestImmortalReset(string data, string uid);
	GameActionResult QuestRetryBattleSkipSave(string data, string uid);
	GameActionResult SkyWayEnter(string data, string uid);
	GameActionResult DispatchReward(string data, string uid);
	GameActionResult BackgroundBattleRun(string data, string uid);
	GameActionResult BackgroundBattleStatus(string data, string uid);
	GameActionResult BackgroundBattleCancel(string data, string uid);
	GameActionResult QuickBattle(string data, string uid);
	GameActionResult PopularEquipInfo(string data, string uid);
	GameActionResult RecommendDeckInfo(string data, string uid);
	GameActionResult RecommendDeckUserOptionSave(string data, string uid);
}
