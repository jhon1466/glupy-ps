using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameInventoryMiscService : IBatchEndpointService
{
	GameActionResult InvenAddSlot(string data, string uid);
	GameActionResult StorageAddSlot(string data, string uid);
	GameActionResult ItemDump(string data, string uid);
	GameActionResult ItemLock(string data, string uid);
	GameActionResult ItemStorageInfo(string data, string uid);
	GameActionResult ItemStoragePut(string data, string uid);
	GameActionResult ItemStorageOut(string data, string uid);
	GameActionResult ItemStorageUpdate(string data, string uid);
	GameActionResult UseResourceItem(string data, string uid);
	GameActionResult PingCheck(string data, string uid);
	GameActionResult ClientCustomLog(string data, string uid);
	GameActionResult ChatSettingUpdate(string data, string uid);
	GameActionResult RoomChatBlockAdd(string data, string uid);
	GameActionResult RoomChatBlockRemove(string data, string uid);
	GameActionResult RoomChatReport(string data, string uid);
	GameActionResult ReportUser(string data, string uid);
	GameActionResult LikeUser(string data, string uid);
	GameActionResult JpUser(string data, string uid);
	GameActionResult JpUserInfo(string data, string uid);
	GameActionResult LeaveUser(string data, string uid);
	GameActionResult CancelLeaveUser(string data, string uid);
	GameActionResult LogoutUser(string data, string uid);
	GameActionResult PlatformLogin(string data, string uid);
	GameActionResult SelectPlatformOtherData(string data, string uid);
	GameActionResult UserLevelReward(string data, string uid);
	GameActionResult UserRelayInfoUpdate(string data, string uid);
	GameActionResult PrestigeSkinSet(string data, string uid);
	GameActionResult ContentOpen(string data, string uid);
	GameActionResult StressCheat(string data, string uid);
}
