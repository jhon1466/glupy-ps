using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameMissionEventService : IBatchEndpointService
{
	GameActionResult AchievementClear(string data, string uid);
	GameActionResult MissionUpdate(string data, string uid);
	GameActionResult MissionClear(string data, string uid);
	GameActionResult MissionSectionReward(string data, string uid);
	GameActionResult DailyChallengeInfo(string data, string uid);
	GameActionResult DailyStoryClear(string data, string uid);
	GameActionResult CommunityReward(string data, string uid);
	GameActionResult MiniPuzzleInfo(string data, string uid);
	GameActionResult MiniPuzzleOpen(string data, string uid);
	GameActionResult MiniPuzzleAllOpen(string data, string uid);
	GameActionResult MiniPuzzleRenew(string data, string uid);
	GameActionResult EventExchangeReward(string data, string uid);
	GameActionResult EventExchangeNextPageOpen(string data, string uid);
	GameActionResult EventReward(string data, string uid);
	GameActionResult FireWorksReward(string data, string uid);
	GameActionResult NpcQuizInfo(string data, string uid);
	GameActionResult NpcQuizClear(string data, string uid);
	GameActionResult SquareRewardInfo(string data, string uid);
	GameActionResult SquareReward(string data, string uid);
	GameActionResult StatueHitInfo(string data, string uid);
	GameActionResult StatueHit(string data, string uid);
	GameActionResult StatueObjectReward(string data, string uid);
	GameActionResult TacticsBingoInfo(string data, string uid);
	GameActionResult TacticsBingoDeckSave(string data, string uid);
	GameActionResult SpineInteractionAchievementSave(string data, string uid);
	GameActionResult SpineInteractionRecordInfo(string data, string uid);
	GameActionResult SpineInteractionRecordDetailInfo(string data, string uid);
	GameActionResult SpineInteractionRecordSave(string data, string uid);
	GameActionResult SpineInteractionRecordNameUpdate(string data, string uid);
	GameActionResult SpineInteractionRecordDataUpdate(string data, string uid);
	GameActionResult SpineInteractionRecordDelete(string data, string uid);
	GameActionResult SpineInteractionRewardInfo(string data, string uid);
	GameActionResult SpineInteractionReward(string data, string uid);
	GameActionResult SupporterStatus(string data, string uid);
	GameActionResult SupporterDetail(string data, string uid);
	GameActionResult SupporterRemove(string data, string uid);
	GameActionResult SupporterReward(string data, string uid);
	GameActionResult TotalRanking(string data, string uid);
}
