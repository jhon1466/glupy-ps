using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameGuildService : IBatchEndpointService
{
	GameActionResult GuildCreate(string data, string uid);
	GameActionResult GuildSearch(string data, string uid);
	GameActionResult GuildJoin(string data, string uid);
	GameActionResult GuildAccept(string data, string uid);
	GameActionResult GuildJoinRefuse(string data, string uid);
	GameActionResult GuildJoinSendCancel(string data, string uid);
	GameActionResult GuildLeave(string data, string uid);
	GameActionResult GuildMemberBan(string data, string uid);
	GameActionResult GuildMemberRoleEdit(string data, string uid);
	GameActionResult GuildInfoEdit(string data, string uid);
	GameActionResult GuildNameChange(string data, string uid);
	GameActionResult GuildDeleteCancel(string data, string uid);
	GameActionResult GuildNoticeInfo(string data, string uid);
	GameActionResult GuildNoticeUpdate(string data, string uid);
	GameActionResult GuildUpdateActionInfo(string data, string uid);
	GameActionResult GuildSupporterAdd(string data, string uid);
	GameActionResult GuildSupporterDelete(string data, string uid);
	GameActionResult GuildSupporterInfo(string data, string uid);
	GameActionResult GuildSupporterInfoList(string data, string uid);
	GameActionResult GuildRaidMainInfo(string data, string uid);
	GameActionResult GuildRaidDeckInfo(string data, string uid);
	GameActionResult GuildRaidDeckSave(string data, string uid);
	GameActionResult GuildRaidBossBattleInfo(string data, string uid);
	GameActionResult GuildRaidBossBattleHistory(string data, string uid);
	GameActionResult GuildRaidBossBattleEnter(string data, string uid);
	GameActionResult GuildRaidBossPracticeBattleEnter(string data, string uid);
	GameActionResult GuildRaidBossQuickBattle(string data, string uid);
	GameActionResult GuildRaidMemberPlayHistoryInfo(string data, string uid);
	GameActionResult GuildRaidMemberRanking(string data, string uid);
	GameActionResult GuildRaidSeasonRanking(string data, string uid);
	GameActionResult GuildRaidPresetInfo(string data, string uid);
	GameActionResult GuildRaidPresetSave(string data, string uid);
	GameActionResult GuildRaidPresetInfoChange(string data, string uid);
	GameActionResult GuildRaidPresetDelete(string data, string uid);
	GameActionResult GuildRaidPresetSlotAdd(string data, string uid);
	GameActionResult GuildRaidPresetUse(string data, string uid);
}
