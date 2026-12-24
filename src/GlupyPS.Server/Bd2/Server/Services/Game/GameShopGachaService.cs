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
using Newtonsoft.Json;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Services.Game;

// Tiendas, CashShop, paquetes personalizados, gacha extendido, reclutamiento y cocina (23 endpoints, 2.40.16).
public class GameShopGachaService : IGameShopGachaService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameShopGachaService> _logger;

	public GameShopGachaService(ISqlSugarClient db, ILogger<GameShopGachaService> logger)
	{
		_db = db;
		_logger = logger;
	}

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private bool SpendItems(long uid, IEnumerable<ItemDBInfo> items, RewardDBInfoBundle? bundle = null)
	{
		Dictionary<(int type, int id), long> totals = new Dictionary<(int type, int id), long>();
		foreach (ItemDBInfo it in items)
		{
			if (it.Count <= 0 || it.Type <= 0) continue;
			var k = (it.Type, it.Id);
			totals[k] = (totals.TryGetValue(k, out var cur) ? cur : 0) + it.Count;
		}
		foreach (var kv in totals)
		{
			if (InventoryOps.GetBalance(_db, uid, kv.Key.type, kv.Key.id) < kv.Value) return false;
		}
		foreach (var kv in totals)
		{
			InventoryOps.SpendResult sr = InventoryOps.Spend(_db, uid, kv.Key.type, kv.Key.id, kv.Value);
			if (!sr.Ok) return false;
		}
		return true;
	}

	private void OpenBox(long uid, int boxId, int times, RewardDBInfoBundle bundle)
	{
		if (boxId == 0) return;
		var g = RewardManager.GetRewardGroupTableByRandomBoxId(boxId);
		if (g != null) TableReward.Group(_db, uid, g.Id, bundle, times);
	}

	private bool ClaimOnce(long uid, string key)
	{
		UserMiscStateDao st = _db.Queryable<UserMiscStateDao>().First(x => x.Uid == uid);
		if (st == null)
		{
			st = new UserMiscStateDao { Uid = uid, ClaimedKeysJson = "[]" };
			st.Index = _db.Insertable(st).ExecuteReturnIdentity();
		}
		HashSet<string> keys = new HashSet<string>();
		if (!string.IsNullOrWhiteSpace(st.ClaimedKeysJson))
		{
			try { keys = JsonConvert.DeserializeObject<HashSet<string>>(st.ClaimedKeysJson) ?? new HashSet<string>(); }
			catch { }
		}
		if (!keys.Add(key)) return false;
		st.ClaimedKeysJson = JsonConvert.SerializeObject(keys);
		_db.Updateable(st).UpdateColumns(x => new { x.ClaimedKeysJson }).ExecuteCommand();
		return true;
	}

	[BatchEndpoint(null)]
	public GameActionResult ShopOpen(string data, string uid)
	{
		Parse(data, ShopOpenRequest.Parser);
		return ResultUtil.CreateResult(new ShopOpenResponse { IsTalentSkillDiscount = false });
	}

	[BatchEndpoint(null)]
	public GameActionResult ShopInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, ShopInfoRequest.Parser);
		ShopInfoResponse res = new ShopInfoResponse { ShopRandSeed = 1, NeedFavoriteMigration = false };

		var shops = DesignCache.Get("ShopTable", D.ShopTable.Parser);
		var productsByGroup = DesignCache.Get("ProductTable", D.ProductTable.Parser)
			.GroupBy(p => p.GroupId)
			.ToDictionary(g => g.Key, g => g.ToList());
		var boughtMap = _db.Queryable<ShopPurchaseRecordDao>()
			.Where(x => x.Uid == self && x.SaleGroup == 0)
			.ToList()
			.GroupBy(x => (x.GroupId, x.ProductId))
			.ToDictionary(g => g.Key, g => g.Sum(r => r.BuyCount));

		foreach (var shop in shops)
		{
			if (shop.Id <= 0) continue;
			ShopDBInfo sdb = new ShopDBInfo
			{
				ShopId = shop.Id,
				ShopRemainTime = 86400
			};
			if (productsByGroup.TryGetValue(shop.Id, out var prods))
			{
				foreach (var prod in prods)
				{
					boughtMap.TryGetValue((shop.Id, prod.Id), out int bought);
					sdb.ProductInfo.Add(new ProductDBInfo
					{
						Id = prod.Id,
						BuyCount = bought
					});
				}
			}
			res.ShopInfo.Add(sdb);
		}

		foreach (var grp in _db.Queryable<ShopFavoriteDao>().Where(x => x.Uid == self).ToList().GroupBy(x => x.ShopId))
		{
			ShopFavoriteDBInfo f = new ShopFavoriteDBInfo { ShopId = grp.Key };
			f.ProductId.AddRange(grp.Select(x => x.ProductId));
			res.FavoriteInfo.Add(f);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ShopBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		ShopBuyRequest req = Parse(data, ShopBuyRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (req.UseItemInfo.Count > 0 && !SpendItems(self, req.UseItemInfo, bundle))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		var products = DesignCache.Get("ProductTable", D.ProductTable.Parser);
		foreach (ShopBuyInfo sb in req.ShopBuyInfo)
		{
			foreach (ShopItemDBInfo item in sb.ItemInfo)
			{
				if (item.ItemCount <= 0) continue;
				var prod = products.FirstOrDefault(p => p.GroupId == sb.ShopId && p.Id == item.Id);
				if (prod != null && prod.ElementType > 0)
				{
					int totalCount = Math.Max(1, prod.ElementCount) * item.ItemCount;
					InventoryOps.GrantReward(_db, self, prod.ElementType, prod.ElementId, totalCount, bundle);
				}
				else
				{
					InventoryOps.GrantReward(_db, self, 8, item.Id, item.ItemCount, bundle);
				}
				ShopPurchaseRecordDao rec = _db.Queryable<ShopPurchaseRecordDao>()
					.First(x => x.Uid == self && x.GroupId == sb.ShopId && x.ProductId == item.Id && x.SaleGroup == 0);
				if (rec == null)
					_db.Insertable(new ShopPurchaseRecordDao { Uid = self, GroupId = sb.ShopId, ProductId = item.Id, SaleGroup = 0, BuyCount = item.ItemCount }).ExecuteCommand();
				else
				{
					rec.BuyCount += item.ItemCount;
					_db.Updateable(rec).UpdateColumns(x => new { x.BuyCount }).ExecuteCommand();
				}
			}
		}
		return ResultUtil.CreateResult(new ShopBuyResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult ShopSell(string data, string uid)
	{
		long self = long.Parse(uid);
		ShopSellRequest req = Parse(data, ShopSellRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		long totalGold = 0;
		foreach (ShopItemDBInfo it in req.ItemInfo)
		{
			if (it.ItemCount <= 0) continue;
			ItemInfoDao row = _db.Queryable<ItemInfoDao>().First(x => x.Uid == self && x.InvenIndex == it.InvenIndex);
			if (row == null || row.Count < it.ItemCount) return ResultUtil.CreateErrorResult(-1);
			row.Count -= it.ItemCount;
			_db.Updateable(row).UpdateColumns(x => new { x.Count }).ExecuteCommand();
			totalGold += 100L * it.ItemCount;
		}
		if (totalGold > 0)
		{
			InventoryOps.GrantReward(_db, self, InventoryOps.Gold, 0, (int)Math.Min(int.MaxValue, totalGold), bundle);
		}
		return ResultUtil.CreateResult(new ShopSellResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult ShopFavoriteSave(string data, string uid)
	{
		long self = long.Parse(uid);
		ShopFavoriteSaveRequest req = Parse(data, ShopFavoriteSaveRequest.Parser);
		if (req.IsAdd)
		{
			if (!_db.Queryable<ShopFavoriteDao>().Any(x => x.Uid == self && x.ShopId == req.ShopId && x.ProductId == req.ProductId))
				_db.Insertable(new ShopFavoriteDao { Uid = self, ShopId = req.ShopId, ProductId = req.ProductId }).ExecuteCommand();
		}
		else
		{
			_db.Deleteable<ShopFavoriteDao>().Where(x => x.Uid == self && x.ShopId == req.ShopId && x.ProductId == req.ProductId).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new ShopFavoriteSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult ShopFavoriteMigration(string data, string uid)
	{
		long self = long.Parse(uid);
		ShopFavoriteMigrationRequest req = Parse(data, ShopFavoriteMigrationRequest.Parser);
		ShopFavoriteMigrationResponse res = new ShopFavoriteMigrationResponse();
		foreach (ShopFavoriteDBInfo f in req.FavoriteInfo)
		{
			foreach (int pid in f.ProductId)
			{
				if (!_db.Queryable<ShopFavoriteDao>().Any(x => x.Uid == self && x.ShopId == f.ShopId && x.ProductId == pid))
					_db.Insertable(new ShopFavoriteDao { Uid = self, ShopId = f.ShopId, ProductId = pid }).ExecuteCommand();
			}
			res.FavoriteInfo.Add(f);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ShopReputationInfo(string data, string uid)
	{
		Parse(data, ShopReputationInfoRequest.Parser);
		return ResultUtil.CreateResult(new ShopReputationInfoResponse { ReputationState = 1 });
	}

	[BatchEndpoint(null)]
	public GameActionResult ReputationInfo(string data, string uid)
	{
		Parse(data, ReputationInfoRequest.Parser);
		return ResultUtil.CreateResult(new ReputationInfoResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult CashShopPurchaseCountInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, CashShopPurchaseCountInfoRequest.Parser);
		CashShopPurchaseCountInfoResponse res = new CashShopPurchaseCountInfoResponse();
		foreach (ShopPurchaseRecordDao r in _db.Queryable<ShopPurchaseRecordDao>().Where(x => x.Uid == self).ToList())
		{
			res.PurchaseCountInfo.Add(new PurchaseCountDBInfo { GroupId = r.GroupId, Id = r.ProductId, SaleGroup = r.SaleGroup, Count = r.BuyCount });
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult CashShopBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		CashShopBuyRequest req = Parse(data, CashShopBuyRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		// Productos de CashProductTable: precio real si se paga con moneda del juego (los de dinero real son gratis aquí),
		// límite de compras y contenido = su caja (randomboxId) más la caja de bonificación.
		List<(D.CashProductTable P, int Cnt)> items = new List<(D.CashProductTable, int)>();
		List<(int, int, long)> cost = new List<(int, int, long)>();
		foreach (ProductBuyInfo b in req.BuyInfo)
		{
			int cnt = Math.Max(1, b.BuyCount);
			D.CashProductTable p = TableReward.T("CashProductTable", D.CashProductTable.Parser).FirstOrDefault(x => x.GroupId == req.GroupId && x.Id == b.ProductId && (b.SaleGroup == 0 || x.SaleGroup == b.SaleGroup))
				?? TableReward.T("CashProductTable", D.CashProductTable.Parser).FirstOrDefault(x => x.Id == b.ProductId && x.GroupId == req.GroupId);
			if (p == null) return ResultUtil.CreateErrorResult(-1);
			int bought = _db.Queryable<ShopPurchaseRecordDao>().Where(x => x.Uid == self && x.GroupId == req.GroupId && x.ProductId == b.ProductId).ToList().Sum(x => x.BuyCount);
			if (p.PurchaseLimitCount > 0 && bought + cnt > p.PurchaseLimitCount) return ResultUtil.CreateErrorResult(-1);
			if (p.PriceType != 1 && p.PriceType != 0) cost.Add((p.PriceType, p.PriceId, (long)p.PriceCount * cnt));
			items.Add((p, cnt));
		}
		if (!InventoryOps.SpendAll(_db, self, cost).Ok) return ResultUtil.CreateErrorResult(-1);
		foreach (ProductBuyInfo b in req.BuyInfo)
		{
			int cnt = Math.Max(1, b.BuyCount);
			ShopPurchaseRecordDao rec = _db.Queryable<ShopPurchaseRecordDao>()
				.First(x => x.Uid == self && x.GroupId == req.GroupId && x.ProductId == b.ProductId && x.SaleGroup == b.SaleGroup);
			if (rec == null)
				_db.Insertable(new ShopPurchaseRecordDao { Uid = self, GroupId = req.GroupId, ProductId = b.ProductId, SaleGroup = b.SaleGroup, BuyCount = cnt }).ExecuteCommand();
			else
			{
				rec.BuyCount += cnt;
				_db.Updateable(rec).UpdateColumns(x => new { x.BuyCount }).ExecuteCommand();
			}
			D.CashProductTable p = items.First(x => x.P.Id == b.ProductId).P;
			OpenBox(self, p.RandomboxId, cnt, bundle);
			OpenBox(self, p.BonusRandomboxId, cnt, bundle);
		}
		return ResultUtil.CreateResult(new CashShopBuyResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult CashBonusReward(string data, string uid)
	{
		long self = long.Parse(uid);
		CashBonusRewardRequest req = Parse(data, CashBonusRewardRequest.Parser);
		// Bonificación por número de compras en la tienda de pago (CashBonusTable.requireCount).
		D.CashBonusTable cb = TableReward.T("CashBonusTable", D.CashBonusTable.Parser).FirstOrDefault(x => x.GroupId == req.GroupId && x.Id == req.BonusId);
		int purchases = _db.Queryable<ShopPurchaseRecordDao>().Where(x => x.Uid == self).ToList().Sum(x => x.BuyCount);
		if (cb == null || purchases < cb.RequireCount || !ClaimOnce(self, $"cashbonus:{req.GroupId}:{req.BonusId}")) return ResultUtil.CreateErrorResult(-1);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		TableReward.Give(_db, self, cb.RewardType, cb.RewardId, cb.RewardCount, bundle);
		CashBonusRewardResponse res = new CashBonusRewardResponse { RewardInfoBundle = bundle };
		res.RewardedId.Add(req.BonusId);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult ClearPackageReward(string data, string uid)
	{
		long self = long.Parse(uid);
		ClearPackageRewardRequest req = Parse(data, ClearPackageRewardRequest.Parser);
		string key = $"clearpkg:{req.ClearType}:{req.ClearInfo?.ToString() ?? ""}:{req.EvilCastleClearInfo?.ToString() ?? ""}";
		// Recompensa por completar un mapa (ClearPackTable): su caja rewardRandomBoxId.
		D.ClearPackTable cp = req.ClearInfo == null ? null : TableReward.T("ClearPackTable", D.ClearPackTable.Parser).FirstOrDefault(x => x.GroupId == req.ClearInfo.GroupId && x.PackId == req.ClearInfo.PackId && x.PackLevel == req.ClearInfo.PackLevel)
			?? (req.ClearInfo == null ? null : TableReward.T("ClearPackTable", D.ClearPackTable.Parser).FirstOrDefault(x => x.PackId == req.ClearInfo.PackId && x.PackLevel == req.ClearInfo.PackLevel));
		if (cp == null || !ClaimOnce(self, key)) return ResultUtil.CreateErrorResult(-1);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		OpenBox(self, cp.RewardRandomBoxId, 1, bundle);
		return ResultUtil.CreateResult(new ClearPackageRewardResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult CustomPackageSelectionInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, CustomPackageSelectionInfoRequest.Parser);
		CustomPackageSelectionInfoResponse res = new CustomPackageSelectionInfoResponse();
		foreach (CustomPackageSelectionDao r in _db.Queryable<CustomPackageSelectionDao>().Where(x => x.Uid == self).ToList())
		{
			if (!string.IsNullOrEmpty(r.DataBase64))
			{
				try { res.CustomPackageSelections.Add(Bd2.Server.Common.Proto.Net.CustomPackageSelectionInfo.Parser.ParseFrom(Convert.FromBase64String(r.DataBase64))); }
				catch { }
			}
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult CustomPackageSelectionSave(string data, string uid)
	{
		long self = long.Parse(uid);
		CustomPackageSelectionSaveRequest req = Parse(data, CustomPackageSelectionSaveRequest.Parser);
		CustomPackageSelectionInfo sel = new CustomPackageSelectionInfo
		{
			GroupId = req.GroupId,
			ProductId = req.ProductId,
			SaleGroup = req.SaleGroup
		};
		sel.Selections.AddRange(req.Selections);
		string b64 = Convert.ToBase64String(sel.ToByteArray());
		CustomPackageSelectionDao row = _db.Queryable<CustomPackageSelectionDao>()
			.First(x => x.Uid == self && x.GroupId == req.GroupId && x.ProductId == req.ProductId && x.SaleGroup == req.SaleGroup);
		if (row == null)
			_db.Insertable(new CustomPackageSelectionDao { Uid = self, GroupId = req.GroupId, ProductId = req.ProductId, SaleGroup = req.SaleGroup, DataBase64 = b64 }).ExecuteCommand();
		else
		{
			row.DataBase64 = b64;
			_db.Updateable(row).UpdateColumns(x => new { x.DataBase64 }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new CustomPackageSelectionSaveResponse { CustomPackageSelection = sel });
	}

	[BatchEndpoint(null)]
	public GameActionResult GachaLog(string data, string uid)
	{
		Parse(data, GachaLogRequest.Parser);
		return ResultUtil.CreateResult(new GachaLogResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GachaBuyPreview(string data, string uid)
	{
		Parse(data, GachaBuyPreviewRequest.Parser);
		return ResultUtil.CreateResult(new GachaBuyPreviewResponse { PreviewItemInfo = new RewardDBInfoBundle() });
	}

	[BatchEndpoint(null)]
	public GameActionResult GachaBuyPreviewLock(string data, string uid)
	{
		Parse(data, GachaBuyPreviewLockRequest.Parser);
		return ResultUtil.CreateResult(new GachaBuyPreviewLockResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult GachaPointExchange(string data, string uid)
	{
		long self = long.Parse(uid);
		GachaPointExchangeRequest req = Parse(data, GachaPointExchangeRequest.Parser);
		// Los puntos son de cada banner y el coste sale de su tabla.
		D.GachaGroupTable g = TableReward.T("GachaGroupTable", D.GachaGroupTable.Parser).FirstOrDefault(x => x.Id == req.GroupId);
		int item = req.SelectItemId > 0 ? req.SelectItemId : g?.PickUpItemId ?? 0;
		if (g == null || g.IsPickUpExchange != 1 || g.PickUpExchangeCost <= 0 || item <= 0) return ResultUtil.CreateErrorResult(-1);
		GachaUserDao u = _db.Queryable<GachaUserDao>().First(x => x.Uid == self && x.GroupId == g.Id);
		if (u == null || u.Point < g.PickUpExchangeCost) return ResultUtil.CreateErrorResult(-1);
		u.Point -= g.PickUpExchangeCost;
		_db.Updateable(u).UpdateColumns(x => new { x.Point }).ExecuteCommand();
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		InventoryOps.GrantReward(_db, self, g.GachaType == 2 ? 10 : 11, item, 1, bundle);
		return ResultUtil.CreateResult(new GachaPointExchangeResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult GachaPointManualExchange(string data, string uid)
	{
		long self = long.Parse(uid);
		GachaPointManualExchangeRequest req = Parse(data, GachaPointManualExchangeRequest.Parser);
		int count = req.Count;
		if (count <= 0) return ResultUtil.CreateErrorResult(-1);
		// Cambia puntos sobrantes del banner por el objeto que indica su tabla (EndGetItem).
		D.GachaGroupTable g = TableReward.T("GachaGroupTable", D.GachaGroupTable.Parser).FirstOrDefault(x => x.Id == req.GroupId);
		GachaUserDao u = _db.Queryable<GachaUserDao>().First(x => x.Uid == self && x.GroupId == req.GroupId);
		if (g == null || g.EndGetItemType == 0 || u == null || u.Point < count) return ResultUtil.CreateErrorResult(-1);
		u.Point -= count;
		_db.Updateable(u).UpdateColumns(x => new { x.Point }).ExecuteCommand();
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		TableReward.Give(_db, self, g.EndGetItemType, g.EndGetItemId, g.EndGetItemCount, bundle, count);
		return ResultUtil.CreateResult(new GachaPointManualExchangeResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult GachaSelectionSave(string data, string uid)
	{
		long self = long.Parse(uid);
		GachaSelectionSaveRequest req = Parse(data, GachaSelectionSaveRequest.Parser);
		string b64 = Convert.ToBase64String(req.ToByteArray());
		GachaSelectionStateDao row = _db.Queryable<GachaSelectionStateDao>().First(x => x.Uid == self);
		if (row == null)
			_db.Insertable(new GachaSelectionStateDao { Uid = self, DataBase64 = b64 }).ExecuteCommand();
		else
		{
			row.DataBase64 = b64;
			_db.Updateable(row).UpdateColumns(x => new { x.DataBase64 }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new GachaSelectionSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MercenaryScout(string data, string uid)
	{
		long self = long.Parse(uid);
		MercenaryScoutRequest req = Parse(data, MercenaryScoutRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (req.ItemInfo.Count > 0 && !SpendItems(self, req.ItemInfo, bundle))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		return ResultUtil.CreateResult(new MercenaryScoutResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult CookingResearch(string data, string uid)
	{
		long self = long.Parse(uid);
		CookingResearchRequest req = Parse(data, CookingResearchRequest.Parser);
		// Investigar: los ingredientes elegidos se gastan; si forman una receta (CookingTable) se aprende y sale su plato,
		// si no, sale el plato fallido (CookingResearchTable.failItemId).
		CharInfoDao ch = _db.Queryable<CharInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.InvenIndex);
		List<ItemDBInfo> picked = req.ItemInfo.Where(x => x.Id != 0).ToList();
		if (ch == null || picked.Count == 0) return ResultUtil.CreateErrorResult(-1);
		var cost = picked.GroupBy(x => x.Id).Select(g => (CookingLogic.FoodType, g.Key, (long)Math.Max(1, g.Sum(x => Math.Max(1, x.Count))))).ToList();
		if (!InventoryOps.SpendAll(_db, self, cost).Ok) return ResultUtil.CreateErrorResult(-1);
		D.CookingTable recipe = CookingLogic.Match(picked.Select(x => x.Id));
		ItemDBInfo got;
		if (recipe != null && ch.TalentLevel >= recipe.TalentLevel)
		{
			CookingLogic.Learn(_db, self, recipe.Id);
			got = InventoryOps.Grant(_db, self, CookingLogic.FoodType, recipe.ResultItemId, recipe.ResultItemCount);
			CookingLogic.AddTalentExp(_db, ch, 1);
		}
		else
		{
			int fail = TableReward.T("CookingResearchTable", D.CookingResearchTable.Parser).FirstOrDefault()?.FailItemId ?? 0;
			got = fail == 0 ? new ItemDBInfo() : InventoryOps.Grant(_db, self, CookingLogic.FoodType, fail, 1);
		}
		return ResultUtil.CreateResult(new CookingResearchResponse { ItemInfo = got });
	}
}
