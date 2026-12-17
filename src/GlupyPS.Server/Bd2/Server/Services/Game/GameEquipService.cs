using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using AutoMapper;
using Bd2.Server.Common.Cache;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using Google.Protobuf.Collections;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameEquipService : IGameEquipService
{
	private readonly ILogger<GameEquipService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	private readonly IActionService _actionService;

	public GameEquipService(ISqlSugarClient db, ILogger<GameEquipService> logger, IMapper mapper, IActionService actionService)
	{
		_mapper = mapper;
		_db = db;
		_logger = logger;
		_actionService = actionService;
	}

	public async Task<GameActionResult> EquipInfo(string uid)
	{
		List<EquipInfoDao> dao = await _db.Queryable<EquipInfoDao>().Where((Expression<Func<EquipInfoDao, bool>>)((EquipInfoDao it) => it.Uid == long.Parse(uid))).ToListAsync();
		EquipInfoResponse equipInfoResponse = new EquipInfoResponse();
		equipInfoResponse.EquipInfo.AddRange((IEnumerable<EquipDBInfo>)EquipmentManager.ConvertEquipDbInfo(dao));
		return ResultUtil.CreateResult(equipInfoResponse);
	}

	private static GameActionResult Fail()
	{
		return ResultUtil.CreateErrorResult(-1);
	}

	private static readonly Random _rng = new Random();

	private EquipInfoDao OwnEquip(long uid, long invenIndex)
	{
		return _db.Queryable<EquipInfoDao>().First(x => x.Uid == uid && x.InvenIndex == invenIndex);
	}

	private CharDBInfo CharOf(long charIndex)
	{
		if (charIndex == 0)
		{
			return null;
		}
		CharInfoDao c = _db.Queryable<CharInfoDao>().First(x => x.InvenIndex == charIndex);
		return c == null ? null : ((IMapperBase)_mapper).Map<CharDBInfo>((object)c);
	}

	private static Bd2.Server.Common.Proto.Design.common.EquipmentGrowthTable GrowthRow(EquipmentTable t, int level)
	{
		return Bd2.Server.Common.DB.DesignCache.Get("EquipmentGrowthTable", Bd2.Server.Common.Proto.Design.common.EquipmentGrowthTable.Parser).FirstOrDefault(x => x.GroupId == t.GrowthGroupId && x.Id == level);
	}

	private static IEnumerable<(int, int, long)> UpgradeCost(Bd2.Server.Common.Proto.Design.common.EquipmentGrowthTable row)
	{
		return InventoryOps.Costs(row.UpgradeItemType, row.UpgradeItemId, row.UpgradeItemCount);
	}

	private static IEnumerable<(int, int, long)> SmeltCost(EquipmentTable t)
	{
		var g = Bd2.Server.Common.DB.DesignCache.Get("EquipmentGradeTable", Bd2.Server.Common.Proto.Design.common.EquipmentGradeTable.Parser).FirstOrDefault(x => x.Id == t.Grade);
		return g == null ? Enumerable.Empty<(int, int, long)>() : InventoryOps.Costs(g.RankSmeltItemType, g.RankSmeltItemId, g.RankSmeltItemCount).ToList();
	}

	// Sube un nivel: cada 3 niveles se añade una opción secundaria y su rango.
	private static void LevelUp(EquipInfoDao e, EquipmentTable t)
	{
		e.Level++;
		if (e.Level % 3 != 0)
		{
			return;
		}
		int slot = e.Level / 3 - 1;
		if (slot >= t.SubOptionGroupId.Count)
		{
			return;
		}
		List<EquipOptionInfo> subs = string.IsNullOrEmpty(e.SubOption) ? new List<EquipOptionInfo>() : (JsonConvert.DeserializeObject<List<EquipOptionInfo>>(e.SubOption) ?? new List<EquipOptionInfo>());
		EquipmentOptionTable opt = EquipmentManager.GetRandomEquipmentOptions(t.SubOptionGroupId[slot]);
		if (opt != null && subs.Count <= slot)
		{
			subs.Add(new EquipOptionInfo { Id = opt.Id, GroupId = opt.GroupId });
		}
		e.SubOption = JsonConvert.SerializeObject(subs);
		int[] rank = string.IsNullOrEmpty(e.Rank) ? new int[t.SubOptionGroupId.Count] : (JsonConvert.DeserializeObject<int[]>(e.Rank) ?? new int[t.SubOptionGroupId.Count]);
		if (slot < rank.Length)
		{
			rank[slot] = _rng.Next(1, 5);
		}
		e.Rank = JsonConvert.SerializeObject(rank);
	}

	// Refinado: nuevos rangos al azar; se quedan solo si mejoran la suma.
	private static bool Smelt(EquipInfoDao e, out int[] rolled)
	{
		int[] current = string.IsNullOrEmpty(e.Rank) ? new int[3] : (JsonConvert.DeserializeObject<int[]>(e.Rank) ?? new int[3]);
		rolled = RandomUtil.EquipSmeltingRandom();
		if (rolled.Sum() > current.Sum())
		{
			e.Rank = JsonConvert.SerializeObject(rolled);
			return true;
		}
		return false;
	}

	public async Task<GameActionResult> EquipSmelting(EquipSmeltingRequest req, string uid)
	{
		await Task.CompletedTask;
		long u = long.Parse(uid);
		EquipInfoDao e = OwnEquip(u, req.InvenIndex);
		EquipmentTable t = e == null ? null : EquipmentManager.GetEquipmentById(e.Id);
		if (t == null || !InventoryOps.SpendAll(_db, u, SmeltCost(t)).Ok)
		{
			return Fail();
		}
		bool better = Smelt(e, out int[] rolled);
		if (better)
		{
			_db.Updateable(e).ExecuteCommand();
		}
		EquipSmeltingResponse r = new EquipSmeltingResponse
		{
			ResultType = better ? Define_EquipUpgradeResultType.UpgradeSuccess : Define_EquipUpgradeResultType.UpgradeFail,
			EquipInfo = EquipmentManager.ConvertEquipDbInfo(e),
			CharInfo = CharOf(e.UseChar),
			RewardInfoBundle = new RewardDBInfoBundle()
		};
		r.ResultGrade.AddRange(rolled);
		return ResultUtil.CreateResult(r);
	}

	public async Task<GameActionResult> EquipSequenceSmelting(EquipSequenceSmeltingRequest req, string uid)
	{
		await Task.CompletedTask;
		long u = long.Parse(uid);
		EquipInfoDao e = OwnEquip(u, req.InvenIndex);
		EquipmentTable t = e == null ? null : EquipmentManager.GetEquipmentById(e.Id);
		if (t == null || req.SmeltingCount <= 0)
		{
			return Fail();
		}
		List<(int, int, long)> cost = SmeltCost(t).ToList();
		EquipSequenceSmeltingResponse r = new EquipSequenceSmeltingResponse { ResultType = Define_EquipUpgradeResultType.UpgradeStopMaxTryCount, RewardInfoBundle = new RewardDBInfoBundle() };
		Dictionary<(int, int), long> used = new Dictionary<(int, int), long>();
		bool changed = false;
		int tries = 0;
		for (; tries < req.SmeltingCount; tries++)
		{
			if (!InventoryOps.SpendAll(_db, u, cost).Ok)
			{
				r.ResultType = Define_EquipUpgradeResultType.UpgradeStopNotEnough;
				foreach ((int ty, int id, long n) in cost)
				{
					r.LackItemInfo.Add(new ItemDBInfo { Type = ty, Id = id, Count = (int)n });
				}
				break;
			}
			foreach ((int ty, int id, long n) in cost)
			{
				used[(ty, id)] = used.GetValueOrDefault((ty, id)) + n;
			}
			if (Smelt(e, out _))
			{
				changed = true;
				r.SuccessCount++;
				int sum = JsonConvert.DeserializeObject<int[]>(e.Rank).Sum();
				if (req.TargetScore > 0 && sum >= req.TargetScore)
				{
					tries++;
					r.ResultType = Define_EquipUpgradeResultType.UpgradeStopSuccess;
					break;
				}
			}
		}
		if (changed)
		{
			_db.Updateable(e).ExecuteCommand();
		}
		r.TryCount = tries;
		foreach (KeyValuePair<(int, int), long> kv in used)
		{
			r.ConsumeItemInfo.Add(new ItemDBInfo { Type = kv.Key.Item1, Id = kv.Key.Item2, Count = (int)kv.Value });
		}
		r.EquipInfo = EquipmentManager.ConvertEquipDbInfo(e);
		r.CharInfo = CharOf(e.UseChar);
		return ResultUtil.CreateResult(r);
	}

	public async Task<GameActionResult> EquipClear(EquipClearRequest equipClear, string uid)
	{
		await Task.CompletedTask;
		EquipInfoDao e = OwnEquip(long.Parse(uid), equipClear.EquipIndex);
		if (e == null)
		{
			return Fail();
		}
		e.UseChar = 0;
		_db.Updateable(e).UpdateColumns(x => new { x.UseChar }).ExecuteCommand();
		return ResultUtil.CreateResult(new EquipClearResponse { CharInfo = CharOf(equipClear.CharIndex) });
	}

	// Equipar: quita la pieza que el personaje tenía en esa ranura y, si la nueva la llevaba otro, se la quita a él.
	private bool Equip(long uid, long equipIndex, long charIndex)
	{
		EquipInfoDao e = OwnEquip(uid, equipIndex);
		if (e == null || (e.InStorage ?? 0) == 1 || !_db.Queryable<CharInfoDao>().Any(x => x.Uid == uid && x.InvenIndex == charIndex))
		{
			return false;
		}
		foreach (EquipInfoDao old in _db.Queryable<EquipInfoDao>().Where(x => x.Uid == uid && x.UseChar == charIndex && x.SlotType == e.SlotType && x.InvenIndex != e.InvenIndex).ToList())
		{
			old.UseChar = 0;
			_db.Updateable(old).UpdateColumns(x => new { x.UseChar }).ExecuteCommand();
		}
		e.UseChar = charIndex;
		_db.Updateable(e).UpdateColumns(x => new { x.UseChar }).ExecuteCommand();
		return true;
	}

	public async Task<GameActionResult> EquipUse(EquipUseRequest equipUse, string uid)
	{
		await Task.CompletedTask;
		return Equip(long.Parse(uid), equipUse.EquipIndex, equipUse.CharIndex)
			? ResultUtil.CreateResult(new EquipUseResponse { CharInfo = CharOf(equipUse.CharIndex) })
			: Fail();
	}

	public async Task<GameActionResult> EquipChange(EquipChangeRequest equipChange, string uid)
	{
		await Task.CompletedTask;
		return Equip(long.Parse(uid), equipChange.EquipIndex, equipChange.CharIndex)
			? ResultUtil.CreateResult(new EquipChangeResponse { CharInfo = CharOf(equipChange.CharIndex) })
			: Fail();
	}

	public async Task<GameActionResult> EquipBatchUse(EquipBatchUseRequest equipBatchUse, string uid)
	{
		await Task.CompletedTask;
		long u = long.Parse(uid);
		EquipBatchUseResponse r = new EquipBatchUseResponse();
		foreach (EquipBatchUseInfo info in equipBatchUse.EquipBatchInfo)
		{
			if (!_db.Queryable<CharInfoDao>().Any(x => x.Uid == u && x.InvenIndex == info.CharInvenIndex))
			{
				return Fail();
			}
			List<long> wanted = info.EquipInvenIndex.Where(x => x != 0).ToList();
			foreach (EquipInfoDao old in _db.Queryable<EquipInfoDao>().Where(x => x.Uid == u && x.UseChar == info.CharInvenIndex).ToList().Where(x => !wanted.Contains(x.InvenIndex)))
			{
				old.UseChar = 0;
				_db.Updateable(old).UpdateColumns(x => new { x.UseChar }).ExecuteCommand();
			}
			foreach (long idx in wanted)
			{
				Equip(u, idx, info.CharInvenIndex);
			}
			r.CharInfo.Add(CharOf(info.CharInvenIndex));
		}
		return ResultUtil.CreateResult(r);
	}

	// Mejora: cuesta lo de EquipmentGrowthTable del nivel actual y sale bien según upgradeSuccessRatio.
	public async Task<GameActionResult> EquipUpgrade(EquipUpgradeRequest equipUpgrade, string uid)
	{
		await Task.CompletedTask;
		long u = long.Parse(uid);
		EquipInfoDao e = OwnEquip(u, equipUpgrade.InvenIndex);
		EquipmentTable t = e == null ? null : EquipmentManager.GetEquipmentById(e.Id);
		var row = t == null ? null : GrowthRow(t, e.Level);
		if (row == null || e.Level >= t.MaxLevel)
		{
			return Fail();
		}
		if (!InventoryOps.SpendAll(_db, u, UpgradeCost(row)).Ok)
		{
			return Fail();
		}
		bool ok = _rng.NextDouble() < Convert.ToDouble(row.UpgradeSuccessRatio);
		if (ok)
		{
			LevelUp(e, t);
			_db.Updateable(e).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new EquipUpgradeResponse
		{
			EquipInfo = EquipmentManager.ConvertEquipDbInfo(e),
			ResultType = ok ? Define_EquipUpgradeResultType.UpgradeSuccess : Define_EquipUpgradeResultType.UpgradeFail,
			CharInfo = CharOf(e.UseChar)
		});
	}

	// Mejora en serie: repite hasta el nivel objetivo, el máximo de intentos, el límite de oro o la falta de materiales.
	public async Task<GameActionResult> EquipSequenceUpgrade(EquipSequenceUpgradeRequest req, string uid)
	{
		await Task.CompletedTask;
		long u = long.Parse(uid);
		EquipInfoDao e = OwnEquip(u, req.InvenIndex);
		EquipmentTable t = e == null ? null : EquipmentManager.GetEquipmentById(e.Id);
		if (t == null || req.UpgradeCount <= 0)
		{
			return Fail();
		}
		int target = req.UpgradeTargetLevel > 0 ? Math.Min(req.UpgradeTargetLevel, t.MaxLevel) : t.MaxLevel;
		EquipSequenceUpgradeResponse r = new EquipSequenceUpgradeResponse { ResultType = Define_EquipUpgradeResultType.UpgradeStopMaxTryCount };
		Dictionary<(int, int), long> used = new Dictionary<(int, int), long>();
		long gold = 0;
		int tries = 0;
		for (; tries < req.UpgradeCount; tries++)
		{
			if (e.Level >= t.MaxLevel)
			{
				r.ResultType = Define_EquipUpgradeResultType.UpgradeStopMaxLevel;
				break;
			}
			if (e.Level >= target)
			{
				r.ResultType = Define_EquipUpgradeResultType.UpgradeStopTargetLevel;
				break;
			}
			var row = GrowthRow(t, e.Level);
			if (row == null)
			{
				r.ResultType = Define_EquipUpgradeResultType.UpgradeStopMaxLevel;
				break;
			}
			List<(int, int, long)> cost = UpgradeCost(row).ToList();
			long stepGold = cost.Where(c => c.Item1 == InventoryOps.Gold).Sum(c => c.Item3);
			if (req.UpgradeGoldLimit > 0 && gold + stepGold > req.UpgradeGoldLimit)
			{
				r.ResultType = Define_EquipUpgradeResultType.UpgradeStopGoldLimit;
				break;
			}
			if (!InventoryOps.SpendAll(_db, u, cost).Ok)
			{
				r.ResultType = Define_EquipUpgradeResultType.UpgradeStopNotEnough;
				foreach ((int ty, int id, long n) in cost)
				{
					r.LackItemInfo.Add(new ItemDBInfo { Type = ty, Id = id, Count = (int)n });
				}
				break;
			}
			gold += stepGold;
			foreach ((int ty, int id, long n) in cost)
			{
				used[(ty, id)] = used.GetValueOrDefault((ty, id)) + n;
			}
			if (_rng.NextDouble() < Convert.ToDouble(row.UpgradeSuccessRatio))
			{
				LevelUp(e, t);
			}
		}
		if (tries >= req.UpgradeCount && e.Level >= target)
		{
			r.ResultType = Define_EquipUpgradeResultType.UpgradeStopTargetLevel;
		}
		_db.Updateable(e).ExecuteCommand();
		r.TryCount = tries;
		r.UpgradeUsedGold = (int)gold;
		foreach (KeyValuePair<(int, int), long> kv in used)
		{
			r.ConsumeItemInfo.Add(new ItemDBInfo { Type = kv.Key.Item1, Id = kv.Key.Item2, Count = (int)kv.Value });
		}
		r.EquipInfo = EquipmentManager.ConvertEquipDbInfo(e);
		r.CharInfo = CharOf(e.UseChar);
		return ResultUtil.CreateResult(r);
	}

	public async Task<GameActionResult> EquipOptionReRoll(EquipOptionReRollRequest req, string uid)
	{
		EquipInfoDao equipInfoDao = OwnEquip(long.Parse(uid), req.EquipInvenIndex);
		if (equipInfoDao == null || string.IsNullOrEmpty(equipInfoDao.MainOption) || !InventoryOps.SpendDeclared(_db, long.Parse(uid), req.ConsumeItem).Ok)
		{
			return Fail();
		}
		List<EquipOptionInfo> list = JsonConvert.DeserializeObject<List<EquipOptionInfo>>(equipInfoDao.MainOption);
		List<EquipOptionInfo> list2 = string.IsNullOrEmpty(equipInfoDao.SubOption) ? new List<EquipOptionInfo>() : JsonConvert.DeserializeObject<List<EquipOptionInfo>>(equipInfoDao.SubOption);
		if (list.Count > 1 && req.MainOptLock.Count > 1 && !req.MainOptLock[1])
		{
			EquipmentOptionTable randomEquipmentOptions = EquipmentManager.GetRandomEquipmentOptions(list[1].GroupId);
			list[1].GroupId = randomEquipmentOptions.GroupId;
			list[1].Id = randomEquipmentOptions.Id;
		}
		for (int num = 0; num < req.SubOptLock.Count && num < list2.Count; num++)
		{
			if (!req.SubOptLock[num])
			{
				EquipmentOptionTable randomEquipmentOptions2 = EquipmentManager.GetRandomEquipmentOptions(list2[num].GroupId);
				list2[num].Id = randomEquipmentOptions2.Id;
				list2[num].GroupId = randomEquipmentOptions2.GroupId;
			}
		}
		EquipOptionReRollResponse equipOptionReRollResponse = new EquipOptionReRollResponse();
		equipOptionReRollResponse.SubOption.AddRange((IEnumerable<EquipOptionInfo>)list2);
		equipOptionReRollResponse.MainOption.AddRange((IEnumerable<EquipOptionInfo>)list);
		string value = JsonConvert.SerializeObject((object)list) + "|" + JsonConvert.SerializeObject((object)list2);
		EquipOptionReRollCache.CacheInsertAddMinutes(uid, value, 10);
		return ResultUtil.CreateResult(equipOptionReRollResponse);
	}

	public async Task<GameActionResult> EquipOptionReRollConfirm(EquipOptionReRollConfirmRequest req, string uid)
	{
		EquipOptionReRollConfirmResponse equipOptionReRollConfirmResponse = new EquipOptionReRollConfirmResponse();
		if (req.IsConfirm)
		{
			string text = (string)EquipOptionReRollCache.CacheValue(uid);
			string[] parts = text.Split('|');
			await _db.Updateable<EquipInfoDao>().SetColumns((Expression<Func<EquipInfoDao, bool>>)((EquipInfoDao x) => x.MainOption == parts[0])).SetColumns((Expression<Func<EquipInfoDao, bool>>)((EquipInfoDao x) => x.SubOption == parts[1]))
				.Where((Expression<Func<EquipInfoDao, bool>>)((EquipInfoDao x) => x.InvenIndex == req.EquipInvenIndex))
				.ExecuteCommandAsync();
			EquipOptionReRollConfirmResponse equipOptionReRollConfirmResponse2 = equipOptionReRollConfirmResponse;
			equipOptionReRollConfirmResponse2.EquipInfo = EquipmentManager.ConvertEquipDbInfo(await _db.Queryable<EquipInfoDao>().SingleAsync((Expression<Func<EquipInfoDao, bool>>)((EquipInfoDao x) => x.InvenIndex == req.EquipInvenIndex)));
		}
		else
		{
			EquipOptionReRollCache.CacheNull(uid);
		}
		return ResultUtil.CreateResult(equipOptionReRollConfirmResponse);
	}

	// Desmontar: devuelve breakResultItem* del nivel de cada pieza. No se desmontan piezas equipadas o bloqueadas.
	public async Task<GameActionResult> EquipBreak(EquipBreakRequest req, string uid)
	{
		await Task.CompletedTask;
		long u = long.Parse(uid);
		List<long> idx = req.InvenIndex.Distinct().ToList();
		List<EquipInfoDao> rows = _db.Queryable<EquipInfoDao>().Where(x => x.Uid == u && idx.Contains(x.InvenIndex)).ToList();
		if (rows.Count != idx.Count || rows.Any(x => x.UseChar != 0 || x.LockFlag == 1))
		{
			return Fail();
		}
		Dictionary<(int, int), int> gain = new Dictionary<(int, int), int>();
		foreach (EquipInfoDao e in rows)
		{
			EquipmentTable t = EquipmentManager.GetEquipmentById(e.Id);
			var row = t == null ? null : GrowthRow(t, e.Level);
			if (row == null)
			{
				continue;
			}
			for (int i = 0; i < row.BreakResultItemType.Count; i++)
			{
				var key = (row.BreakResultItemType[i], i < row.BreakResultItemId.Count ? row.BreakResultItemId[i] : 0);
				gain[key] = gain.GetValueOrDefault(key) + (i < row.BreakResultItemCount.Count ? row.BreakResultItemCount[i] : 0);
			}
		}
		_db.Deleteable<EquipInfoDao>().In(rows.Select(x => x.InvenIndex).ToArray()).ExecuteCommand();
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		foreach (KeyValuePair<(int, int), int> kv in gain)
		{
			InventoryOps.GrantReward(_db, u, kv.Key.Item1, kv.Key.Item2, kv.Value, bundle);
		}
		return ResultUtil.CreateResult(new EquipBreakResponse { RewardInfoBundle = bundle });
	}
}
