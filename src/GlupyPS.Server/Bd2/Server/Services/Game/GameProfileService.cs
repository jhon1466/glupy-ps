using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using Google.Protobuf;
using Microsoft.Extensions.Logging;
using SqlSugar;
using Design = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Services.Game;

// Perfil del jugador (2.40.16): ficha, saludo, título, privacidad, tarjeta, presets, tienda de tarjeta y avatar.
public class GameProfileService : IGameProfileService, IBatchEndpointService
{
	private const int TypeIdCardItem = 47;

	private const int TypeAvatarItem = 49;

	private const int TypeAvatarMotion = 50;

	private const int TypeTitle = 26;

	private const int MaxPresets = 5;

	private readonly ISqlSugarClient _db;

	private readonly ILogger<GameProfileService> _logger;

	public GameProfileService(ISqlSugarClient db, ILogger<GameProfileService> logger)
	{
		_db = db;
		_logger = logger;
	}

	// ---------- utilidades ----------

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private UserProfileDao Profile(long uid)
	{
		UserProfileDao p = _db.Queryable<UserProfileDao>().First(x => x.Uid == uid);
		if (p == null)
		{
			p = new UserProfileDao { Uid = uid, Greeting = "", Options = "", SortIds = "", IdCard = "" };
			_db.Insertable(p).ExecuteCommand();
		}
		return p;
	}

	private void Save(UserProfileDao p)
	{
		_db.Updateable(p).ExecuteCommand();
	}

	private static string JoinInts(IEnumerable<int> values)
	{
		return string.Join(",", values);
	}

