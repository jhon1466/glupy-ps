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

// Modo Ib (Inventory Battle, 2.40.16): mazmorras, fases, tienda de ronda, mejora/venta de fichas y mazo.
public class GameIbService : IGameIbService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameIbService> _logger;

	public GameIbService(ISqlSugarClient db, ILogger<GameIbService> logger)
	{
		_db = db;
		_logger = logger;
	}

	private sealed class IbItemRow { public long InvenIndex; public int Type; public int Id; public int Level; }
	private sealed class IbDeckRow { public long InvenIndex; public int Position; public int RotationCount; }
	private sealed class IbShopRow { public int Slot; public int Type; public int Id; public int Price; public int OriginalPrice; public bool IsDiscount; public bool IsReserved; public bool IsSoldOut; }

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private static D.IBDefaultTable GetDefaultCfg()
	{
		return DesignCache.Get("IBDefaultTable", D.IBDefaultTable.Parser).FirstOrDefault()
			?? new D.IBDefaultTable { RetryGainCredit = 10, ShopRefreshPriceup = 5 };
	}

	private static List<D.IBDungeonTable> GetDungeons() => DesignCache.Get("IBDungeonTable", D.IBDungeonTable.Parser);
	private static List<D.IBStageTable> GetStages() => DesignCache.Get("IBStageTable", D.IBStageTable.Parser);
	private static List<D.IBItemTable> GetIbItems() => DesignCache.Get("IBItemTable", D.IBItemTable.Parser);

	private IbStateDao EnsureState(long uid)
	{
		IbStateDao s = _db.Queryable<IbStateDao>().First(x => x.Uid == uid);
		if (s == null)
		{
			s = new IbStateDao
			{
				Uid = uid,
				Season = 1,
				ClearedDungeonsCsv = "",
				ItemsJson = "[]",
				DeckJson = "[]",
				ShopJson = "[]",
				NextItemIndex = 1
			};
			s.Index = _db.Insertable(s).ExecuteReturnIdentity();
		}
		return s;
	}

	private static HashSet<int> ParseCleared(string? csv)
	{
		HashSet<int> set = new HashSet<int>();
		if (string.IsNullOrWhiteSpace(csv)) return set;
		foreach (string p in csv.Split(','))
		{
			if (int.TryParse(p, out int id)) set.Add(id);
		}
		return set;
	}

	private static List<T> ReadJson<T>(string? json)
	{
		if (string.IsNullOrWhiteSpace(json)) return new List<T>();
		try { return JsonConvert.DeserializeObject<List<T>>(json) ?? new List<T>(); }
		catch { return new List<T>(); }
	}

	private static List<IbShopRow> RollShop(List<IbShopRow>? existing)
	{
		List<D.IBItemTable> pool = GetIbItems().Where(x => x.ItemPrice > 0).ToList();
		List<IbShopRow> result = new List<IbShopRow>();
		for (int slot = 1; slot <= 4; slot++)
		{
			IbShopRow? keep = existing?.FirstOrDefault(x => x.Slot == slot && x.IsReserved && !x.IsSoldOut);
			if (keep != null)
			{
				result.Add(keep);
				continue;
			}
			D.IBItemTable? pick = (pool.Count > 0) ? pool[Random.Shared.Next(pool.Count)] : null;
			int price = Math.Max(1, pick?.ItemPrice ?? 5);
			result.Add(new IbShopRow
			{
				Slot = slot,
				Type = pick?.ItemType ?? 1,
				Id = pick?.Id ?? 10001,
				Price = price,
				OriginalPrice = price,
				IsDiscount = false,
				IsReserved = false,
				IsSoldOut = false
			});
		}
		return result;
	}

	private static IbPlayDBInfo ToPlayInfo(IbStateDao s)
	{
		return new IbPlayDBInfo
		{
			DungeonId = s.DungeonId,
			StageId = s.StageId,
			Life = s.Life,
			Coin = s.Coin,
			Season = s.Season,
			ShopReloadCount = s.ShopReloadCount,
			IsStageEnter = s.IsStageEnter
		};
	}

	private static IbItemDBInfo ToItemProto(IbItemRow r) => new IbItemDBInfo { InvenIndex = r.InvenIndex, Type = r.Type, Id = r.Id, Level = r.Level };
	private static IbDeckDBInfo ToDeckProto(IbDeckRow r) => new IbDeckDBInfo { InvenIndex = r.InvenIndex, Position = r.Position, RotationCount = r.RotationCount };
	private static IbShopItemDBInfo ToShopProto(IbShopRow r) => new IbShopItemDBInfo
	{
		Slot = r.Slot,
		Type = r.Type,
		Id = r.Id,
		Price = r.Price,
		OriginalPrice = r.OriginalPrice,
		IsDiscount = r.IsDiscount,
		IsReserved = r.IsReserved,
		IsSoldOut = r.IsSoldOut
	};

	[BatchEndpoint(null)]
	public GameActionResult IbMainInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, IbMainInfoRequest.Parser);
		IbStateDao s = EnsureState(self);
		IbMainInfoResponse res = new IbMainInfoResponse
		{
			PlayInfo = ToPlayInfo(s),
			IsSeasonReset = false,
			RegularSeason = s.Season
		};
		res.ClearedDungeonId.AddRange(ParseCleared(s.ClearedDungeonsCsv).OrderBy(x => x));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult IbDungeonEnter(string data, string uid)
	{
		long self = long.Parse(uid);
		IbDungeonEnterRequest req = Parse(data, IbDungeonEnterRequest.Parser);
		D.IBDungeonTable? dungeon = GetDungeons().FirstOrDefault(x => x.Id == req.DungeonId);
		if (dungeon == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		IbStateDao s = EnsureState(self);
		HashSet<int> cleared = ParseCleared(s.ClearedDungeonsCsv);
		if (dungeon.UnLockId > 0 && !cleared.Contains(dungeon.UnLockId))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		D.IBStageTable? firstStage = GetStages().Where(x => x.GroupId == dungeon.StageGroupId).OrderBy(x => x.Id).FirstOrDefault();
		s.DungeonId = dungeon.Id;
		s.StageId = firstStage?.Id ?? 1;
		s.Life = Math.Max(1, dungeon.DungeonAttempts);
		s.Coin = Math.Max(10, firstStage?.EntryGainCredit ?? 20);
		s.ShopReloadCount = 0;
		s.IsStageEnter = false;
		s.NextItemIndex = 1;

		List<IbItemRow> items = new List<IbItemRow>();
		List<IbDeckRow> deck = new List<IbDeckRow>();
		List<IbShopRow> shop = RollShop(null);
		s.ItemsJson = JsonConvert.SerializeObject(items);
		s.DeckJson = JsonConvert.SerializeObject(deck);
		s.ShopJson = JsonConvert.SerializeObject(shop);
		_db.Updateable(s).ExecuteCommand();

		IbDungeonEnterResponse res = new IbDungeonEnterResponse { PlayInfo = ToPlayInfo(s) };
		res.ItemInfo.AddRange(items.Select(ToItemProto));
		res.DeckInfo.AddRange(deck.Select(ToDeckProto));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult IbDungeonGiveUp(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, IbDungeonGiveUpRequest.Parser);
		IbStateDao s = EnsureState(self);
		s.DungeonId = 0;
		s.StageId = 0;
		s.Life = 0;
		s.Coin = 0;
		s.ShopReloadCount = 0;
		s.IsStageEnter = false;
		s.ItemsJson = "[]";
		s.DeckJson = "[]";
		s.ShopJson = "[]";
		_db.Updateable(s).ExecuteCommand();
		return ResultUtil.CreateResult(new IbDungeonGiveUpResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult IbDeckInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, IbDeckInfoRequest.Parser);
		IbStateDao s = EnsureState(self);
		IbDeckInfoResponse res = new IbDeckInfoResponse();
		res.DeckInfo.AddRange(ReadJson<IbDeckRow>(s.DeckJson).Select(ToDeckProto));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult IbDeckSave(string data, string uid)
	{
		long self = long.Parse(uid);
		IbDeckSaveRequest req = Parse(data, IbDeckSaveRequest.Parser);
		IbStateDao s = EnsureState(self);
		if (s.DungeonId <= 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		List<IbDeckRow> deck = req.DeckInfo.Select(d => new IbDeckRow
		{
			InvenIndex = d.InvenIndex,
			Position = d.Position,
			RotationCount = d.RotationCount
		}).ToList();
		s.DeckJson = JsonConvert.SerializeObject(deck);
		_db.Updateable(s).UpdateColumns(x => new { x.DeckJson }).ExecuteCommand();
		return ResultUtil.CreateResult(new IbDeckSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult IbItemInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, IbItemInfoRequest.Parser);
		IbStateDao s = EnsureState(self);
		IbItemInfoResponse res = new IbItemInfoResponse();
		res.ItemInfo.AddRange(ReadJson<IbItemRow>(s.ItemsJson).Select(ToItemProto));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult IbItemSell(string data, string uid)
	{
		long self = long.Parse(uid);
		IbItemSellRequest req = Parse(data, IbItemSellRequest.Parser);
		IbStateDao s = EnsureState(self);
		List<IbItemRow> items = ReadJson<IbItemRow>(s.ItemsJson);
		IbItemRow? target = items.FirstOrDefault(x => x.InvenIndex == req.InvenIndex);
		if (target == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		D.IBItemTable? meta = GetIbItems().FirstOrDefault(x => x.Id == target.Id);
		int sellPrice = Math.Max(1, ((meta?.ItemPrice ?? 4) * Math.Max(1, target.Level)) / 2);
		items.Remove(target);
		List<IbDeckRow> deck = ReadJson<IbDeckRow>(s.DeckJson).Where(d => d.InvenIndex != req.InvenIndex).ToList();
		s.Coin += sellPrice;
		s.ItemsJson = JsonConvert.SerializeObject(items);
		s.DeckJson = JsonConvert.SerializeObject(deck);
		_db.Updateable(s).UpdateColumns(x => new { x.Coin, x.ItemsJson, x.DeckJson }).ExecuteCommand();

		return ResultUtil.CreateResult(new IbItemSellResponse
		{
			InvenIndex = (int)req.InvenIndex,
			SellPrice = sellPrice,
			CurrentCoin = s.Coin
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult IbItemUpgrade(string data, string uid)
	{
		long self = long.Parse(uid);
		IbItemUpgradeRequest req = Parse(data, IbItemUpgradeRequest.Parser);
		int count = Math.Max(1, req.UpgradeCount);
		IbStateDao s = EnsureState(self);
		List<IbItemRow> items = ReadJson<IbItemRow>(s.ItemsJson);
		IbItemRow? target = items.FirstOrDefault(x => x.InvenIndex == req.InvenIndex);
		if (target == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		D.IBItemTable? meta = GetIbItems().FirstOrDefault(x => x.Id == target.Id);
		int totalCost = Math.Max(1, meta?.ItemPrice ?? 4) * count;
		if (s.Coin < totalCost)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		s.Coin -= totalCost;
		target.Level += count;
		s.ItemsJson = JsonConvert.SerializeObject(items);
		_db.Updateable(s).UpdateColumns(x => new { x.Coin, x.ItemsJson }).ExecuteCommand();

		return ResultUtil.CreateResult(new IbItemUpgradeResponse
		{
			ItemInfo = ToItemProto(target),
			TotalUpgradePrice = totalCost,
			CurrentCoin = s.Coin
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult IbShopInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, IbShopInfoRequest.Parser);
		IbStateDao s = EnsureState(self);
		List<IbShopRow> shop = ReadJson<IbShopRow>(s.ShopJson);
		if (s.DungeonId > 0 && shop.Count == 0)
		{
			shop = RollShop(null);
			s.ShopJson = JsonConvert.SerializeObject(shop);
			_db.Updateable(s).UpdateColumns(x => new { x.ShopJson }).ExecuteCommand();
		}
		IbShopInfoResponse res = new IbShopInfoResponse();
		res.ShopItemInfo.AddRange(shop.Select(ToShopProto));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult IbShopItemReserve(string data, string uid)
	{
		long self = long.Parse(uid);
		IbShopItemReserveRequest req = Parse(data, IbShopItemReserveRequest.Parser);
		IbStateDao s = EnsureState(self);
		List<IbShopRow> shop = ReadJson<IbShopRow>(s.ShopJson);
		IbShopRow? slot = shop.FirstOrDefault(x => x.Slot == req.Slot);
		if (slot == null || slot.IsSoldOut)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		slot.IsReserved = req.IsReserved;
		s.ShopJson = JsonConvert.SerializeObject(shop);
		_db.Updateable(s).UpdateColumns(x => new { x.ShopJson }).ExecuteCommand();
		return ResultUtil.CreateResult(new IbShopItemReserveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult IbShopRefresh(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, IbShopRefreshRequest.Parser);
		IbStateDao s = EnsureState(self);
		if (s.DungeonId <= 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		int step = Math.Max(1, GetDefaultCfg().ShopRefreshPriceup);
		int cost = step * (s.ShopReloadCount + 1);
		if (s.Coin < cost)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		s.Coin -= cost;
		s.ShopReloadCount += 1;
		List<IbShopRow> refreshed = RollShop(ReadJson<IbShopRow>(s.ShopJson));
		s.ShopJson = JsonConvert.SerializeObject(refreshed);
		_db.Updateable(s).UpdateColumns(x => new { x.Coin, x.ShopReloadCount, x.ShopJson }).ExecuteCommand();

		IbShopRefreshResponse res = new IbShopRefreshResponse
		{
			DecreaseCoin = cost,
			CurrentCoin = s.Coin,
			RefreshCount = s.ShopReloadCount
		};
		res.ShopItemInfo.AddRange(refreshed.Select(ToShopProto));
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult IbShopBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		IbShopBuyRequest req = Parse(data, IbShopBuyRequest.Parser);
		IbStateDao s = EnsureState(self);
		List<IbShopRow> shop = ReadJson<IbShopRow>(s.ShopJson);
		IbShopRow? slot = shop.FirstOrDefault(x => x.Slot == req.Slot);
		if (slot == null || slot.IsSoldOut || s.Coin < slot.Price)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		s.Coin -= slot.Price;
		slot.IsSoldOut = true;
		slot.IsReserved = false;

		List<IbItemRow> items = ReadJson<IbItemRow>(s.ItemsJson);
		IbItemRow added = new IbItemRow
		{
			InvenIndex = s.NextItemIndex++,
			Type = slot.Type,
			Id = slot.Id,
			Level = 1
		};
		items.Add(added);
		s.ItemsJson = JsonConvert.SerializeObject(items);
		s.ShopJson = JsonConvert.SerializeObject(shop);
		_db.Updateable(s).UpdateColumns(x => new { x.Coin, x.NextItemIndex, x.ItemsJson, x.ShopJson }).ExecuteCommand();

		return ResultUtil.CreateResult(new IbShopBuyResponse
		{
			ItemInfo = ToItemProto(added),
			DecreaseCoin = slot.Price,
			CurrentCoin = s.Coin
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult IbStageStart(string data, string uid)
	{
		long self = long.Parse(uid);
		IbStageStartRequest req = Parse(data, IbStageStartRequest.Parser);
		IbStateDao s = EnsureState(self);
		if (s.DungeonId <= 0 || (req.DungeonId > 0 && s.DungeonId != req.DungeonId))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		s.IsStageEnter = true;
		_db.Updateable(s).UpdateColumns(x => new { x.IsStageEnter }).ExecuteCommand();
		return ResultUtil.CreateResult(new IbStageStartResponse { ProcessInfo = "" });
	}

	[BatchEndpoint(null)]
	public GameActionResult IbStageEnd(string data, string uid)
	{
		long self = long.Parse(uid);
		IbStageEndRequest req = Parse(data, IbStageEndRequest.Parser);
		IbStateDao s = EnsureState(self);
		if (s.DungeonId <= 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		D.IBDungeonTable? dungeon = GetDungeons().FirstOrDefault(x => x.Id == s.DungeonId);
		List<D.IBStageTable> stages = (dungeon != null)
			? GetStages().Where(x => x.GroupId == dungeon.StageGroupId).OrderBy(x => x.Id).ToList()
			: new List<D.IBStageTable>();

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		int isDungeonCleared = 0;
		int isFirstClear = 0;
		int nextStageId = s.StageId;
		int gainCoin = 0;

		s.IsStageEnter = false;
		if (req.BattleResult == 1)
		{
			D.IBStageTable? nextStage = stages.FirstOrDefault(x => x.Id > s.StageId);
			if (nextStage != null)
			{
				s.StageId = nextStage.Id;
				nextStageId = nextStage.Id;
				gainCoin = Math.Max(5, nextStage.EntryGainCredit);
				s.Coin += gainCoin;
				s.ShopJson = JsonConvert.SerializeObject(RollShop(ReadJson<IbShopRow>(s.ShopJson)));
			}
			else
			{
				isDungeonCleared = 1;
				HashSet<int> cleared = ParseCleared(s.ClearedDungeonsCsv);
				if (cleared.Add(s.DungeonId))
				{
					isFirstClear = 1;
					s.ClearedDungeonsCsv = string.Join(",", cleared.OrderBy(x => x));
				}
				if (dungeon != null && dungeon.ClearRewardType > 0 && dungeon.ClearRewardCount > 0)
				{
					InventoryOps.GrantReward(_db, self, dungeon.ClearRewardType, dungeon.ClearRewardId, dungeon.ClearRewardCount, bundle);
				}
				s.DungeonId = 0;
				s.StageId = 0;
				nextStageId = 0;
			}
		}
		else
		{
			s.Life = Math.Max(0, s.Life - 1);
			gainCoin = Math.Max(0, GetDefaultCfg().RetryGainCredit);
			s.Coin += gainCoin;
			if (s.Life <= 0)
			{
				s.DungeonId = 0;
				s.StageId = 0;
				nextStageId = 0;
			}
		}

		_db.Updateable(s).ExecuteCommand();
		return ResultUtil.CreateResult(new IbStageEndResponse
		{
			RewardInfoBundle = bundle,
			IsDungeonCleared = isDungeonCleared,
			IsFirstClear = isFirstClear,
			Life = s.Life,
			NextStageId = nextStageId,
			GainCoin = gainCoin,
			CurrentCoin = s.Coin
		});
	}
}
