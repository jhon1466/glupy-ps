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

// Pesca (2.40.16) con la lógica de las tablas de diseño: viajes, picadas, capturas, nivel, colección,
// trampa del barco, mejoras y aspectos del barco, mapas, cañas, cebo, tienda y venta de peces.
public class GameFishingInfoService : IGameFishingInfoService, IBatchEndpointService
{
	public const int TypeFishingCoin = 54;

	public const int TypeFishingMultiAp = 55;

	public const int TypeFish = 56;

	public const int TypeRod = 57;

	public const int TypeFishingItem = 58;

	private const int BuffRareLuck = 5;

	private const int BuffBigLuck = 6;

	private const int DefaultRodSlots = 100;

	private readonly ILogger<GameFishingInfoService> _logger;

	private readonly ISqlSugarClient _db;

	public GameFishingInfoService(ILogger<GameFishingInfoService> logger, ISqlSugarClient db)
	{
		_logger = logger;
		_db = db;
	}

	// ---------- datos de diseño ----------

	private static D.FishingDefaultTable Def => DesignCache.Get("FishingDefaultTable", D.FishingDefaultTable.Parser).First();

	private static D.GameDefaultTable GameDef => DesignCache.Get("GameDefaultTable", D.GameDefaultTable.Parser).First();

	private static List<D.FishingFishTable> Fishes => DesignCache.Get("FishingFishTable", D.FishingFishTable.Parser);

	private static D.FishingFishTable Fish(int id)
	{
		return Fishes.FirstOrDefault(f => f.Id == id);
	}

	private static D.FishingBoatTable Boat(int level)
	{
		return DesignCache.Get("FishingBoatTable", D.FishingBoatTable.Parser).FirstOrDefault(b => b.Id == level);
	}

	private static D.FishingBuffTable Buff(int id)
	{
		return DesignCache.Get("FishingBuffTable", D.FishingBuffTable.Parser).FirstOrDefault(b => b.Id == id);
	}

	private static int MaxLevel => Def.MaxCharLevel;

	private static int LevelUpExp(int level)
	{
		return DesignCache.Get("FishingCharTable", D.FishingCharTable.Parser).FirstOrDefault(c => c.Id == level)?.LevelupExp ?? 0;
	}

	// ---------- utilidades ----------

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private static GameActionResult Error()
	{
		return ResultUtil.CreateErrorResult(-1);
	}

	private static List<int> Ints(string json)
	{
		if (string.IsNullOrEmpty(json))
		{
			return new List<int>();
		}
		try
		{
			return JsonConvert.DeserializeObject<List<int>>(json) ?? new List<int>();
		}
		catch
		{
			return new List<int>();
		}
	}

	private static int Weighted(IList<int> weights)
	{
		int total = weights.Sum();
		if (total <= 0)
		{
			return 0;
		}
		int roll = Random.Shared.Next(total);
		for (int i = 0; i < weights.Count; i++)
		{
			roll -= weights[i];
			if (roll < 0)
			{
				return i;
			}
		}
		return weights.Count - 1;
	}

	// Estado de pesca del jugador; la primera vez entrega lo inicial (caña y cebo, primer mapa y barco).
	public FishingInfoDao Load(long uid)
	{
		FishingInfoDao info = _db.Queryable<FishingInfoDao>().First(x => x.Uid == uid);
		bool insert = info == null;
		if (insert)
		{
			info = new FishingInfoDao { Uid = uid };
		}
		bool changed = insert;
		if (info.Level <= 0)
		{
			D.FishingDefaultTable def = Def;
			info.Level = 1;
			info.Exp = 0;
			info.BoatLevel = 1;
			info.BoatSkinId = Boat(1)?.DesignId.FirstOrDefault() ?? 1;
			List<int> maps = Ints(info.MapId);
			int firstGroup = DesignCache.Get("FishingMapTable", D.FishingMapTable.Parser).FirstOrDefault(m => m.Id == def.DefaultMapId || m.GroupId == def.DefaultMapId)?.GroupId ?? 1;
			if (!maps.Contains(firstGroup))
			{
				maps.Add(firstGroup);
			}
			info.MapId = JsonConvert.SerializeObject(maps);
			info.TrapReceiptTime = ResetTimes.NowMs();
			info.TrapGeneratedTime = info.TrapReceiptTime;
			for (int i = 0; i < def.DefaultItemType.Count; i++)
			{
				int type = def.DefaultItemType[i];
				int id = def.DefaultItemId[i];
				if (!InventoryOps.Owns(_db, uid, type, id))
				{
					ItemDBInfo got = InventoryOps.Grant(_db, uid, type, id, def.DefaultItemCount[i]);
					if (type == TypeRod && info.UseRodInvenIndex == 0)
					{
						info.UseRodInvenIndex = got.InvenIndex;
					}
				}
			}
			changed = true;
		}
		if (info.FishInvenSlot <= 0)
		{
			info.FishInvenSlot = GameDef.DefaultFishInvenSlotCount;
			changed = true;
		}
		if (info.ItemInvenSlot <= 0)
		{
			info.ItemInvenSlot = GameDef.DefaultFishingItemInvenSlotCount;
			changed = true;
		}
		long now = ResetTimes.NowMs();
		if (info.MultiApResetTime <= now)
		{
			info.MultiAp = Def.ActionPointCount;
			info.MultiApResetTime = ResetTimes.NextDaily();
			changed = true;
		}
		if (info.TrapReceiptTime <= 0)
		{
			info.TrapReceiptTime = now;
			info.TrapGeneratedTime = now;
			changed = true;
		}
		if (insert)
		{
			_db.Insertable(info).ExecuteCommand();
			info = _db.Queryable<FishingInfoDao>().First(x => x.Uid == uid);
		}
		else if (changed)
		{
			Save(info);
		}
		return info;
	}

