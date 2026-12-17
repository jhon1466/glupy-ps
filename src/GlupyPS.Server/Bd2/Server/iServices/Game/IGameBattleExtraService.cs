using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameBattleExtraService : IBatchEndpointService
{
	GameActionResult BattleEndTest(string data, string uid);
	GameActionResult BattleExit(string data, string uid);
	GameActionResult BattleGiveUp(string data, string uid);
	GameActionResult BattlePhaseChange(string data, string uid);
	GameActionResult BattleRecordCodeCreate(string data, string uid);
	GameActionResult BattleRecordCodeHistoryDelete(string data, string uid);
	GameActionResult BattleRecordCodeInfo(string data, string uid);
	GameActionResult BattleRecordInfo(string data, string uid);
	GameActionResult BattleRecordSave(string data, string uid);
	GameActionResult BattleReplayInfo(string data, string uid);
	GameActionResult BattleReplaySave(string data, string uid);
	GameActionResult BattleResume(string data, string uid);
	GameActionResult BattleRetry(string data, string uid);
	GameActionResult BattleRetryPreviousTurn(string data, string uid);
	GameActionResult BattleStatisticsInfo(string data, string uid);
}
