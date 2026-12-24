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

// Equipo, almacén, marcas, presets y forja/mejora/desmantelado encadenado (2.40.16).
public class GameEquipExtraService : IGameEquipExtraService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameEquipExtraService> _logger;

	public GameEquipExtraService(ISqlSugarClient db, ILogger<GameEquipExtraService> logger)
	{
		_db = db;
		_logger = logger;
	}

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private static EquipDBInfo ToEquipDb(EquipInfoDao e)
	{
		EquipDBInfo dbInfo = EquipmentManager.ConvertEquipDbInfo(e);
		dbInfo.Mark = e.Mark ?? "";
		return dbInfo;
	}

	internal static CharDBInfo? GetCharDb(ISqlSugarClient db, long uid, long charInvenIndex)
	{
		if (charInvenIndex <= 0) return null;
		CharInfoDao c = db.Queryable<CharInfoDao>().First(x => x.Uid == uid && x.InvenIndex == charInvenIndex);
		if (c == null) return null;
		return new CharDBInfo
		{
			InvenIndex = c.InvenIndex,
			Id = c.Id,
			Hp = c.Hp,
			Level = c.Level,
			CostumeId = c.CostumeId,
			Exp = c.Exp,
			UseCostume = c.UseCostume,
			TalentLevel = c.TalentLevel,
			TalentExp = c.TalentExp,
			SolidarityReward = c.SolidarityReward,
			ExpiryTime = c.ExpiryTime,
			ConnectPotentialCostume = c.ConnectPotentialCostume
		};
	}

	private bool SpendItems(long uid, IEnumerable<ItemDBInfo> items, List<ItemDBInfo>? consumeLog = null)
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
			if (InventoryOps.GetBalance(_db, uid, kv.Key.type, kv.Key.id) < kv.Value)
			{
				return false;
			}
		}
		foreach (var kv in totals)
		{
			InventoryOps.SpendResult sr = InventoryOps.Spend(_db, uid, kv.Key.type, kv.Key.id, kv.Value);
			if (!sr.Ok) return false;
			consumeLog?.AddRange(sr.Spent);
		}
		return true;
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipAddSlot(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipAddSlotRequest req = Parse(data, EquipAddSlotRequest.Parser);
		int add = req.AddSlot;
		if (add <= 0 || add > 500)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		// Coste deducido: 50 diamantes gratis por cada bloque de 10 espacios (mínimo 50).
		long cost = Math.Max(50, (add / 10) * 50L);
		InventoryOps.SpendResult sr = InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, cost);
		if (!sr.Ok)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		user.EquipSlot += add;
		_db.Updateable(user).UpdateColumns(x => new { x.EquipSlot }).ExecuteCommand();
		return ResultUtil.CreateResult(new EquipAddSlotResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipStorageAddSlot(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipStorageAddSlotRequest req = Parse(data, EquipStorageAddSlotRequest.Parser);
		int add = req.AddSlot;
		if (add <= 0 || add > 500)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		long cost = Math.Max(50, (add / 10) * 50L);
		InventoryOps.SpendResult sr = InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, cost);
		if (!sr.Ok)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		user.EquipStorageSlot += add;
		_db.Updateable(user).UpdateColumns(x => new { x.EquipStorageSlot }).ExecuteCommand();
		return ResultUtil.CreateResult(new EquipStorageAddSlotResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult PresetAddSlot(string data, string uid)
	{
		long self = long.Parse(uid);
		PresetAddSlotRequest req = Parse(data, PresetAddSlotRequest.Parser);
		int add = req.AddCount;
		if (add <= 0 || add > 50)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		long cost = add * 100L;
		InventoryOps.SpendResult sr = InventoryOps.Spend(_db, self, InventoryOps.FreeJewelry, 0, cost);
		if (!sr.Ok)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		user.PresetSlot += add;
		_db.Updateable(user).UpdateColumns(x => new { x.PresetSlot }).ExecuteCommand();
		return ResultUtil.CreateResult(new PresetAddSlotResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipLock(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipLockRequest req = Parse(data, EquipLockRequest.Parser);
		EquipInfoDao equip = _db.Queryable<EquipInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.InvenIndex);
		if (equip == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		equip.LockFlag = req.LockFlag;
		_db.Updateable(equip).UpdateColumns(x => new { x.LockFlag }).ExecuteCommand();
		return ResultUtil.CreateResult(new EquipLockResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipMarkSet(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipMarkSetRequest req = Parse(data, EquipMarkSetRequest.Parser);
		EquipInfoDao equip = _db.Queryable<EquipInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.EquipInvenIndex);
		if (equip == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		equip.Mark = (req.Mark ?? "").Trim();
		_db.Updateable(equip).UpdateColumns(x => new { x.Mark }).ExecuteCommand();
		return ResultUtil.CreateResult(new EquipMarkSetResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipMarkDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipMarkDeleteRequest req = Parse(data, EquipMarkDeleteRequest.Parser);
		EquipInfoDao equip = _db.Queryable<EquipInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.EquipInvenIndex);
		if (equip == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		equip.Mark = "";
		_db.Updateable(equip).UpdateColumns(x => new { x.Mark }).ExecuteCommand();
		return ResultUtil.CreateResult(new EquipMarkDeleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipMainOptChange(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipMainOptChangeRequest req = Parse(data, EquipMainOptChangeRequest.Parser);
		EquipInfoDao equip = _db.Queryable<EquipInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.InvenIndex);
		if (equip == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		List<object> opts = new List<object> { new { GroupId = req.GroupId, Id = req.Id } };
		equip.MainOption = JsonConvert.SerializeObject(opts);
		_db.Updateable(equip).UpdateColumns(x => new { x.MainOption }).ExecuteCommand();
		return ResultUtil.CreateResult(new EquipMainOptChangeResponse
		{
			CharInfo = GetCharDb(_db, self, equip.UseChar)
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipStorageInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, EquipStorageInfoRequest.Parser);
		List<EquipInfoDao> stored = _db.Queryable<EquipInfoDao>().Where(x => x.Uid == self && x.InStorage == 1).ToList();
		EquipStorageInfoResponse res = new EquipStorageInfoResponse();
		foreach (EquipInfoDao e in stored)
		{
			res.EquipInfo.Add(ToEquipDb(e));
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipStoragePut(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipStoragePutRequest req = Parse(data, EquipStoragePutRequest.Parser);
		if (req.EquipInfo == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		EquipInfoDao equip = _db.Queryable<EquipInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.EquipInfo.InvenIndex);
		if (equip == null || equip.UseChar > 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		equip.InStorage = 1;
		_db.Updateable(equip).UpdateColumns(x => new { x.InStorage }).ExecuteCommand();
		return ResultUtil.CreateResult(new EquipStoragePutResponse { EquipInfo = ToEquipDb(equip) });
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipStorageOut(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipStorageOutRequest req = Parse(data, EquipStorageOutRequest.Parser);
		if (req.EquipInfo == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		EquipInfoDao equip = _db.Queryable<EquipInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.EquipInfo.InvenIndex);
		if (equip == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		equip.InStorage = 0;
		_db.Updateable(equip).UpdateColumns(x => new { x.InStorage }).ExecuteCommand();
		return ResultUtil.CreateResult(new EquipStorageOutResponse { EquipInfo = ToEquipDb(equip) });
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipsUse(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipsUseRequest req = Parse(data, EquipsUseRequest.Parser);
		CharInfoDao ch = _db.Queryable<CharInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.CharIndex);
		if (ch == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		foreach (long eqIdx in req.EquipIndex.Distinct())
		{
			EquipInfoDao eq = _db.Queryable<EquipInfoDao>().First(x => x.Uid == self && x.InvenIndex == eqIdx);
			if (eq == null) continue;
			// Desequipar cualquier otro equipo en la misma ranura del personaje.
			List<EquipInfoDao> conflict = _db.Queryable<EquipInfoDao>()
				.Where(x => x.Uid == self && x.UseChar == req.CharIndex && x.SlotType == eq.SlotType && x.InvenIndex != eq.InvenIndex)
				.ToList();
			foreach (EquipInfoDao c in conflict)
			{
				c.UseChar = 0;
				_db.Updateable(c).UpdateColumns(x => new { x.UseChar }).ExecuteCommand();
			}
			eq.UseChar = req.CharIndex;
			eq.InStorage = 0;
			_db.Updateable(eq).UpdateColumns(x => new { x.UseChar, x.InStorage }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new EquipsUseResponse { CharInfo = GetCharDb(_db, self, req.CharIndex) });
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipsClear(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipsClearRequest req = Parse(data, EquipsClearRequest.Parser);
		EquipsClearResponse res = new EquipsClearResponse();
		HashSet<long> touchedChars = new HashSet<long>();
		foreach (EquipClearInfo ci in req.ClearInfo)
		{
			touchedChars.Add(ci.CharInvenIndex);
			foreach (long eqIdx in ci.EquipInvenIndex)
			{
				EquipInfoDao eq = _db.Queryable<EquipInfoDao>().First(x => x.Uid == self && x.InvenIndex == eqIdx);
				if (eq == null) continue;
				eq.UseChar = 0;
				_db.Updateable(eq).UpdateColumns(x => new { x.UseChar }).ExecuteCommand();
			}
		}
		foreach (long cid in touchedChars)
		{
			CharDBInfo? cdb = GetCharDb(_db, self, cid);
			if (cdb != null) res.CharInfo.Add(cdb);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult PresetUse(string data, string uid)
	{
		long self = long.Parse(uid);
		PresetUseRequest req = Parse(data, PresetUseRequest.Parser);
		PresetInfoDao preset = _db.Queryable<PresetInfoDao>().First(x => x.Uid == self && x.Slot == req.Slot);
		if (preset == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		PresetUseResponse res = new PresetUseResponse();
		// Mismo formato con el que lo guarda PresetSave.
		List<PresetDeckDBInfo> saved = string.IsNullOrWhiteSpace(preset.DeckInfo) ? null : JsonConvert.DeserializeObject<List<PresetDeckDBInfo>>(preset.DeckInfo);
		List<PresetDeckDBInfo> used = PresetApply.Apply(_db, self, saved ?? new List<PresetDeckDBInfo>(), res.CharEquipInfo);
		if (used.Count == 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		List<DeckInfoDao> rows = used.Select(d => new DeckInfoDao { Uid = self, CharInvenIndex = d.DeckBaseInfo.CharInvenIndex, Position = d.DeckBaseInfo.Position, Sequence = d.DeckBaseInfo.Sequence }).ToList();
		DeckFix.AssignPositions(rows);
		_db.Deleteable<DeckInfoDao>().Where(x => x.Uid == self).ExecuteCommand();
		_db.Insertable(rows).ExecuteCommand();
		foreach (DeckInfoDao r in rows)
		{
			res.DeckInfo.Add(new DeckDBInfo { CharInvenIndex = r.CharInvenIndex, Position = r.Position, Sequence = r.Sequence });
			res.CharInfo.Add(GetCharDb(_db, self, r.CharInvenIndex));
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipPresetSave(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipPresetSaveRequest req = Parse(data, EquipPresetSaveRequest.Parser);
		if (req.Slot <= 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		string itemsJson = JsonConvert.SerializeObject(req.EquipInfo.Select(x => new { x.EquipType, x.EquipInvenIndex }).ToList());
		EquipPresetInfoDao row = _db.Queryable<EquipPresetInfoDao>()
			.First(x => x.Uid == self && x.CharInvenIndex == req.CharInvenIndex && x.Slot == req.Slot);
		if (row == null)
		{
			_db.Insertable(new EquipPresetInfoDao
			{
				Uid = self,
				CharInvenIndex = req.CharInvenIndex,
				Slot = req.Slot,
				PresetName = req.PresetName ?? "",
				PresetResourceId = req.PresetResourceId,
				PresetResourceColor = req.PresetResourceColor,
				EquipItemsJson = itemsJson
			}).ExecuteCommand();
		}
		else
		{
			row.PresetName = req.PresetName ?? "";
			row.PresetResourceId = req.PresetResourceId;
			row.PresetResourceColor = req.PresetResourceColor;
			row.EquipItemsJson = itemsJson;
			_db.Updateable(row).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new EquipPresetSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipPresetNameChange(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipPresetNameChangeRequest req = Parse(data, EquipPresetNameChangeRequest.Parser);
		EquipPresetInfoDao row = _db.Queryable<EquipPresetInfoDao>()
			.First(x => x.Uid == self && x.CharInvenIndex == req.CharInvenIndex && x.Slot == req.Slot);
		if (row == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		row.PresetName = (req.PresetName ?? "").Trim();
		row.PresetResourceId = req.PresetResourceId;
		row.PresetResourceColor = req.PresetResourceColor;
		_db.Updateable(row).ExecuteCommand();
		return ResultUtil.CreateResult(new EquipPresetNameChangeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipRankUpgradeBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipRankUpgradeBuyRequest req = Parse(data, EquipRankUpgradeBuyRequest.Parser);
		EquipInfoDao eq = _db.Queryable<EquipInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.EquipInvenIndex);
		if (eq == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (req.UseItemInfo.Count > 0 && !SpendItems(self, req.UseItemInfo))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		D.EquipmentRankChangeItemTable? rankItem = DesignCache.Get("EquipmentRankChangeItemTable", D.EquipmentRankChangeItemTable.Parser)
			.FirstOrDefault(x => x.Id == req.ProductId);
		int[] newRank = (rankItem != null && rankItem.RankType.Count >= 3)
			? rankItem.RankType.Take(3).ToArray()
			: new[] { 4, 4, 4 };
		eq.Rank = JsonConvert.SerializeObject(newRank);
		_db.Updateable(eq).UpdateColumns(x => new { x.Rank }).ExecuteCommand();

		EquipRankUpgradeBuyResponse res = new EquipRankUpgradeBuyResponse
		{
			CharInfo = GetCharDb(_db, self, eq.UseChar)
		};
		res.Rank.AddRange(newRank);
		return ResultUtil.CreateResult(res);
	}

	private EquipInfoDao CreateCraftedEquip(long uid, int makingId, int targetLevel)
	{
		D.EquipmentMakingTable? mk = EquipmentManager.GetEquipmentMakingTableById(makingId);
		int equipId = mk?.ResultItemId ?? 10010;
		D.EquipmentTable? et = DesignCache.Get("EquipmentTable", D.EquipmentTable.Parser).FirstOrDefault(x => x.Id == equipId);
		EquipInfoDao eq = new EquipInfoDao
		{
			Uid = uid,
			Id = equipId,
			SlotType = et?.SlotType ?? 0,
			Level = Math.Clamp(targetLevel, 0, 9),
			Rank = "[0, 0, 0]",
			MainOption = "[]",
			SubOption = "[]"
		};
		eq.InvenIndex = _db.Insertable(eq).ExecuteReturnIdentity();
		return eq;
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipFromMakingToUpgrade(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipFromMakingToUpgradeRequest req = Parse(data, EquipFromMakingToUpgradeRequest.Parser);
		List<ItemDBInfo> consumed = new List<ItemDBInfo>();
		if (req.MakingItemInfo.Count > 0 && !SpendItems(self, req.MakingItemInfo, consumed))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		int goldUsed = Math.Max(0, Math.Min(req.UpgradeGoldLimit > 0 ? req.UpgradeGoldLimit : 5000, Math.Max(1, req.UpgradeTargetLevel) * 500));
		if (goldUsed > 0)
		{
			InventoryOps.SpendResult sr = InventoryOps.Spend(_db, self, InventoryOps.Gold, 0, goldUsed);
			if (!sr.Ok) return ResultUtil.CreateErrorResult(-1);
			consumed.AddRange(sr.Spent);
		}
		EquipInfoDao eq = CreateCraftedEquip(self, req.MakingId, req.UpgradeTargetLevel);
		EquipFromMakingToUpgradeResponse res = new EquipFromMakingToUpgradeResponse
		{
			AddTalentExp = 10,
			EquipInfo = ToEquipDb(eq),
			ResultType = Define_EquipUpgradeResultType.UpgradeSuccess,
			TryCount = Math.Max(1, req.UpgradeCount),
			UpgradeUsedGold = goldUsed
		};
		res.ConsumeItemInfo.AddRange(consumed);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipFromMakingToBreak(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipFromMakingToBreakRequest req = Parse(data, EquipFromMakingToBreakRequest.Parser);
		BreakRun run = MakeAndBreak(self, req.CastingCharInvenIndex, req.MakingId, 1, req.UpgradeTargetLevel, req.UpgradeGoldLimit);
		if (run == null) return ResultUtil.CreateErrorResult(-1);
		EquipFromMakingToBreakResponse res = new EquipFromMakingToBreakResponse { AddTalentExp = run.TalentExp, ResultType = run.Result, TryCount = run.Tries, UpgradeUsedGold = (int)run.Gold, RewardInfoBundle = run.Bundle };
		res.ConsumeItemInfo.AddRange(run.Consumed);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipFromUpgradeToBreak(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipFromUpgradeToBreakRequest req = Parse(data, EquipFromUpgradeToBreakRequest.Parser);
		EquipInfoDao eq = _db.Queryable<EquipInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.EquipInvenIndex);
		D.EquipmentTable t = eq == null ? null : DesignCache.Get("EquipmentTable", D.EquipmentTable.Parser).FirstOrDefault(x => x.Id == eq.Id);
		if (t == null || eq.LockFlag != 0 || eq.UseChar > 0) return ResultUtil.CreateErrorResult(-1);
		BreakRun run = new BreakRun();
		int level = UpgradeTo(self, t, eq.Level, req.UpgradeTargetLevel, req.UpgradeGoldLimit, run);
		_db.Deleteable<EquipInfoDao>().Where(x => x.InvenIndex == eq.InvenIndex).ExecuteCommand();
		BreakGain(self, t, level, run.Bundle);
		EquipFromUpgradeToBreakResponse res = new EquipFromUpgradeToBreakResponse { ResultType = run.Result, TryCount = run.Tries, UpgradeUsedGold = (int)run.Gold, RewardInfoBundle = run.Bundle };
		res.ConsumeItemInfo.AddRange(run.Consumed);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipMakingToBreakAuto(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipMakingToBreakAutoRequest req = Parse(data, EquipMakingToBreakAutoRequest.Parser);
		BreakRun run = MakeAndBreak(self, req.CastingCharInvenIndex, req.MakingId, Math.Max(1, req.MakingCount), req.UpgradeTargetLevel, 0);
		if (run == null) return ResultUtil.CreateErrorResult(-1);
		EquipMakingToBreakAutoResponse res = new EquipMakingToBreakAutoResponse { AddTalentExp = run.TalentExp, ResultType = run.Result, TryCount = run.Tries, RewardInfoBundle = run.Bundle };
		res.ConsumeItemInfo.AddRange(run.Consumed);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipUpgradeToBreakAuto(string data, string uid)
	{
		long self = long.Parse(uid);
		EquipUpgradeToBreakAutoRequest req = Parse(data, EquipUpgradeToBreakAutoRequest.Parser);
		BreakRun run = new BreakRun();
		int broken = 0;
		foreach (long idx in req.EquipInvenIndex.Distinct())
		{
			EquipInfoDao eq = _db.Queryable<EquipInfoDao>().First(x => x.Uid == self && x.InvenIndex == idx);
			D.EquipmentTable t = eq == null ? null : DesignCache.Get("EquipmentTable", D.EquipmentTable.Parser).FirstOrDefault(x => x.Id == eq.Id);
			if (t == null || eq.LockFlag != 0 || eq.UseChar > 0) continue;
			int level = UpgradeTo(self, t, eq.Level, req.UpgradeTargetLevel, 0, run);
			_db.Deleteable<EquipInfoDao>().Where(x => x.InvenIndex == eq.InvenIndex).ExecuteCommand();
			BreakGain(self, t, level, run.Bundle);
			broken++;
		}
		if (broken == 0) return ResultUtil.CreateErrorResult(-1);
		return ResultUtil.CreateResult(new EquipUpgradeToBreakAutoResponse { ResultType = run.Result, TryCount = run.Tries, RewardInfoBundle = run.Bundle });
	}

	private sealed class BreakRun
	{
		public RewardDBInfoBundle Bundle = new RewardDBInfoBundle();
		public List<ItemDBInfo> Consumed = new List<ItemDBInfo>();
		public long Gold;
		public int Tries;
		public int TalentExp;
		public Define_EquipUpgradeResultType Result = Define_EquipUpgradeResultType.UpgradeSuccess;
	}

	private static readonly Random _breakRng = new Random();

	private static D.EquipmentGrowthTable Growth(D.EquipmentTable t, int level)
	{
		return DesignCache.Get("EquipmentGrowthTable", D.EquipmentGrowthTable.Parser).FirstOrDefault(x => x.GroupId == t.GrowthGroupId && x.Id == level);
	}

	// Mejora con el coste y la probabilidad reales de EquipmentGrowthTable hasta el nivel objetivo (o hasta quedarse sin oro/materiales).
	private int UpgradeTo(long uid, D.EquipmentTable t, int level, int target, int goldLimit, BreakRun run)
	{
		int goal = Math.Min(target <= 0 ? level : target, t.MaxLevel);
		int guard = 0;
		while (level < goal && guard++ < 500)
		{
			D.EquipmentGrowthTable g = Growth(t, level);
			if (g == null) break;
			List<(int, int, long)> cost = InventoryOps.Costs(g.UpgradeItemType, g.UpgradeItemId, g.UpgradeItemCount).ToList();
			long stepGold = cost.Where(c => c.Item1 == InventoryOps.Gold).Sum(c => c.Item3);
			if (goldLimit > 0 && run.Gold + stepGold > goldLimit) { run.Result = Define_EquipUpgradeResultType.UpgradeStopGoldLimit; break; }
			InventoryOps.SpendResult paid = InventoryOps.SpendAll(_db, uid, cost);
			if (!paid.Ok) { run.Result = Define_EquipUpgradeResultType.UpgradeStopNotEnough; break; }
			run.Consumed.AddRange(paid.Spent);
			run.Gold += stepGold;
			run.Tries++;
			if (_breakRng.NextDouble() < Convert.ToDouble(g.UpgradeSuccessRatio)) level++;
		}
		return level;
	}

	// Lo que devuelve desmontar una pieza a ese nivel (breakResultItem* de EquipmentGrowthTable).
	private void BreakGain(long uid, D.EquipmentTable t, int level, RewardDBInfoBundle bundle)
	{
		D.EquipmentGrowthTable g = Growth(t, level) ?? Growth(t, 0);
		if (g != null) TableReward.Give(_db, uid, g.BreakResultItemType, g.BreakResultItemId, g.BreakResultItemCount, bundle);
	}

	// Fabricar (materiales de EquipmentMakingTable, nivel de talento), mejorar y desmontar al momento.
	private BreakRun MakeAndBreak(long uid, long charIndex, int makingId, int count, int target, int goldLimit)
	{
		CharInfoDao ch = _db.Queryable<CharInfoDao>().First(x => x.Uid == uid && x.InvenIndex == charIndex);
		D.EquipmentMakingTable mk = DesignCache.Get("EquipmentMakingTable", D.EquipmentMakingTable.Parser).FirstOrDefault(x => x.Id == makingId);
		if (ch == null || mk == null || ch.TalentLevel < mk.TalentLevel) return null;
		InventoryOps.SpendResult paid = InventoryOps.SpendAll(_db, uid, InventoryOps.Costs(mk.MaterialItemType, mk.MaterialItemId, mk.MaterialItemCount, count));
		if (!paid.Ok) return null;
		BreakRun run = new BreakRun();
		run.Consumed.AddRange(paid.Spent);
		var box = RewardManager.GetRewardGroupTableByRandomBoxId(mk.ResultItemId);
		List<D.EquipmentTable> made = box == null ? new List<D.EquipmentTable>() : Bd2.Server.Common.Utils.RandomUtil.GetRandomEquipmentList(box, count);
		foreach (D.EquipmentTable t in made)
		{
			int lvl = UpgradeTo(uid, t, 0, target, goldLimit, run);
			BreakGain(uid, t, lvl, run.Bundle);
		}
		// Experiencia de talento como al fabricar normalmente, sin pasar del tope del nivel actual.
		var cd = CharManager.GetCharData(ch.Id);
		var talent = cd == null ? null : TalentManager.GetTalent(cd.TalentId);
		var skill = talent == null ? null : TalentManager.GetTalentSkill(talent.TalentSkillGroupId, ch.TalentLevel);
		if (skill != null)
		{
			int cap = 0;
			for (int i = 1; i <= ch.TalentLevel; i++) cap += TalentManager.GetTalentGrowth(talent.GrowthGroupId, i)?.NeedExp ?? 0;
			int before = ch.TalentExp;
			ch.TalentExp = Math.Min(cap, ch.TalentExp + skill.GetExp * made.Count);
			run.TalentExp = ch.TalentExp - before;
			_db.Updateable(ch).UpdateColumns(x => new { x.TalentExp }).ExecuteCommand();
		}
		return run;
	}
}