	private void Save(FishingInfoDao info)
	{
		_db.Updateable(info).ExecuteCommand();
	}

	// Mejoras activas (caña equipada, barco, lanzamiento) que afectan a rareza y tamaño.
	private (int rare, int big) Luck(long uid, FishingInfoDao info)
	{
		List<int> buffIds = new List<int>();
		if (info.UseRodInvenIndex != 0)
		{
			ItemInfoDao rod = _db.Queryable<ItemInfoDao>().First(x => x.Uid == uid && x.InvenIndex == info.UseRodInvenIndex);
			D.FishingRodTable rodRow = (rod == null) ? null : DesignCache.Get("FishingRodTable", D.FishingRodTable.Parser).FirstOrDefault(r => r.Id == rod.Id);
			if (rodRow != null)
			{
				buffIds.AddRange(rodRow.BuffId);
			}
		}
		D.FishingBoatTable boat = Boat(info.BoatLevel);
		if (boat != null)
		{
			foreach (int group in boat.BoatBuffGroupId)
			{
				buffIds.AddRange(DesignCache.Get("FishingBoatBuffTable", D.FishingBoatBuffTable.Parser).Where(b => b.GroupId == group).Select(b => b.BuffId));
			}
		}
		D.FishingCastingTable cast = DesignCache.Get("FishingCastingTable", D.FishingCastingTable.Parser).FirstOrDefault(c => c.Id == info.CastingId);
		if (cast != null && cast.BuffId != 0)
		{
			buffIds.Add(cast.BuffId);
		}
		double rare = 0;
		double big = 0;
		foreach (int id in buffIds)
		{
			D.FishingBuffTable b = Buff(id);
			if (b == null)
			{
				continue;
			}
			if (b.BuffType == BuffRareLuck)
			{
				rare += b.BuffValue;
			}
			else if (b.BuffType == BuffBigLuck)
			{
				big += b.BuffValue;
			}
		}
		return (Math.Clamp((int)rare, 0, (int)Def.MaxRareLuck), Math.Clamp((int)big, 0, (int)Def.MaxBigLuck));
	}

	private static int RollGrade(D.FishingGradePoolTable pool)
	{
		if (pool == null || pool.Grade.Count == 0)
		{
			return 1;
		}
		return pool.Grade[Weighted(pool.Ratio)];
	}

	private static int RollFish(int poolGroup, int grade)
	{
		List<D.FishingFishPoolTable> pools = DesignCache.Get("FishingFishPoolTable", D.FishingFishPoolTable.Parser).Where(p => p.GroupId == poolGroup).ToList();
		D.FishingFishPoolTable pool = pools.FirstOrDefault(p => p.Id == grade) ?? pools.OrderBy(p => p.Id).FirstOrDefault();
		if (pool == null || pool.FishId.Count == 0)
		{
			return 0;
		}
		return pool.FishId[Weighted(pool.Ratio)];
	}

	private static int RollSize(D.FishingFishTable fish, int bigLuck)
	{
		List<D.FishingFishSizePoolTable> pools = DesignCache.Get("FishingFishSizePoolTable", D.FishingFishSizePoolTable.Parser);
		D.FishingFishSizePoolTable pool = pools.FirstOrDefault(p => p.BuffValue == bigLuck) ?? pools.FirstOrDefault(p => p.BuffValue == 0);
		int permille = 500;
		if (pool != null && pool.Ratio.Count > 0)
		{
			int i = Weighted(pool.Ratio);
			int lo = pool.MinSizeRatio[i];
			int hi = Math.Max(lo, pool.MaxSizeRatio[i]);
			permille = Random.Shared.Next(lo, hi + 1);
		}
		return (int)Math.Round(fish.MinSize + (fish.MaxSize - fish.MinSize) * permille / 1000.0);
	}

	private (int fishId, int size) RollCatch(long uid, FishingInfoDao info, D.FishingGradePoolTable gradePool, int poolGroup)
	{
		(int rare, int big) luck = Luck(uid, info);
		if (gradePool == null)
		{
			gradePool = DesignCache.Get("FishingGradePoolTable", D.FishingGradePoolTable.Parser).FirstOrDefault(g => g.Type == 1 && g.BuffValue == luck.rare);
		}
		int fishId = RollFish(poolGroup, RollGrade(gradePool));
		D.FishingFishTable fish = Fish(fishId);
		return (fish == null) ? (0, 0) : (fishId, RollSize(fish, luck.big));
	}

	private int CurrentPoolGroup(FishingInfoDao info)
	{
		return DesignCache.Get("FishingMapTable", D.FishingMapTable.Parser).FirstOrDefault(m => m.GroupId == info.CurMapGroup && m.Id == info.CurMapSub)?.FishPoolGroupId ?? 0;
	}

	// Suma experiencia de pesca y sube de nivel según FishingCharTable.
	private static void AddExp(FishingInfoDao info, int exp)
	{
		if (exp <= 0)
		{
			return;
		}
		info.Exp += exp;
		while (info.Level < MaxLevel)
		{
			int need = LevelUpExp(info.Level);
			if (need <= 0 || info.Exp < need)
			{
				break;
			}
			info.Exp -= need;
			info.Level++;
		}
		if (info.Level >= MaxLevel)
		{
			info.Exp = 0;
		}
	}

