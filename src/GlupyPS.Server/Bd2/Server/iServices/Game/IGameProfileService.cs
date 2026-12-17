using Bd2.Server.Model;

namespace Bd2.Server.iServices.Game;

public interface IGameProfileService : IBatchEndpointService
{
	GameActionResult UserContentsInfo(string data, string uid);

	GameActionResult UserContentsInfoOption(string data, string uid);

	GameActionResult UpdateUserContentsInfoOption(string data, string uid);

	GameActionResult UserNicknameChange(string data, string uid);

	GameActionResult UserGreetingChange(string data, string uid);

	GameActionResult UserTitleChange(string data, string uid);

	GameActionResult IdCardSave(string data, string uid);

	GameActionResult IdCardRecovery(string data, string uid);

	GameActionResult IdCardPresetSave(string data, string uid);

	GameActionResult IdCardPresetDelete(string data, string uid);

	GameActionResult IdCardShopInfo(string data, string uid);

	GameActionResult IdCardShopBuy(string data, string uid);

	GameActionResult AvatarSave(string data, string uid);

	GameActionResult AvatarShopBuy(string data, string uid);

	GameActionResult AvatarMotionShopBuy(string data, string uid);

	GameActionResult AvatarShopWishListSave(string data, string uid);

	void SaveTotalBattlePower(long uid, int totalBattlePower);
}