	private static IEnumerable<int> SplitInts(string s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			yield break;
		}
		foreach (string part in s.Split(','))
		{
			if (int.TryParse(part, out var v))
			{
				yield return v;
			}
		}
	}

	private static string EncodeCard(IdCardInfo card)
	{
		return (card == null) ? "" : Convert.ToBase64String(card.ToByteArray());
	}

	private static IdCardInfo DecodeCard(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return new IdCardInfo();
		}
		try
		{
			return IdCardInfo.Parser.ParseFrom(Convert.FromBase64String(s));
		}
		catch
		{
			return new IdCardInfo();
		}
	}

	private static GameActionResult Error(int code)
	{
		return ResultUtil.CreateErrorResult(code);
	}

	// ---------- ficha de perfil ----------

	[BatchEndpoint(null)]
	public GameActionResult UserContentsInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		long target = self;
		try
		{
			UserContentsInfoRequest req = Parse(data, UserContentsInfoRequest.Parser);
			if (req.TargetOwnerIndex > 0)
			{
				target = req.TargetOwnerIndex;
			}
		}
		catch
		{
		}
		UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == target);
		UserProfileDao p = Profile(target);
		AvatarInfoDao avatar = _db.Queryable<AvatarInfoDao>().First(x => x.Uid == target);
		UserContentsInfoResponse resp = new UserContentsInfoResponse
		{
			OwnerIndex = target,
			UserId = user?.UserId ?? "",
			TitleId = p.TitleId,
			PortraitCostumeId = user?.PortraitCostumeId ?? 0,
			Greeting = p.Greeting ?? "",
			IsAllPrivate = p.IsAllPrivate == 1,
			IsFriend = false,
			LikeCount = p.LikeCount,
			TotalBattlePower = p.TotalBattlePower,
			IdCardInfo = DecodeCard(p.IdCard),
			AvatarUseInfo = ToAvatarUse(avatar)
		};
		resp.Options.AddRange(SplitInts(p.Options));
		resp.SortId.AddRange(SplitInts(p.SortIds));
		ResultUtil.FillEmpty(resp);
		resp.RoomInfo.OwnerIndex = target;
		resp.RoomInfo.UserId = resp.UserId;
		resp.RoomInfo.PortraitCostumeId = resp.PortraitCostumeId;
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult UserContentsInfoOption(string data, string uid)
	{
		UserProfileDao p = Profile(long.Parse(uid));
		UserContentsInfoOptionResponse resp = new UserContentsInfoOptionResponse { IsAllPrivate = p.IsAllPrivate == 1 };
		resp.Options.AddRange(SplitInts(p.Options));
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult UpdateUserContentsInfoOption(string data, string uid)
	{
		UpdateUserContentsInfoOptionRequest req = Parse(data, UpdateUserContentsInfoOptionRequest.Parser);
		UserProfileDao p = Profile(long.Parse(uid));
		p.IsAllPrivate = req.IsAllPrivate ? 1 : 0;
		p.Options = JoinInts(req.Options);
		p.SortIds = JoinInts(req.SortId);
		Save(p);
		return ResultUtil.CreateResult(new UpdateUserContentsInfoOptionResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult UserNicknameChange(string data, string uid)
	{
		long self = long.Parse(uid);
		UserNicknameChangeRequest req = Parse(data, UserNicknameChangeRequest.Parser);
		string name = (req.UserId ?? "").Trim();
		if (name.Length == 0 || name.Length > 24)
		{
			return Error(-1);
		}
		_db.Updateable<UserInfoDao>().SetColumns(x => x.UserId == name).Where(x => x.OwnerIndex == self).ExecuteCommand();
		return ResultUtil.CreateResult(new UserNicknameChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult UserGreetingChange(string data, string uid)
	{
		UserGreetingChangeRequest req = Parse(data, UserGreetingChangeRequest.Parser);
		string greeting = req.Greeting ?? "";
		if (greeting.Length > 200)
		{
			greeting = greeting.Substring(0, 200);
		}
		UserProfileDao p = Profile(long.Parse(uid));
		p.Greeting = greeting;
		Save(p);
		return ResultUtil.CreateResult(new UserGreetingChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult UserTitleChange(string data, string uid)
	{
		long self = long.Parse(uid);
		UserTitleChangeRequest req = Parse(data, UserTitleChangeRequest.Parser);
		if (req.TitleId != 0)
		{
			bool exists = DesignDbHelper.LoadFromCommon("TitleItemTable", Design.TitleItemTable.Parser).Any(t => t.Id == req.TitleId);
			if (!exists)
			{
				return Error(-1);
			}
		}
		UserProfileDao p = Profile(self);
		p.TitleId = req.TitleId;
		Save(p);
		return ResultUtil.CreateResult(new UserTitleChangeResponse());
	}

	public void SaveTotalBattlePower(long uid, int totalBattlePower)
	{
		UserProfileDao p = Profile(uid);
		if (totalBattlePower > p.TotalBattlePower || p.TotalBattlePower == 0)
		{
			p.TotalBattlePower = totalBattlePower;
			Save(p);
		}
	}

	// ---------- tarjeta de identificación ----------

	[BatchEndpoint(null)]
	public GameActionResult IdCardSave(string data, string uid)
	{
		IdCardSaveRequest req = Parse(data, IdCardSaveRequest.Parser);
		UserProfileDao p = Profile(long.Parse(uid));
		p.IdCard = EncodeCard(req.IdCardInfo);
		Save(p);
		return ResultUtil.CreateResult(new IdCardSaveResponse());
	}

	// Devuelve la tarjeta guardada. Si alguna pieza usa un objeto que ya no se tiene, se quita.
	[BatchEndpoint(null)]
	public GameActionResult IdCardRecovery(string data, string uid)
	{
		long self = long.Parse(uid);
		UserProfileDao p = Profile(self);
		IdCardInfo card = DecodeCard(p.IdCard);
		bool changed = false;
		IdCardItemInfo Check(IdCardItemInfo item)
		{
			if (item == null || item.Id == 0)
			{
				return item;
			}
			if (IsFreeIdCardItem(item.Id) || InventoryOps.Owns(_db, self, TypeIdCardItem, item.Id))
			{
				return item;
			}
			changed = true;
			return null;
		}
		card.Background = Check(card.Background);
		card.SubBackground = Check(card.SubBackground);
		card.BackgroundEffect = Check(card.BackgroundEffect);
		card.MyInfo = Check(card.MyInfo);
		List<IdCardItemInfo> stickers = card.Stickers.Where(s => Check(s) != null).ToList();
		card.Stickers.Clear();
		card.Stickers.AddRange(stickers);
		if (changed)
		{
			p.IdCard = EncodeCard(card);
			Save(p);
		}
		IdCardRecoveryResponse resp = new IdCardRecoveryResponse
		{
			IdCardInfo = card,
			RewardInfoBundle = new RewardDBInfoBundle()
		};
		return ResultUtil.CreateResult(resp);
	}

	private static HashSet<int> _freeIdCardItems;

	// Piezas sin tienda (gratuitas / por defecto): todo lo que no aparece en IdCardItemtShopTable.
	private static bool IsFreeIdCardItem(int id)
	{
		if (_freeIdCardItems == null)
		{
			HashSet<int> shop = new HashSet<int>(DesignDbHelper.LoadFromCommon("IdCardItemtShopTable", Design.IdCardItemtShopTable.Parser).Select(x => x.Id));
			_freeIdCardItems = new HashSet<int>(DesignDbHelper.LoadFromCommon("IdCardItemTable", Design.IdCardItemTable.Parser).Select(x => x.Id).Where(x => !shop.Contains(x)));
		}
		return _freeIdCardItems.Contains(id);
	}

	[BatchEndpoint(null)]
	public GameActionResult IdCardPresetSave(string data, string uid)
	{
		long self = long.Parse(uid);
		IdCardPresetSaveRequest req = Parse(data, IdCardPresetSaveRequest.Parser);
		int presetId = req.PresetInfo?.Id ?? 0;
		if (presetId <= 0 || presetId > MaxPresets)
		{
			return Error(-1);
		}
		IdCardPresetInfoDao row = _db.Queryable<IdCardPresetInfoDao>().First(x => x.Uid == self && x.PresetId == presetId);
		string card = EncodeCard(req.PresetInfo.IdCardInfo);
		if (row == null)
		{
			_db.Insertable(new IdCardPresetInfoDao { Uid = self, PresetId = presetId, IdCard = card }).ExecuteCommand();
		}
		else
		{
			row.IdCard = card;
			_db.Updateable(row).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new IdCardPresetSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult IdCardPresetDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		IdCardPresetDeleteRequest req = Parse(data, IdCardPresetDeleteRequest.Parser);
		_db.Deleteable<IdCardPresetInfoDao>().Where(x => x.Uid == self && x.PresetId == req.Id).ExecuteCommand();
		return ResultUtil.CreateResult(new IdCardPresetDeleteResponse());
	}

	public static IdCardPresetInfo ToPreset(IdCardPresetInfoDao row)
	{
		return new IdCardPresetInfo { Id = row.PresetId, IdCardInfo = DecodeCard(row.IdCard) };
	}

	[BatchEndpoint(null)]
	public GameActionResult IdCardShopInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		IdCardShopInfoResponse resp = new IdCardShopInfoResponse();
		foreach (IdCardShopBuyDao row in _db.Queryable<IdCardShopBuyDao>().Where(x => x.Uid == self).ToList())
		{
			resp.ShopBuyInfo.Add(new IdCardShopDBInfo { Id = row.ShopId, BuyCount = row.BuyCount });
		}
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult IdCardShopBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		IdCardShopBuyRequest req = Parse(data, IdCardShopBuyRequest.Parser);
		Dictionary<int, Design.IdCardItemtShopTable> shop = DesignDbHelper.LoadFromCommon("IdCardItemtShopTable", Design.IdCardItemtShopTable.Parser).ToDictionary(x => x.Id);
		// Validar todo antes de cobrar nada.
		Dictionary<(int type, int id), long> cost = new Dictionary<(int, int), long>();
		foreach (IdCardShopItem item in req.ItemInfo)
		{
			if (!shop.TryGetValue(item.Id, out var row) || item.ItemCount <= 0)
			{
				return Error(-1);
			}
			int bought = _db.Queryable<IdCardShopBuyDao>().Where(x => x.Uid == self && x.ShopId == item.Id).Select(x => x.BuyCount).First();
			if (row.BuyMaxCount > 0 && bought + item.ItemCount > row.BuyMaxCount)
			{
				return Error(-1);
			}
			int priceIndex = PickPrice(row.PriceType, row.PriceId, item.UseItemInfo);
			if (priceIndex >= 0)
			{
				(int, int) key = (row.PriceType[priceIndex], row.PriceId[priceIndex]);
				cost[key] = cost.GetValueOrDefault(key) + (long)row.PriceCount[priceIndex] * item.ItemCount;
			}
		}
		foreach (KeyValuePair<(int type, int id), long> c in cost)
		{
			if (InventoryOps.GetBalance(_db, self, c.Key.type, c.Key.id) < c.Value)
			{
				return Error(-1);
			}
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		foreach (KeyValuePair<(int type, int id), long> c in cost)
		{
			bundle.ItemInfo.AddRange(InventoryOps.Spend(_db, self, c.Key.type, c.Key.id, c.Value).Changed);
		}
		foreach (IdCardShopItem item in req.ItemInfo)
		{
			ItemDBInfo got = InventoryOps.Grant(_db, self, TypeIdCardItem, item.Id, item.ItemCount);
			bundle.ItemInfo.Add(got);
			bundle.ViewItemInfo.Add(new ItemDBInfo { Type = TypeIdCardItem, Id = item.Id, Count = item.ItemCount });
			IdCardShopBuyDao buy = _db.Queryable<IdCardShopBuyDao>().First(x => x.Uid == self && x.ShopId == item.Id);
			if (buy == null)
			{
				_db.Insertable(new IdCardShopBuyDao { Uid = self, ShopId = item.Id, BuyCount = item.ItemCount }).ExecuteCommand();
			}
			else
			{
				buy.BuyCount += item.ItemCount;
				_db.Updateable(buy).ExecuteCommand();
			}
		}
		return ResultUtil.CreateResult(new IdCardShopBuyResponse { RewardInfoBundle = bundle });
	}

	// Elige el precio que corresponde al objeto con el que paga el cliente; si no indica, el primero.
	private static int PickPrice(IList<int> types, IList<int> ids, ItemDBInfo use)
	{
		if (types.Count == 0)
		{
			return -1;
		}
		if (use != null && use.Type != 0)
		{
			for (int i = 0; i < types.Count; i++)
			{
				if (types[i] == use.Type && (ids.Count <= i || ids[i] == use.Id || ids[i] == 0))
				{
					return i;
				}
			}
		}
		return 0;
	}

	// ---------- avatar ----------

	private static AvatarUseDBInfo ToAvatarUse(AvatarInfoDao a)
	{
		if (a == null)
		{
			return new AvatarUseDBInfo();
		}
		return new AvatarUseDBInfo
		{
			UseCharId = a.UseCharId,
			UseHairId = a.UseHairId,
			UseHairAccessoryId = a.UseHairAccessoryId,
			UseFaceAccessoryId = a.UseFaceAccessoryId,
			UseCostumeId = a.UseCostumeId,
			UseBodyAccessoryId = a.UseBodyAccessoryId,
			UseHandAccessoryId = a.UseHandAccessoryId,
			UsePetId = a.UsePetId,
			UseMountId = a.UseMountId,
			UseEffectId = a.UseEffectId,
			Date = a.Date
		};
	}

	[BatchEndpoint(null)]
	public GameActionResult AvatarSave(string data, string uid)
	{
		long self = long.Parse(uid);
		AvatarSaveRequest req = Parse(data, AvatarSaveRequest.Parser);
		AvatarUseDBInfo u = req.AvatarUseInfo ?? new AvatarUseDBInfo();
		AvatarInfoDao row = _db.Queryable<AvatarInfoDao>().First(x => x.Uid == self);
		bool insert = row == null;
		if (insert)
		{
			row = new AvatarInfoDao { Uid = self };
		}
		row.UseCharId = u.UseCharId;
		row.UseHairId = u.UseHairId;
		row.UseHairAccessoryId = u.UseHairAccessoryId;
		row.UseFaceAccessoryId = u.UseFaceAccessoryId;
		row.UseCostumeId = u.UseCostumeId;
		row.UseBodyAccessoryId = u.UseBodyAccessoryId;
		row.UseHandAccessoryId = u.UseHandAccessoryId;
		row.UsePetId = u.UsePetId;
		row.UseMountId = u.UseMountId;
		row.UseEffectId = u.UseEffectId;
		row.Date = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		if (insert)
		{
			_db.Insertable(row).ExecuteCommand();
		}
		else
		{
			_db.Updateable(row).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new AvatarSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult AvatarShopBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		AvatarShopBuyRequest req = Parse(data, AvatarShopBuyRequest.Parser);
		Dictionary<int, Design.AvatarShopTable> shop = DesignDbHelper.LoadFromCommon("AvatarShopTable", Design.AvatarShopTable.Parser).ToDictionary(x => x.Id);
		Dictionary<(int type, int id), long> cost = new Dictionary<(int, int), long>();
		List<Design.AvatarShopTable> rows = new List<Design.AvatarShopTable>();
		foreach (AvatarShopBuyInfo info in req.AvatarShopBuyInfo)
		{
			if (!shop.TryGetValue(info.ShopId, out var row) || row.IsPurchasable == 0)
			{
				return Error(-1);
			}
			if (InventoryOps.Owns(_db, self, row.ElementType, row.ElementId))
			{
				return Error(-1);
			}
			bool premium = info.UseItemInfo != null && info.UseItemInfo.Type != 0 && info.UseItemInfo.Type == row.PremiumPriceType && row.PremiumPriceType != 0;
			int type = premium ? row.PremiumPriceType : row.PriceType;
			int id = premium ? row.PremiumPriceId : row.PriceId;
			int count = premium ? row.PremiumPriceCount : row.PriceCount;
			if (type != 0 && count > 0)
			{
				cost[(type, id)] = cost.GetValueOrDefault((type, id)) + count;
			}
			rows.Add(row);
		}
		foreach (KeyValuePair<(int type, int id), long> c in cost)
		{
			if (InventoryOps.GetBalance(_db, self, c.Key.type, c.Key.id) < c.Value)
			{
				return Error(-1);
			}
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		foreach (KeyValuePair<(int type, int id), long> c in cost)
		{
			bundle.ItemInfo.AddRange(InventoryOps.Spend(_db, self, c.Key.type, c.Key.id, c.Value).Changed);
		}
		foreach (Design.AvatarShopTable row in rows)
		{
			int n = Math.Max(1, row.ElementCount);
			bundle.ItemInfo.Add(InventoryOps.Grant(_db, self, row.ElementType, row.ElementId, n));
			bundle.ViewItemInfo.Add(new ItemDBInfo { Type = row.ElementType, Id = row.ElementId, Count = n });
		}
		return ResultUtil.CreateResult(new AvatarShopBuyResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult AvatarMotionShopBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		AvatarMotionShopBuyRequest req = Parse(data, AvatarMotionShopBuyRequest.Parser);
		Design.AvatarMotionShopTable row = DesignDbHelper.LoadFromCommon("AvatarMotionShopTable", Design.AvatarMotionShopTable.Parser).FirstOrDefault(x => x.Id == req.ShopId);
		if (row == null || InventoryOps.Owns(_db, self, row.ElementType, row.ElementId))
		{
			return Error(-1);
		}
		if (row.PriceType != 0 && row.PriceCount > 0 && InventoryOps.GetBalance(_db, self, row.PriceType, row.PriceId) < row.PriceCount)
		{
			return Error(-1);
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (row.PriceType != 0 && row.PriceCount > 0)
		{
			bundle.ItemInfo.AddRange(InventoryOps.Spend(_db, self, row.PriceType, row.PriceId, row.PriceCount).Changed);
		}
		int n = Math.Max(1, row.ElementCount);
		bundle.ItemInfo.Add(InventoryOps.Grant(_db, self, row.ElementType, row.ElementId, n));
		bundle.ViewItemInfo.Add(new ItemDBInfo { Type = row.ElementType, Id = row.ElementId, Count = n });
		return ResultUtil.CreateResult(new AvatarMotionShopBuyResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult AvatarShopWishListSave(string data, string uid)
	{
		long self = long.Parse(uid);
		AvatarShopWishListSaveRequest req = Parse(data, AvatarShopWishListSaveRequest.Parser);
		_db.Deleteable<AvatarShopWishListInfoDao>().Where(x => x.Uid == self).ExecuteCommand();
		List<AvatarShopWishListInfoDao> rows = req.ShopId.Distinct().Select(id => new AvatarShopWishListInfoDao { Uid = self, ShopId = id }).ToList();
		if (rows.Count > 0)
		{
			_db.Insertable(rows).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new AvatarShopWishListSaveResponse());
	}
}