	private FishingCollectionDBInfo UpdateCollection(long uid, int fishId, int size)
	{
		FishingCollectionInfoDao row = _db.Queryable<FishingCollectionInfoDao>().First(x => x.Uid == uid && x.FishId == fishId);
		if (row == null)
		{
			row = new FishingCollectionInfoDao { Uid = uid, FishId = fishId, MaxSize = size, MinSize = size, CreateTime = ResetTimes.NowMs() };
			_db.Insertable(row).ExecuteCommand();
		}
		else if (size > row.MaxSize || size < row.MinSize)
		{
			row.MaxSize = Math.Max(row.MaxSize, size);
			row.MinSize = Math.Min(row.MinSize, size);
			_db.Updateable(row).ExecuteCommand();
		}
		return new FishingCollectionDBInfo { FishId = row.FishId, MaxSize = row.MaxSize, MinSize = row.MinSize, CreateTime = row.CreateTime };
	}

	private int FishCount(long uid)
	{
		return _db.Queryable<FishingFishDao>().Where(x => x.Uid == uid).Count();
	}

	private static FishingFishDBInfo ToDb(FishingFishDao f)
	{
		return new FishingFishDBInfo { InvenIndex = f.InvenIndex, Id = f.FishId, Size = f.Size, TimeValue = f.TimeValue, IsLock = f.IsLock == 1 };
	}

	// Mete un pez en el inventario de pesca y cuenta experiencia y colección.
	private (FishingFishDBInfo fish, FishingCollectionDBInfo col) Store(long uid, FishingInfoDao info, int fishId, int size)
	{
		FishingFishDao row = new FishingFishDao { Uid = uid, FishId = fishId, Size = size, TimeValue = ResetTimes.NowMs() };
		row.InvenIndex = _db.Insertable(row).ExecuteReturnBigIdentity();
		AddExp(info, Fish(fishId)?.Exp ?? 0);
		return (ToDb(row), UpdateCollection(uid, fishId, size));
	}

	// ---------- información ----------

	[BatchEndpoint(null)]
	public GameActionResult FishingInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingInfoDao info = Load(self);
		FishingInfoResponse resp = new FishingInfoResponse
		{
			FishInfo = new FishingDBInfo
			{
				Exp = info.Exp,
				Level = info.Level,
				BoatLevel = info.BoatLevel,
				BoatSkinId = info.BoatSkinId,
				UseRodInvenIndex = info.UseRodInvenIndex,
				MultiApResetTime = info.MultiApResetTime
			},
			RewardInfoBundle = new RewardDBInfoBundle()
		};
		resp.MapId.AddRange(Ints(info.MapId));
		resp.BoatSkinId.AddRange(Ints(info.BoatSkinIds));
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingItemInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Load(self);
		FishingItemInfoResponse resp = new FishingItemInfoResponse();
		foreach (FishingFishDao f in _db.Queryable<FishingFishDao>().Where(x => x.Uid == self).ToList())
		{
			resp.FishInfo.Add(ToDb(f));
		}
		foreach (ItemInfoDao rod in _db.Queryable<ItemInfoDao>().Where(x => x.Uid == self && x.Type == TypeRod && x.Count > 0).ToList())
		{
			resp.RodInfo.Add(new FishingRodDBInfo { InvenIndex = rod.InvenIndex, Id = rod.Id, TimeValue = rod.TimeValue });
		}
		foreach (ItemInfoDao it in _db.Queryable<ItemInfoDao>().Where(x => x.Uid == self && x.Type == TypeFishingItem && x.Count > 0).ToList())
		{
			resp.ItemInfo.Add(new FishingItemDBInfo { InvenIndex = it.InvenIndex, Id = it.Id, Type = it.Type, Count = it.Count, TimeValue = it.TimeValue });
		}
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingCollectionInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingCollectionInfoResponse resp = new FishingCollectionInfoResponse();
		foreach (FishingCollectionInfoDao c in _db.Queryable<FishingCollectionInfoDao>().Where(x => x.Uid == self).ToList())
		{
			resp.CollectionInfo.Add(new FishingCollectionDBInfo { FishId = c.FishId, MaxSize = c.MaxSize, MinSize = c.MinSize, CreateTime = c.CreateTime });
		}
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingUserInfo(string data, string uid)
	{
		long target = long.Parse(uid);
		try
		{
			FishingUserInfoRequest req = Parse(data, FishingUserInfoRequest.Parser);
			if (req.TargetOwnerIndex > 0)
			{
				target = req.TargetOwnerIndex;
			}
		}
		catch
		{
		}
		FishingInfoDao info = Load(target);
		ItemInfoDao rod = _db.Queryable<ItemInfoDao>().First(x => x.Uid == target && x.InvenIndex == info.UseRodInvenIndex);
		return ResultUtil.CreateResult(new FishingUserInfoResponse
		{
			UserId = _db.Queryable<UserInfoDao>().Where(x => x.OwnerIndex == target).Select(x => x.UserId).First() ?? "",
			Exp = info.Exp,
			Level = info.Level,
			RodId = rod?.Id ?? 0,
			CollectionFishCount = _db.Queryable<FishingCollectionInfoDao>().Where(x => x.Uid == target).Count()
		});
	}

	// Pesca multijugador: en un servidor privado de un solo jugador no hay salas de otros jugadores.
	[BatchEndpoint(null)]
	public GameActionResult FishingMultiRoomInfo(string data, string uid)
	{
		return ResultUtil.CreateResult(new FishingMultiRoomInfoResponse());
	}

