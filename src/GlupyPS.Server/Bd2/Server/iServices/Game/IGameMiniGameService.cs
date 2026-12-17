using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameMiniGameService : IBatchEndpointService
{
	GameActionResult MiniGameBingoInfo(string data, string uid);

	GameActionResult MiniGameBingoPlay(string data, string uid);

	GameActionResult MiniGameBoardInfo(string data, string uid);

	GameActionResult MiniGameBoardPlay(string data, string uid);

	GameActionResult MiniGameRouletteInfo(string data, string uid);

	GameActionResult MiniGameRouletteDraw(string data, string uid);

	GameActionResult MiniGameRunInfo(string data, string uid);

	GameActionResult MiniGameRunStart(string data, string uid);

	GameActionResult MiniGameRunEnd(string data, string uid);

	GameActionResult MiniGameRunQuickReward(string data, string uid);

	GameActionResult MiniGameFieldInfo(string data, string uid);

	GameActionResult MiniGameFieldStart(string data, string uid);

	GameActionResult MiniGameFieldScore(string data, string uid);

	GameActionResult MiniGameFieldEnd(string data, string uid);

	GameActionResult MiniGameFieldReward(string data, string uid);

	GameActionResult MiniGameFieldQuickReward(string data, string uid);

	GameActionResult MiniGameSurvivalInfo(string data, string uid);

	GameActionResult MiniGameSurvivalStart(string data, string uid);

	GameActionResult MiniGameSurvivalPlay(string data, string uid);

	GameActionResult MiniGameSurvivalSkillSelectList(string data, string uid);

	GameActionResult MiniGameSurvivalSkillUp(string data, string uid);

	GameActionResult MiniGameSurvivalEnd(string data, string uid);

	GameActionResult MiniGameSurvivalCharUpgrade(string data, string uid);

	GameActionResult MiniGameSurvivalCharUpgradeReset(string data, string uid);

	GameActionResult MiniGameSurvivalRanking(string data, string uid);

	GameActionResult MiniGameSurvivalUserRecordInfo(string data, string uid);

	GameActionResult MiniGameSichuanInfo(string data, string uid);

	GameActionResult MiniGameSichuanStart(string data, string uid);

	GameActionResult MiniGameSichuanEnd(string data, string uid);

	GameActionResult MiniGameSichuanRanking(string data, string uid);

	GameActionResult MiniGameSichuanUserRecordInfo(string data, string uid);

	GameActionResult MiniGameRhythmInfo(string data, string uid);

	GameActionResult MiniGameRhythmPlayStart(string data, string uid);

	GameActionResult MiniGameRhythmPlayEnd(string data, string uid);

	GameActionResult MiniGameRhythmRanking(string data, string uid);

	GameActionResult MiniGameRhythmUserRecordInfo(string data, string uid);

	GameActionResult MiniGamePackManInfo(string data, string uid);

	GameActionResult MiniGamePackManStart(string data, string uid);

	GameActionResult MiniGamePackManStageClear(string data, string uid);

	GameActionResult MiniGamePackManEnd(string data, string uid);

	GameActionResult MiniGameHopscotchInfo(string data, string uid);

	GameActionResult MiniGameHopscotchGameStart(string data, string uid);

	GameActionResult MiniGameHopscotchGameEnd(string data, string uid);

	GameActionResult MiniGameHopscotchRankingInfo(string data, string uid);

	GameActionResult MiniGameHopscotchUserRecordInfo(string data, string uid);

	GameActionResult MiniGameActionInfo(string data, string uid);

	GameActionResult MiniGameActionStart(string data, string uid);

	GameActionResult MiniGameActionEnd(string data, string uid);

	GameActionResult MiniGameActionRanking(string data, string uid);

	GameActionResult MiniGameActionUserRecordInfo(string data, string uid);

	GameActionResult MiniGameDefenseMatching(string data, string uid);

	GameActionResult MiniGameDefenseStart(string data, string uid);

	GameActionResult MiniGameDefenseEnd(string data, string uid);

	GameActionResult MiniGameRelayServerInfo(string data, string uid);

	GameActionResult MiniGameRanking(string data, string uid);

	GameActionResult MiniGameUserRecordInfo(string data, string uid);
}
