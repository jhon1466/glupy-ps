using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameCharExtraService : IBatchEndpointService
{
	GameActionResult CharAutoReviveSet(string data, string uid);
	GameActionResult DeckCharAutoRevive(string data, string uid);
	GameActionResult CharExpiry(string data, string uid);
	GameActionResult CharGrowth(string data, string uid);
	GameActionResult CharHealing(string data, string uid);
	GameActionResult CharPartnerReward(string data, string uid);
	GameActionResult CharPartnerStoryReward(string data, string uid);
	GameActionResult CharSpecialScoutBuy(string data, string uid);
	GameActionResult CharSpecialScoutReset(string data, string uid);
	GameActionResult CharVoteFavoriteAdd(string data, string uid);
	GameActionResult CharVoteFavoriteDelete(string data, string uid);
	GameActionResult CharVoteRanking(string data, string uid);
	GameActionResult CharVoteSave(string data, string uid);
	GameActionResult CharVoteSeasonRanking(string data, string uid);
	GameActionResult CharVoteTotalRanking(string data, string uid);
	GameActionResult CostumeAllRounderUpgrade(string data, string uid);
	GameActionResult CostumeBurst(string data, string uid);
	GameActionResult CostumeClear(string data, string uid);
	GameActionResult CostumeSkillPotentialLock(string data, string uid);
	GameActionResult CostumeUpgrade(string data, string uid);
	GameActionResult DeckCostumeSettingSave(string data, string uid);
	GameActionResult TalentSlotSave(string data, string uid);
}