	// ---------- viaje y picada ----------

	[BatchEndpoint(null)]
	public GameActionResult FishingVoyageStart(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingVoyageStartRequest req = Parse(data, FishingVoyageStartRequest.Parser);
		FishingInfoDao info = Load(self);
		List<D.FishingMapTable> maps = DesignCache.Get("FishingMapTable", D.FishingMapTable.Parser);
		D.FishingMapTable map = maps.FirstOrDefault(m => m.MapId == req.MapId) ?? maps.Where(m => m.GroupId == req.MapId).OrderBy(m => m.Id).FirstOrDefault();
		if (map == null || !Ints(info.MapId).Contains(map.GroupId))
		{
			return Error();
		}
		info.CurMapGroup = map.GroupId;
		info.CurMapSub = map.Id;
		info.PendingFishId = 0;
		info.PendingFishSize = 0;
		info.CastingId = 0;
		Save(info);
		return ResultUtil.CreateResult(new FishingVoyageStartResponse { IsMultiHost = false });
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingVoyageEnd(string data, string uid)
	{
		FishingInfoDao info = Load(long.Parse(uid));
		info.CurMapGroup = 0;
		info.CurMapSub = 0;
		info.PendingFishId = 0;
		info.PendingFishSize = 0;
		info.CastingId = 0;
		Save(info);
		return ResultUtil.CreateResult(new FishingVoyageEndResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingCasting(string data, string uid)
	{
		FishingCastingRequest req = Parse(data, FishingCastingRequest.Parser);
		FishingInfoDao info = Load(long.Parse(uid));
		info.CastingId = DesignCache.Get("FishingCastingTable", D.FishingCastingTable.Parser).Any(c => c.Id == req.CastingId) ? req.CastingId : 0;
		Save(info);
		return ResultUtil.CreateResult(new FishingCastingResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingBiteStart(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingInfoDao info = Load(self);
		int poolGroup = CurrentPoolGroup(info);
		if (poolGroup == 0)
		{
			return Error();
		}
		(int fishId, int size) c = RollCatch(self, info, null, poolGroup);
		if (c.fishId == 0)
		{
			return Error();
		}
		return StartBite(info, c.fishId, c.size);
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingBiteStartCheat(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingBiteStartCheatRequest req = Parse(data, FishingBiteStartCheatRequest.Parser);
		FishingInfoDao info = Load(self);
		D.FishingFishTable fish = Fish(req.FishId);
		if (fish == null)
		{
			return Error();
		}
		return StartBite(info, fish.Id, RollSize(fish, Luck(self, info).big));
	}

	private GameActionResult StartBite(FishingInfoDao info, int fishId, int size)
	{
		D.FishingFishTable fish = Fish(fishId);
		info.PendingFishId = fishId;
		info.PendingFishSize = size;
		info.FishHp = (int)(fish?.Stamina ?? 0);
		info.FishStamina = (int)(fish?.Stamina ?? 0);
		Save(info);
		return ResultUtil.CreateResult(new FishingBiteStartResponse
		{
			FishInfo = new FishingGameFishInfo { Id = fishId, Size = size }
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingBiteFishHpUpdate(string data, string uid)
	{
		FishingBiteFishHpUpdateRequest req = Parse(data, FishingBiteFishHpUpdateRequest.Parser);
		FishingInfoDao info = Load(long.Parse(uid));
		info.FishHp = Math.Max(0, req.Hp);
		Save(info);
		return ResultUtil.CreateResult(new FishingBiteFishHpUpdateResponse { Hp = info.FishHp });
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingBiteFishStaminaUpdate(string data, string uid)
	{
		FishingBiteFishStaminaUpdateRequest req = Parse(data, FishingBiteFishStaminaUpdateRequest.Parser);
		FishingInfoDao info = Load(long.Parse(uid));
		info.FishStamina = Math.Max(0, req.Stamina);
		Save(info);
		return ResultUtil.CreateResult(new FishingBiteFishStaminaUpdateResponse { Stamina = info.FishStamina });
	}

	// Pez sacado: entra al inventario y da experiencia.
	[BatchEndpoint(null)]
	public GameActionResult FishingBiteEnd(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingInfoDao info = Load(self);
		if (info.PendingFishId == 0)
		{
			return Error();
		}
		if (FishCount(self) >= info.FishInvenSlot)
		{
			return Error();
		}
		(FishingFishDBInfo fish, FishingCollectionDBInfo col) caught = Store(self, info, info.PendingFishId, info.PendingFishSize);
		info.PendingFishId = 0;
		info.PendingFishSize = 0;
		info.CastingId = 0;
		Save(info);
		FishingBiteEndResponse resp = new FishingBiteEndResponse
		{
			RewardInfo = new RewardDBInfoBundle(),
			CollectionFishInfo = caught.col,
			Level = info.Level,
			Exp = info.Exp
		};
		resp.RewardInfo.FishInfo.Add(caught.fish);
		return ResultUtil.CreateResult(resp);
	}

	// Pesca automática: usa la tabla de rareza de pesca automática del mapa actual.
	[BatchEndpoint(null)]
	public GameActionResult FishingFishAuto(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingInfoDao info = Load(self);
		D.FishingDefaultTable def = Def;
		int poolGroup = CurrentPoolGroup(info);
		FishingFishAutoResponse resp = new FishingFishAutoResponse { RewardInfo = new RewardDBInfoBundle(), Level = info.Level, Exp = info.Exp };
		if (poolGroup == 0 || info.BoatLevel < def.AutoFishingOpenCondition || FishCount(self) >= info.FishInvenSlot)
		{
			resp.IsFishingSuccess = false;
			return ResultUtil.CreateResult(resp);
		}
		D.FishingGradePoolTable grade = DesignCache.Get("FishingGradePoolTable", D.FishingGradePoolTable.Parser).FirstOrDefault(g => g.Id == def.AutoGradePoolId);
		(int fishId, int size) c = RollCatch(self, info, grade, poolGroup);
		if (c.fishId == 0)
		{
			resp.IsFishingSuccess = false;
			return ResultUtil.CreateResult(resp);
		}
		(FishingFishDBInfo fish, FishingCollectionDBInfo col) caught = Store(self, info, c.fishId, c.size);
		Save(info);
		resp.IsFishingSuccess = true;
		resp.CollectionFishInfo = caught.col;
		resp.RewardInfo.FishInfo.Add(caught.fish);
		resp.Level = info.Level;
		resp.Exp = info.Exp;
		return ResultUtil.CreateResult(resp);
	}

	// Cebo: gasta uno y activa su efecto durante el tiempo de su mejora.
	[BatchEndpoint(null)]
	public GameActionResult FishingBaitUse(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingBaitUseRequest req = Parse(data, FishingBaitUseRequest.Parser);
		int id = req.UseItemInfo?.Id ?? 0;
		D.FishingItemTable item = DesignCache.Get("FishingItemTable", D.FishingItemTable.Parser).FirstOrDefault(x => x.Id == id);
		if (item == null || !InventoryOps.Spend(_db, self, TypeFishingItem, id, 1).Ok)
		{
			return Error();
		}
		FishingInfoDao info = Load(self);
		int seconds = item.BuffId.Select(b => Buff(b)?.BuffDuration ?? 0).DefaultIfEmpty(0).Max();
		info.BaitEndTime = ResetTimes.NowMs() + seconds * 1000L;
		Save(info);
		return ResultUtil.CreateResult(new FishingBaitUseResponse());
	}

	// ---------- equipo, mapas, barco ----------

	[BatchEndpoint(null)]
	public GameActionResult FishingRodSet(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingRodSetRequest req = Parse(data, FishingRodSetRequest.Parser);
		if (!_db.Queryable<ItemInfoDao>().Any(x => x.Uid == self && x.InvenIndex == req.RodInvenIndex && x.Type == TypeRod && x.Count > 0))
		{
			return Error();
		}
		FishingInfoDao info = Load(self);
		info.UseRodInvenIndex = req.RodInvenIndex;
		Save(info);
		return ResultUtil.CreateResult(new FishingRodSetResponse { EquippedRodInvenIndex = info.UseRodInvenIndex });
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingMapBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingMapBuyRequest req = Parse(data, FishingMapBuyRequest.Parser);
		D.FishingMapGroupTable group = DesignCache.Get("FishingMapGroupTable", D.FishingMapGroupTable.Parser).FirstOrDefault(g => g.Id == req.MapId);
		FishingInfoDao info = Load(self);
		List<int> owned = Ints(info.MapId);
		if (group == null || owned.Contains(group.Id))
		{
			return Error();
		}
		if (!InventoryOps.Spend(_db, self, group.CostType, group.CostId, group.CostCount).Ok)
		{
			return Error();
		}
		owned.Add(group.Id);
		info.MapId = JsonConvert.SerializeObject(owned);
		Save(info);
		return ResultUtil.CreateResult(new FishingMapBuyResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingBoatUpgrade(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingBoatUpgradeRequest req = Parse(data, FishingBoatUpgradeRequest.Parser);
		FishingInfoDao info = Load(self);
		D.FishingBoatTable next = Boat(info.BoatLevel + 1);
		if (next == null)
		{
			return Error();
		}
		if (InventoryOps.GetBalance(_db, self, next.CostType, next.CostId) < next.CostCount)
		{
			return Error();
		}
		// Antes de mejorar se recoge lo que haya en la trampa.
		(RewardDBInfoBundle bundle, int addExp) trap = SettleTrap(self, info, req.IsAutoSellEnabled);
		trap.bundle.ItemInfo.AddRange(InventoryOps.Spend(_db, self, next.CostType, next.CostId, next.CostCount).Changed);
		D.FishingBoatTable current = Boat(info.BoatLevel);
		if (current != null && current.DesignId.Contains(info.BoatSkinId))
		{
			info.BoatSkinId = next.DesignId.FirstOrDefault();
		}
		info.BoatLevel = next.Id;
		Save(info);
		return ResultUtil.CreateResult(new FishingBoatUpgradeResponse
		{
			Level = info.BoatLevel,
			TrapRewardReceiptTime = info.TrapReceiptTime,
			RewardInfo = trap.bundle,
			FishingLevel = info.Level,
			FishingExp = info.Exp,
			TotalAddExp = trap.addExp
		});
	}

	private HashSet<int> OwnedSkins(FishingInfoDao info)
	{
		HashSet<int> skins = new HashSet<int>(Ints(info.BoatSkinIds));
		foreach (D.FishingBoatTable b in DesignCache.Get("FishingBoatTable", D.FishingBoatTable.Parser).Where(b => b.Id <= info.BoatLevel))
		{
			foreach (int d in b.DesignId)
			{
				D.FishingBoatDesignTable design = DesignCache.Get("FishingBoatDesignTable", D.FishingBoatDesignTable.Parser).FirstOrDefault(x => x.Id == d);
				if (design != null && design.Type == 0)
				{
					skins.Add(d);
				}
			}
		}
		return skins;
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingBoatSkinBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingBoatSkinBuyRequest req = Parse(data, FishingBoatSkinBuyRequest.Parser);
		D.FishingBoatDesignTable design = DesignCache.Get("FishingBoatDesignTable", D.FishingBoatDesignTable.Parser).FirstOrDefault(x => x.Id == req.SkinId);
		FishingInfoDao info = Load(self);
		if (design == null || design.Type == 0 || info.BoatLevel < Def.SkinOpenCondition || OwnedSkins(info).Contains(design.Id))
		{
			return Error();
		}
		if (!InventoryOps.Spend(_db, self, design.PriceType, design.PriceId, design.PriceCount).Ok)
		{
			return Error();
		}
		List<int> bought = Ints(info.BoatSkinIds);
		bought.Add(design.Id);
		info.BoatSkinIds = JsonConvert.SerializeObject(bought);
		Save(info);
		return ResultUtil.CreateResult(new FishingBoatSkinBuyResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingBoatSkinSet(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingBoatSkinSetRequest req = Parse(data, FishingBoatSkinSetRequest.Parser);
		FishingInfoDao info = Load(self);
		if (!OwnedSkins(info).Contains(req.SkinId))
		{
			return Error();
		}
		info.BoatSkinId = req.SkinId;
		Save(info);
		return ResultUtil.CreateResult(new FishingBoatSkinSetResponse());
	}

	// ---------- trampa del barco ----------

	// Genera los peces que ha cogido la trampa desde la última vez (según la frecuencia del barco, hasta el máximo de horas).
	private void GenerateTrap(long uid, FishingInfoDao info)
	{
		D.FishingBoatTable boat = Boat(info.BoatLevel);
		long now = ResetTimes.NowMs();
		if (boat == null || boat.FishTrapLevel <= 0 || boat.FishTrapFrequency <= 0 || info.BoatLevel < Def.FishTrapOpenCondition)
		{
			info.TrapGeneratedTime = now;
			return;
		}
		long step = boat.FishTrapFrequency * 1000L;
		long cap = info.TrapReceiptTime + Def.FishTrapMaxTime * 1000L;
		long until = Math.Min(now, cap);
		long gen = Math.Max(info.TrapGeneratedTime, info.TrapReceiptTime);
		D.FishingGradePoolTable grade = DesignCache.Get("FishingGradePoolTable", D.FishingGradePoolTable.Parser).FirstOrDefault(g => g.Id == Def.FishTrapGradePoolId);
		List<FishingTrapInfoDao> rows = new List<FishingTrapInfoDao>();
		while (gen + step <= until)
		{
			gen += step;
			int fishId = RollFish(Def.FishTrapFishPoolId, RollGrade(grade));
			D.FishingFishTable fish = Fish(fishId);
			if (fish != null)
			{
				rows.Add(new FishingTrapInfoDao { Uid = uid, FishId = fishId, Size = RollSize(fish, 0), TrapRewardReceiptTime = info.TrapReceiptTime });
			}
		}
		if (rows.Count > 0)
		{
			_db.Insertable(rows).ExecuteCommand();
		}
		info.TrapGeneratedTime = Math.Max(gen, info.TrapGeneratedTime);
	}

	// Recoge la trampa: los peces van al inventario (o se venden si se pidió venta automática o no caben).
	private (RewardDBInfoBundle bundle, int addExp) SettleTrap(long uid, FishingInfoDao info, bool autoSell)
	{
		GenerateTrap(uid, info);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		List<FishingTrapInfoDao> rows = _db.Queryable<FishingTrapInfoDao>().Where(x => x.Uid == uid).ToList();
		int addExp = 0;
		int free = info.FishInvenSlot - FishCount(uid);
		Dictionary<(int type, int id), long> coins = new Dictionary<(int, int), long>();
		foreach (FishingTrapInfoDao t in rows)
		{
			D.FishingFishTable fish = Fish(t.FishId);
			if (fish == null)
			{
				continue;
			}
			if (autoSell || free <= 0)
			{
				(int, int) key = (fish.FishTrapPriceType, fish.FishTrapPriceId);
				coins[key] = coins.GetValueOrDefault(key) + fish.FishTrapPriceCount;
				addExp += fish.Exp;
				AddExp(info, fish.Exp);
				UpdateCollection(uid, t.FishId, t.Size);
			}
			else
			{
				(FishingFishDBInfo fish, FishingCollectionDBInfo col) caught = Store(uid, info, t.FishId, t.Size);
				bundle.FishInfo.Add(caught.fish);
				addExp += fish.Exp;
				free--;
			}
		}
		foreach (KeyValuePair<(int type, int id), long> c in coins)
		{
			if (c.Key.type != 0 && c.Value > 0)
			{
				bundle.ItemInfo.Add(InventoryOps.Grant(_db, uid, c.Key.type, c.Key.id, (int)c.Value));
				bundle.ViewItemInfo.Add(new ItemDBInfo { Type = c.Key.type, Id = c.Key.id, Count = (int)c.Value });
			}
		}
		_db.Deleteable<FishingTrapInfoDao>().Where(x => x.Uid == uid).ExecuteCommand();
		long now = ResetTimes.NowMs();
		info.TrapReceiptTime = now;
		info.TrapGeneratedTime = now;
		return (bundle, addExp);
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingTrapInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingInfoDao info = Load(self);
		GenerateTrap(self, info);
		Save(info);
		List<FishingTrapInfoDao> rows = _db.Queryable<FishingTrapInfoDao>().Where(x => x.Uid == self).ToList();
		FishingInfoDao preview = new FishingInfoDao { Level = info.Level, Exp = info.Exp };
		int total = 0;
		FishingTrapInfoResponse resp = new FishingTrapInfoResponse { TrapRewardReceiptTime = info.TrapReceiptTime };
		foreach (FishingTrapInfoDao t in rows)
		{
			resp.FishTrapInfo.Add(new FishingTrapDBInfo { FishId = t.FishId, Size = t.Size });
			int exp = Fish(t.FishId)?.Exp ?? 0;
			total += exp;
			AddExp(preview, exp);
		}
		resp.TotalAddExp = total;
		resp.AfterLevel = preview.Level;
		resp.AfterExp = preview.Exp;
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingTrapCumulativeReward(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingTrapCumulativeRewardRequest req = Parse(data, FishingTrapCumulativeRewardRequest.Parser);
		FishingInfoDao info = Load(self);
		(RewardDBInfoBundle bundle, int addExp) trap = SettleTrap(self, info, req.IsAutoSellEnabled);
		Save(info);
		return ResultUtil.CreateResult(new FishingTrapCumulativeRewardResponse
		{
			TrapRewardReceiptTime = info.TrapReceiptTime,
			RewardInfo = trap.bundle,
			Level = info.Level,
			Exp = info.Exp,
			TotalAddExp = trap.addExp
		});
	}

	// ---------- inventario ----------

	[BatchEndpoint(null)]
	public GameActionResult FishingFishLock(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingFishLockRequest req = Parse(data, FishingFishLockRequest.Parser);
		foreach (FishingFishLockInfo l in req.FishLockInfo)
		{
			int value = l.IsLock ? 1 : 0;
			_db.Updateable<FishingFishDao>().SetColumns(x => x.IsLock == value).Where(x => x.Uid == self && x.InvenIndex == l.InvenIndex).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new FishingFishLockResponse());
	}

	// Ampliar el inventario de peces: cada hueco cuesta según FishingInventoryBuyTable (grupo 56).
	[BatchEndpoint(null)]
	public GameActionResult FishingFishInvenSlotAdd(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingFishInvenSlotAddRequest req = Parse(data, FishingFishInvenSlotAddRequest.Parser);
		FishingInfoDao info = Load(self);
		D.GameDefaultTable gd = GameDef;
		if (req.AddSlot <= 0 || info.FishInvenSlot + req.AddSlot > gd.MaxFishInvenSlotCount)
		{
			return Error();
		}
		List<D.FishingInventoryBuyTable> costs = DesignCache.Get("FishingInventoryBuyTable", D.FishingInventoryBuyTable.Parser).Where(x => x.GroupId == TypeFish).OrderBy(x => x.Id).ToList();
		if (costs.Count == 0)
		{
			return Error();
		}
		int bought = info.FishInvenSlot - gd.DefaultFishInvenSlotCount;
		Dictionary<(int type, int id), long> cost = new Dictionary<(int, int), long>();
		for (int i = bought + 1; i <= bought + req.AddSlot; i++)
		{
			D.FishingInventoryBuyTable row = costs.FirstOrDefault(x => x.Id == i) ?? costs.Last();
			(int, int) key = (row.CostType, row.CostId);
			cost[key] = cost.GetValueOrDefault(key) + row.CostCount;
		}
		if (cost.Any(c => InventoryOps.GetBalance(_db, self, c.Key.type, c.Key.id) < c.Value))
		{
			return Error();
		}
		foreach (KeyValuePair<(int type, int id), long> c in cost)
		{
			InventoryOps.Spend(_db, self, c.Key.type, c.Key.id, c.Value);
		}
		info.FishInvenSlot += req.AddSlot;
		Save(info);
		return ResultUtil.CreateResult(new FishingFishInvenSlotAddResponse { SlotCount = info.FishInvenSlot });
	}

	// ---------- tienda ----------

	[BatchEndpoint(null)]
	public GameActionResult FishingShopBuyInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		long now = ResetTimes.NowMs();
		FishingShopBuyInfoResponse resp = new FishingShopBuyInfoResponse
		{
			DailyResetTime = ResetTimes.NextDaily(),
			WeeklyResetTime = ResetTimes.NextWeekly(),
			MonthlyResetTime = ResetTimes.NextMonthly()
		};
		foreach (FishingShopBuyDao b in _db.Queryable<FishingShopBuyDao>().Where(x => x.Uid == self).ToList())
		{
			if (b.ResetTime == 0 || b.ResetTime > now)
			{
				resp.BuyInfo.Add(new FishingShopBuyDBInfo { GroupId = b.GroupId, Id = b.ShopId, BuyCount = b.BuyCount });
			}
		}
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingShopBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingShopBuyRequest req = Parse(data, FishingShopBuyRequest.Parser);
		D.FishingBuyItemTable row = DesignCache.Get("FishingBuyItemTable", D.FishingBuyItemTable.Parser).FirstOrDefault(x => x.GroupId == req.GroupId && x.Id == req.Id);
		int count = Math.Max(1, req.BuyCount);
		if (row == null)
		{
			return Error();
		}
		long now = ResetTimes.NowMs();
		FishingShopBuyDao buy = _db.Queryable<FishingShopBuyDao>().First(x => x.Uid == self && x.GroupId == row.GroupId && x.ShopId == row.Id);
		int already = (buy != null && (buy.ResetTime == 0 || buy.ResetTime > now)) ? buy.BuyCount : 0;
		if (row.PurchaseLimitType != 0 && row.PurchaseLimitCount > 0 && already + count > row.PurchaseLimitCount)
		{
			return Error();
		}
		if (row.ItemType == TypeFishingItem)
		{
			int stack = DesignCache.Get("FishingItemTable", D.FishingItemTable.Parser).FirstOrDefault(x => x.Id == row.ItemId)?.StackCount ?? int.MaxValue;
			if (InventoryOps.GetBalance(_db, self, row.ItemType, row.ItemId) + (long)row.ItemCount * count > stack)
			{
				return Error();
			}
		}
		long price = (long)row.PriceCount * count;
		InventoryOps.SpendResult spent = InventoryOps.Spend(_db, self, row.PriceType, row.PriceId, price);
		if (!spent.Ok)
		{
			return Error();
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		bundle.ItemInfo.AddRange(spent.Changed);
		bundle.ItemInfo.Add(InventoryOps.Grant(_db, self, row.ItemType, row.ItemId, row.ItemCount * count));
		bundle.ViewItemInfo.Add(new ItemDBInfo { Type = row.ItemType, Id = row.ItemId, Count = row.ItemCount * count });
		if (buy == null)
		{
			_db.Insertable(new FishingShopBuyDao { Uid = self, GroupId = row.GroupId, ShopId = row.Id, BuyCount = count, ResetTime = ResetTimes.ForLimitType(row.PurchaseLimitType) }).ExecuteCommand();
		}
		else
		{
			buy.BuyCount = already + count;
			if (already == 0)
			{
				buy.ResetTime = ResetTimes.ForLimitType(row.PurchaseLimitType);
			}
			_db.Updateable(buy).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new FishingShopBuyResponse { RewardInfo = bundle });
	}

	// Precio de venta de un pez según su tamaño (FishingPricePremiumDefaultTable).
	private static long SellPrice(D.FishingSellItemTable row, D.FishingFishTable fish, int size)
	{
		double premium = 1.0;
		D.FishingPricePremiumDefaultTable table = DesignCache.Get("FishingPricePremiumDefaultTable", D.FishingPricePremiumDefaultTable.Parser).FirstOrDefault();
		if (table != null && fish != null && fish.MaxSize > fish.MinSize)
		{
			int ratio = (int)Math.Clamp((size - fish.MinSize) * 1000.0 / (fish.MaxSize - fish.MinSize), 0, 1000);
			for (int i = 0; i < table.ShopPricePremium.Count; i++)
			{
				if (ratio >= table.ShopMinSizeRatio[i] && ratio <= table.ShopMaxSizeRatio[i])
				{
					premium = table.ShopPricePremium[i];
					break;
				}
			}
		}
		return (long)Math.Round(row.PriceCount * premium);
	}

	[BatchEndpoint(null)]
	public GameActionResult FishingShopSell(string data, string uid)
	{
		long self = long.Parse(uid);
		FishingShopSellRequest req = Parse(data, FishingShopSellRequest.Parser);
		List<D.FishingSellItemTable> table = DesignCache.Get("FishingSellItemTable", D.FishingSellItemTable.Parser);
		Dictionary<(int type, int id), long> income = new Dictionary<(int, int), long>();
		List<long> sold = new List<long>();
		foreach (FishingShopSellItemDBInfo s in req.SellItemInfo)
		{
			D.FishingSellItemTable row = table.FirstOrDefault(x => x.GroupId == s.GroupId && x.Id == s.Id);
			FishingFishDao fish = _db.Queryable<FishingFishDao>().First(x => x.Uid == self && x.InvenIndex == s.InvenIndex);
			if (row == null || fish == null || fish.IsLock == 1 || row.ItemType != TypeFish || row.ItemId != fish.FishId || sold.Contains(fish.InvenIndex))
			{
				return Error();
			}
			(int, int) key = (row.PriceType, row.PriceId);
			income[key] = income.GetValueOrDefault(key) + SellPrice(row, Fish(fish.FishId), fish.Size);
			sold.Add(fish.InvenIndex);
		}
		_db.Deleteable<FishingFishDao>().Where(x => x.Uid == self && sold.Contains(x.InvenIndex)).ExecuteCommand();
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		foreach (KeyValuePair<(int type, int id), long> c in income)
		{
			if (c.Value > 0)
			{
				bundle.ItemInfo.Add(InventoryOps.Grant(_db, self, c.Key.type, c.Key.id, (int)Math.Min(int.MaxValue, c.Value)));
				bundle.ViewItemInfo.Add(new ItemDBInfo { Type = c.Key.type, Id = c.Key.id, Count = (int)Math.Min(int.MaxValue, c.Value) });
			}
		}
		return ResultUtil.CreateResult(new FishingShopSellResponse { RewardInfo = bundle });
	}

	// Datos de pesca que van en UserDBInfo (monedas, huecos, puntos multijugador).
	public void FillUser(long uid, UserDBInfo user)
	{
		FishingInfoDao info = Load(uid);
		user.FishingCoin = (int)Math.Min(int.MaxValue, InventoryOps.GetBalance(_db, uid, TypeFishingCoin, 0));
		user.FishingMultiAp = info.MultiAp;
		user.FishingFishInvenSlot = info.FishInvenSlot;
		user.FishingItemInvenSlot = info.ItemInvenSlot;
		user.FishingRodInvenSlot = DefaultRodSlots;
	}
}
