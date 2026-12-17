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

// Personajes, trajes, votación, scout especial, auto-revive y talentos (2.40.16).
public class GameCharExtraService : IGameCharExtraService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameCharExtraService> _logger;

	public GameCharExtraService(ISqlSugarClient db, ILogger<GameCharExtraService> logger)
	{
		_db = db;
		_logger = logger;
	}

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private static CharDBInfo ToCharDb(CharInfoDao c)
	{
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

	private static CostumeDBInfo ToCostumeDb(CostumeInfoDao c)
	{
		CostumeDBInfo info = new CostumeDBInfo
		{
			InvenIndex = c.InvenIndex,
			Id = c.Id,
			Level = c.Level,
			UseChar = c.UseChar ?? 0,
			SortId = c.SortId ?? 0,
			UseMyRoomCount = c.UseMyRoomCount ?? 0,
			BurstLevel = c.BurstLevel ?? 0
		};
		if (!string.IsNullOrWhiteSpace(c.PotentialId))
		{
			try
			{
				List<int>? pots = JsonConvert.DeserializeObject<List<int>>(c.PotentialId);
				if (pots != null) info.PotentialId.AddRange(pots);
			}
			catch { }
		}
		if (!string.IsNullOrWhiteSpace(c.PotentialLockId))
		{
			try
			{
				List<int>? locks = JsonConvert.DeserializeObject<List<int>>(c.PotentialLockId);
				if (locks != null) info.PotentialLockId.AddRange(locks);
			}
			catch { }
		}
		return info;
	}

	private static int CurrentDayKey()
	{
		DateTime now = DateTime.UtcNow;
		return now.Year * 10000 + now.Month * 100 + now.Day;
	}

	private bool SpendRequestItems(long uid, IEnumerable<ItemDBInfo> items, RewardDBInfoBundle? bundle = null)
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
			bundle?.ItemInfo.AddRange(sr.Changed);
		}
		return true;
	}

	[BatchEndpoint(null)]
	public GameActionResult CharAutoReviveSet(string data, string uid)
	{
		long self = long.Parse(uid);
		CharAutoReviveSetRequest req = Parse(data, CharAutoReviveSetRequest.Parser);
		CharAutoReviveStateDao state = _db.Queryable<CharAutoReviveStateDao>().First(x => x.Uid == self);
		if (state == null)
		{
			state = new CharAutoReviveStateDao
			{
				Uid = self,
				CanCharAutoRevive = req.CanCharAutoRevive,
				CastingCharInvenIndex = req.CastingCharInvenIndex
			};
			_db.Insertable(state).ExecuteCommand();
		}
		else
		{
			state.CanCharAutoRevive = req.CanCharAutoRevive;
			state.CastingCharInvenIndex = req.CastingCharInvenIndex;
			_db.Updateable(state).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new CharAutoReviveSetResponse
		{
			CanCharAutoRevive = state.CanCharAutoRevive,
			AutoReviveCastingCharInvenIndex = state.CastingCharInvenIndex
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult DeckCharAutoRevive(string data, string uid)
	{
		long self = long.Parse(uid);
		DeckCharAutoReviveRequest req = Parse(data, DeckCharAutoReviveRequest.Parser);
		UserInfoDao user = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		List<DeckInfoDao> decks = _db.Queryable<DeckInfoDao>().Where(x => x.Uid == self).ToList();
		List<FieldDeckInfoDao> fieldDecks = _db.Queryable<FieldDeckInfoDao>().Where(x => x.Uid == self).ToList();

		DeckCharAutoReviveResponse res = new DeckCharAutoReviveResponse
		{
			CastingCharInvenIndex = req.CastingCharInvenIndex,
			Catalyst = user?.Catalyst ?? 0
		};

		HashSet<long> deckCharIds = new HashSet<long>(decks.Select(d => d.CharInvenIndex).Concat(fieldDecks.Select(f => f.CharInvenIndex)));
		List<CharInfoDao> deadChars = _db.Queryable<CharInfoDao>().Where(x => x.Uid == self && deckCharIds.Contains(x.InvenIndex) && x.Hp <= 0).ToList();
		foreach (CharInfoDao ch in deadChars)
		{
			D.CharTable? table = CharManager.GetCharData(ch.Id);
			ch.Hp = (long)Math.Max(1000, (table?.HealthValue ?? 1000) * Math.Max(1, ch.Level));
			_db.Updateable(ch).UpdateColumns(x => new { x.Hp }).ExecuteCommand();
			res.RevivedCharInvenIndex.Add(ch.InvenIndex);
			res.ReviveCharInfo.Add(ToCharDb(ch));
		}

		foreach (DeckInfoDao d in decks)
		{
			res.DeckInfo.Add(new DeckDBInfo { CharInvenIndex = d.CharInvenIndex, Position = d.Position, Sequence = d.Sequence });
		}
		foreach (FieldDeckInfoDao fd in fieldDecks)
		{
			res.FieldDeckInfo.Add(new FieldDeckDBInfo { Sequence = fd.Sequence, CharInvenIndex = fd.CharInvenIndex, CostumeInvenIndex = fd.CostumeInvenIndex });
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult CharExpiry(string data, string uid)
	{
		long self = long.Parse(uid);
		CharExpiryRequest req = Parse(data, CharExpiryRequest.Parser);
		if (req.CharInvenIndex > 0)
		{
			CharInfoDao ch = _db.Queryable<CharInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.CharInvenIndex);
			if (ch != null && ch.ExpiryTime > 0 && ch.ExpiryTime <= ResetTimes.NowMs())
			{
				_db.Deleteable<DeckInfoDao>().Where(x => x.Uid == self && x.CharInvenIndex == ch.InvenIndex).ExecuteCommand();
				_db.Deleteable<CharInfoDao>().Where(x => x.InvenIndex == ch.InvenIndex).ExecuteCommand();
			}
		}
		CharExpiryResponse res = new CharExpiryResponse();
		foreach (DeckInfoDao d in _db.Queryable<DeckInfoDao>().Where(x => x.Uid == self).ToList())
		{
			res.DeckInfo.Add(new DeckDBInfo { CharInvenIndex = d.CharInvenIndex, Position = d.Position, Sequence = d.Sequence });
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult CharGrowth(string data, string uid)
	{
		// Pantalla de subir nivel (CharLevelUpgrade): el cliente manda todo lo que usa (agua bendita, materiales de
		// ascenso y oro). La experiencia sale del agua bendita (ResourceTable tipo 1, magicValue); al llegar al
		// máximo de su crecimiento asciende al siguiente personaje (nextCharId) si los materiales enviados cubren el
		// ascenso (classupItem* de CharGrowthTable), y sigue subiendo con la experiencia sobrante.
		long self = long.Parse(uid);
		CharGrowthRequest req = Parse(data, CharGrowthRequest.Parser);
		CharInfoDao ch = _db.Queryable<CharInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.InvenIndex);
		if (ch == null || req.ItemInfo.Count == 0) return ResultUtil.CreateErrorResult(-1);

		List<D.ResourceTable> resources = DesignCache.Get("ResourceTable", D.ResourceTable.Parser);
		List<D.CharGrowthTable> growths = DesignCache.Get("CharGrowthTable", D.CharGrowthTable.Parser);
		List<D.CharLevelTable> levels = DesignCache.Get("CharLevelTable", D.CharLevelTable.Parser);

		// Presupuesto declarado por tipo/id (cantidades sumadas), resolviendo ids por InvenIndex si faltan.
		Dictionary<(int, int), long> budget = new Dictionary<(int, int), long>();
		List<ItemDBInfo> declared = new List<ItemDBInfo>();
		foreach (ItemDBInfo it in req.ItemInfo)
		{
			if (it.Count <= 0) continue;
			int id = it.Id, type = it.Type;
			if (it.InvenIndex > 0 && (id == 0 || type == 0))
			{
				ItemInfoDao row = _db.Queryable<ItemInfoDao>().First(x => x.Uid == self && x.InvenIndex == it.InvenIndex);
				if (row != null) { id = row.Id; type = row.Type; }
			}
			if (type == 0) type = 8;
			budget[(type, id)] = (budget.TryGetValue((type, id), out long b) ? b : 0) + it.Count;
		}
		// Se gasta lo que realmente tienes (si el cliente pide más, se usa tu saldo): nunca se rechaza por un
		// desajuste de inventario, porque el juego trata cualquier rechazo como "conexión caducada".
		foreach (var key in budget.Keys.ToList())
		{
			long have = InventoryOps.GetBalance(_db, self, key.Item1, key.Item2);
			budget[key] = Math.Min(budget[key], Math.Max(0, have));
			if (budget[key] > 0) declared.Add(new ItemDBInfo { Id = key.Item2, Type = key.Item1, Count = (int)budget[key] });
		}
		long pool = ch.Exp;
		foreach (var kv in budget)
		{
			D.ResourceTable r = resources.FirstOrDefault(x => x.Id == kv.Key.Item2);
			if (kv.Key.Item1 == 8 && r != null && r.Type == 1) pool += (long)r.MagicValue * kv.Value;
		}

		InventoryOps.SpendResult paid = InventoryOps.SpendAll(_db, self, declared.Select(x => (x.Type, x.Id, (long)x.Count)).ToList());
		if (!paid.Ok) return ResultUtil.CreateErrorResult(-1);

		int startId = ch.Id, startLevel = ch.Level;
		double hpGain = 0;
		for (int guard = 0; guard < 20; guard++)
		{
			D.CharTable table = CharManager.GetCharData(ch.Id);
			D.CharGrowthTable g = table == null ? null : growths.FirstOrDefault(x => x.Id == table.CharGrowthId);
			if (g == null) break;
			while (ch.Level < g.MaxLevel)
			{
				D.CharLevelTable lv = levels.FirstOrDefault(x => x.GroupId == g.CharLevelGroupId && x.Id == ch.Level);
				if (lv == null || lv.LevelupExp <= 0 || pool < lv.LevelupExp) break;
				pool -= lv.LevelupExp;
				hpGain += lv.Health;
				ch.Level++;
			}
			if (ch.Level < g.MaxLevel || table.NextCharId <= 0) break;
			// Ascenso: solo si lo enviado cubre sus materiales (y el oro).
			bool covered = true;
			for (int i = 0; i < g.ClassupItemType.Count; i++)
			{
				int t = g.ClassupItemType[i], id = i < g.ClassupItemId.Count ? g.ClassupItemId[i] : 0;
				long c = i < g.ClassupItemCount.Count ? g.ClassupItemCount[i] : 0;
				if (t <= 0 || c <= 0) continue;
				if (!budget.TryGetValue((t, id), out long have) || have < c) { covered = false; break; }
			}
			if (!covered) break;
			for (int i = 0; i < g.ClassupItemType.Count; i++)
			{
				int t = g.ClassupItemType[i], id = i < g.ClassupItemId.Count ? g.ClassupItemId[i] : 0;
				long c = i < g.ClassupItemCount.Count ? g.ClassupItemCount[i] : 0;
				if (t > 0 && c > 0) budget[(t, id)] -= c;
			}
			ch.Id = table.NextCharId;
		}
		D.CharTable endTable = CharManager.GetCharData(ch.Id);
		D.CharGrowthTable endGrowth = endTable == null ? null : growths.FirstOrDefault(x => x.Id == endTable.CharGrowthId);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		bundle.ItemInfo.AddRange(paid.Changed);
		bool atMax = endGrowth != null && ch.Level >= endGrowth.MaxLevel;
		ch.Exp = atMax ? 0 : (int)Math.Min(int.MaxValue, pool);
		if (atMax && pool > 0)
		{
			// "La experiencia sobrante se devuelve como Slime": del más grande al más pequeño.
			foreach (D.ResourceTable slime in resources.Where(x => x.Type == 1 && x.MagicValue > 0).OrderByDescending(x => x.MagicValue))
			{
				long n = pool / slime.MagicValue;
				if (n <= 0) continue;
				pool -= n * slime.MagicValue;
				bundle.ItemInfo.Add(InventoryOps.Grant(_db, self, 8, slime.Id, (int)n));
			}
		}
		ch.Hp += (long)Math.Round(hpGain * 8.0);
		_db.Updateable(ch).ExecuteCommand();
		return ResultUtil.CreateResult(new CharGrowthResponse { CharInfo = ToCharDb(ch), RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult CharHealing(string data, string uid)
	{
		long self = long.Parse(uid);
		CharHealingRequest req = Parse(data, CharHealingRequest.Parser);
		if (req.FoodIndex > 0)
		{
			ItemInfoDao food = _db.Queryable<ItemInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.FoodIndex);
			if (food == null || food.Count <= 0)
			{
				return ResultUtil.CreateErrorResult(-1);
			}
			food.Count -= 1;
			_db.Updateable(food).UpdateColumns(x => new { x.Count }).ExecuteCommand();
		}

		CharHealingResponse res = new CharHealingResponse { AddTalentExp = 0 };
		IEnumerable<long> targets = (req.CharInven.Count > 0) ? req.CharInven : new[] { req.InvenIndex };
		foreach (long cid in targets.Distinct())
		{
			CharInfoDao ch = _db.Queryable<CharInfoDao>().First(x => x.Uid == self && x.InvenIndex == cid);
			if (ch == null) continue;
			D.CharTable? table = CharManager.GetCharData(ch.Id);
			ch.Hp = (long)Math.Max(1000, (table?.HealthValue ?? 1000) * Math.Max(1, ch.Level));
			_db.Updateable(ch).UpdateColumns(x => new { x.Hp }).ExecuteCommand();
			res.CharInfo.Add(ToCharDb(ch));
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult CharPartnerReward(string data, string uid)
	{
		long self = long.Parse(uid);
		CharPartnerRewardRequest req = Parse(data, CharPartnerRewardRequest.Parser);
		CharInfoDao ch = _db.Queryable<CharInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.InvenIndex);
		if (ch == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		int step = Math.Max(1, req.RewardStep);
		if (ch.SolidarityReward >= step)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		D.LikabilityPartnerTable? table = DesignCache.Get("LikabilityPartnerTable", D.LikabilityPartnerTable.Parser).FirstOrDefault();
		int idx = Math.Clamp(step - 1, 0, Math.Max(0, (table?.RewardType.Count ?? 1) - 1));
		int rType = (table != null && idx < table.RewardType.Count) ? table.RewardType[idx] : InventoryOps.Gold;
		int rId = (table != null && idx < table.RewardId.Count) ? table.RewardId[idx] : 0;
		int rCnt = (table != null && idx < table.RewardCount.Count) ? table.RewardCount[idx] : 2000;

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		InventoryOps.GrantReward(_db, self, rType, rId, rCnt, bundle);
		ch.SolidarityReward = step;
		_db.Updateable(ch).UpdateColumns(x => new { x.SolidarityReward }).ExecuteCommand();

		CharPartnerRewardResponse res = new CharPartnerRewardResponse();
		res.ItemInfo.AddRange(bundle.ItemInfo);
		res.CostumeInfo.AddRange(bundle.CostumeInfo);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult CharPartnerStoryReward(string data, string uid)
	{
		long self = long.Parse(uid);
		CharPartnerStoryRewardRequest req = Parse(data, CharPartnerStoryRewardRequest.Parser);
		CharInfoDao main = _db.Queryable<CharInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.InvenIndex);
		CharInfoDao sub = _db.Queryable<CharInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.PartnerCharIndex);
		if (main == null || sub == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		CharPartnerInfoDao partner = _db.Queryable<CharPartnerInfoDao>()
			.First(x => x.Uid == self && x.MainUniqueId == main.UniqueCharId && x.SubUniqueId == sub.UniqueCharId);
		if (partner != null && partner.Reward > 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		if (partner == null)
		{
			_db.Insertable(new CharPartnerInfoDao
			{
				Uid = self,
				MainUniqueId = main.UniqueCharId,
				SubUniqueId = sub.UniqueCharId,
				Point = 100,
				Reward = 1
			}).ExecuteCommand();
		}
		else
		{
			partner.Reward = 1;
			_db.Updateable(partner).UpdateColumns(x => new { x.Reward }).ExecuteCommand();
		}

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		// LikabilityPartnerTable: fila del personaje principal; la recompensa es la de la posición de su pareja.
		D.LikabilityPartnerTable lp = TableReward.T("LikabilityPartnerTable", D.LikabilityPartnerTable.Parser).FirstOrDefault(x => x.Id == main.UniqueCharId && x.PartnerUniqueIds.Contains(sub.UniqueCharId));
		if (lp != null)
		{
			int k = lp.PartnerUniqueIds.IndexOf(sub.UniqueCharId);
			if (k < lp.RewardType.Count) TableReward.Give(_db, self, lp.RewardType[k], k < lp.RewardId.Count ? lp.RewardId[k] : 0, k < lp.RewardCount.Count ? lp.RewardCount[k] : 0, bundle);
		}
		CharPartnerStoryRewardResponse res = new CharPartnerStoryRewardResponse();
		res.ItemInfo.AddRange(bundle.ItemInfo);
		return ResultUtil.CreateResult(res);
	}

	private CharSpecialScoutStateDao EnsureSpecialScout(long uid)
	{
		D.SpecialScoutInfoTable? cfg = DesignCache.Get("SpecialScoutInfoTable", D.SpecialScoutInfoTable.Parser).FirstOrDefault();
		int day = CurrentDayKey();
		CharSpecialScoutStateDao state = _db.Queryable<CharSpecialScoutStateDao>().First(x => x.Uid == uid);
		if (state == null)
		{
			int count = Math.Max(1, cfg?.AppearTotalCount ?? 2);
			List<int> pool = CharManager.GetAll().Where(c => c.Id > 0).Select(c => c.Id).Take(20).ToList();
			List<int> pick = pool.OrderBy(_ => Guid.NewGuid()).Take(count).ToList();
			state = new CharSpecialScoutStateDao
			{
				Uid = uid,
				AppearCharIds = string.Join(",", pick),
				NextAutoResetTime = ResetTimes.NowMs() + (long)(cfg?.AutoResetMinute ?? 120) * 60_000L,
				ResetCount = 0,
				DayKey = day
			};
			state.Index = _db.Insertable(state).ExecuteReturnIdentity();
		}
		else if (state.DayKey != day)
		{
			state.DayKey = day;
			state.ResetCount = 0;
			_db.Updateable(state).UpdateColumns(x => new { x.DayKey, x.ResetCount }).ExecuteCommand();
		}
		return state;
	}

	[BatchEndpoint(null)]
	public GameActionResult CharSpecialScoutReset(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, CharSpecialScoutResetRequest.Parser);
		D.SpecialScoutInfoTable? cfg = DesignCache.Get("SpecialScoutInfoTable", D.SpecialScoutInfoTable.Parser).FirstOrDefault();
		CharSpecialScoutStateDao state = EnsureSpecialScout(self);
		int limit = cfg?.ResetLimitCount ?? 99;
		if (limit > 0 && state.ResetCount >= limit)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (cfg != null && cfg.ResetCostType > 0 && cfg.ResetCostCount > 0)
		{
			InventoryOps.SpendResult sr = InventoryOps.Spend(_db, self, cfg.ResetCostType, cfg.ResetCostId, cfg.ResetCostCount);
			if (!sr.Ok)
			{
				return ResultUtil.CreateErrorResult(-1);
			}
		}

		int count = Math.Max(1, cfg?.AppearTotalCount ?? 2);
		List<int> pick = CharManager.GetAll().Where(c => c.Id > 0).Select(c => c.Id).OrderBy(_ => Guid.NewGuid()).Take(count).ToList();
		state.AppearCharIds = string.Join(",", pick);
		state.ResetCount += 1;
		state.NextAutoResetTime = ResetTimes.NowMs() + (long)(cfg?.AutoResetMinute ?? 120) * 60_000L;
		_db.Updateable(state).ExecuteCommand();

		CharSpecialScoutResetResponse res = new CharSpecialScoutResetResponse
		{
			NextAutoResetTime = state.NextAutoResetTime
		};
		res.AppearCharId.AddRange(pick);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult CharSpecialScoutBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		CharSpecialScoutBuyRequest req = Parse(data, CharSpecialScoutBuyRequest.Parser);
		if (req.Id <= 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (req.ItemInfo.Count > 0 && !SpendRequestItems(self, req.ItemInfo, bundle))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		D.CharTable? table = CharManager.GetCharData(req.Id);
		if (table != null)
		{
			CharInfoDao existing = _db.Queryable<CharInfoDao>().First(x => x.Uid == self && x.UniqueCharId == table.UniqueCharId);
			if (existing == null)
			{
				CharInfoDao created = new CharInfoDao
				{
					Uid = self,
					Id = table.Id,
					UniqueCharId = table.UniqueCharId,
					Level = 1,
					Hp = (long)Math.Max(1000, table.HealthValue),
					TalentLevel = 1
				};
				created.InvenIndex = _db.Insertable(created).ExecuteReturnIdentity();
				bundle.CharInfo.Add(ToCharDb(created));
			}
			else
			{
				bundle.CharInfo.Add(ToCharDb(existing));
			}
		}
		return ResultUtil.CreateResult(new CharSpecialScoutBuyResponse
		{
			RewardInfoBundle = bundle
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult CharVoteFavoriteAdd(string data, string uid)
	{
		long self = long.Parse(uid);
		CharVoteFavoriteAddRequest req = Parse(data, CharVoteFavoriteAddRequest.Parser);
		if (req.CandidateId <= 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (!_db.Queryable<CharVoteFavoriteDao>().Any(x => x.Uid == self && x.CandidateId == req.CandidateId))
		{
			_db.Insertable(new CharVoteFavoriteDao { Uid = self, CandidateId = req.CandidateId }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new CharVoteFavoriteAddResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult CharVoteFavoriteDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		CharVoteFavoriteDeleteRequest req = Parse(data, CharVoteFavoriteDeleteRequest.Parser);
		_db.Deleteable<CharVoteFavoriteDao>().Where(x => x.Uid == self && x.CandidateId == req.CandidateId).ExecuteCommand();
		return ResultUtil.CreateResult(new CharVoteFavoriteDeleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult CharVoteSave(string data, string uid)
	{
		long self = long.Parse(uid);
		CharVoteSaveRequest req = Parse(data, CharVoteSaveRequest.Parser);
		int count = Math.Max(1, req.VoteCount);
		if (req.CandidateId <= 0)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (req.ItemInfo.Count > 0 && !SpendRequestItems(self, req.ItemInfo, bundle))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		CharVoteInfoDao voteMeta = _db.Queryable<CharVoteInfoDao>().First(x => x.Uid == self);
		int round = Math.Max(1, voteMeta?.CurrentRound ?? 1);
		CharVoteEntryDao entry = _db.Queryable<CharVoteEntryDao>()
			.First(x => x.Uid == self && x.EventId == 1 && x.Round == round && x.CandidateId == req.CandidateId);
		if (entry == null)
		{
			entry = new CharVoteEntryDao
			{
				Uid = self,
				EventId = 1,
				Round = round,
				CandidateId = req.CandidateId,
				NormalCount = (req.VoteType == 0) ? count : 0,
				AdditionalCount = (req.VoteType != 0) ? count : 0,
				TotalCount = count
			};
			entry.Index = _db.Insertable(entry).ExecuteReturnIdentity();
		}
		else
		{
			if (req.VoteType == 0) entry.NormalCount += count;
			else entry.AdditionalCount += count;
			entry.TotalCount += count;
			_db.Updateable(entry).ExecuteCommand();
		}

		CharVoteSaveResponse res = new CharVoteSaveResponse
		{
			RewardInfoBundle = bundle,
			VoteInfo = new CharVoteUserDBInfo
			{
				Round = entry.Round,
				CandidateId = entry.CandidateId,
				TotalCount = entry.TotalCount,
				NormalCount = entry.NormalCount,
				AdditionalCount = entry.AdditionalCount
			}
		};
		res.ConsumeItemInfo.AddRange(bundle.ItemInfo);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult CharVoteRanking(string data, string uid)
	{
		CharVoteRankingRequest req = Parse(data, CharVoteRankingRequest.Parser);
		int round = Math.Max(1, req.Round);
		var grouped = _db.Queryable<CharVoteEntryDao>()
			.Where(x => x.Round == round)
			.ToList()
			.GroupBy(x => x.CandidateId)
			.Select(g => new { CandidateId = g.Key, Votes = g.Sum(x => (long)x.TotalCount) })
			.OrderByDescending(x => x.Votes)
			.ToList();

		CharVoteRankingResponse res = new CharVoteRankingResponse { EventId = 1, CurrentRound = round };
		int rank = 1;
		foreach (var g in grouped)
		{
			res.RankingInfo.Add(new CharVoteRankingDBInfo
			{
				CandidateId = g.CandidateId,
				VoteCount = g.Votes,
				Rank = rank++,
				LastRound = round
			});
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult CharVoteSeasonRanking(string data, string uid)
	{
		Parse(data, CharVoteSeasonRankingRequest.Parser);
		var grouped = _db.Queryable<CharVoteEntryDao>()
			.ToList()
			.GroupBy(x => new { x.EventId, x.CandidateId })
			.Select(g => new { g.Key.EventId, g.Key.CandidateId, Votes = g.Sum(x => (long)x.TotalCount) })
			.OrderByDescending(x => x.Votes)
			.ToList();

		CharVoteSeasonRankingResponse res = new CharVoteSeasonRankingResponse();
		foreach (var g in grouped)
		{
			res.SeasonRankingInfo.Add(new CharVoteSeasonRankingDBInfo
			{
				EventId = g.EventId,
				CandidateId = g.CandidateId,
				TotalVoteCount = g.Votes,
				VoteCount = g.Votes
			});
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult CharVoteTotalRanking(string data, string uid)
	{
		CharVoteTotalRankingRequest req = Parse(data, CharVoteTotalRankingRequest.Parser);
		int eventId = Math.Max(1, req.EventId);
		var grouped = _db.Queryable<CharVoteEntryDao>()
			.Where(x => x.EventId == eventId)
			.ToList()
			.GroupBy(x => x.CandidateId)
			.Select(g => new { CandidateId = g.Key, Votes = g.Sum(x => (long)x.TotalCount) })
			.OrderByDescending(x => x.Votes)
			.ToList();

		CharVoteTotalRankingResponse res = new CharVoteTotalRankingResponse { EventId = eventId };
		int rank = 1;
		foreach (var g in grouped)
		{
			res.RankingInfo.Add(new CharVoteRankingDBInfo
			{
				CandidateId = g.CandidateId,
				VoteCount = g.Votes,
				Rank = rank++
			});
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult CostumeUpgrade(string data, string uid)
	{
		long self = long.Parse(uid);
		CostumeUpgradeRequest req = Parse(data, CostumeUpgradeRequest.Parser);
		CostumeInfoDao costume = _db.Queryable<CostumeInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.InvenIndex);
		if (costume == null || costume.Level >= 5)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (req.ItemInfo.Count > 0 && !SpendRequestItems(self, req.ItemInfo))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		costume.Level += 1;
		_db.Updateable(costume).UpdateColumns(x => new { x.Level }).ExecuteCommand();
		return ResultUtil.CreateResult(new CostumeUpgradeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult CostumeAllRounderUpgrade(string data, string uid)
	{
		long self = long.Parse(uid);
		CostumeAllRounderUpgradeRequest req = Parse(data, CostumeAllRounderUpgradeRequest.Parser);
		CostumeInfoDao costume = _db.Queryable<CostumeInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.CostumeInvenIndex);
		if (costume == null || costume.Level >= 5)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (req.UseItemInfo.Count > 0 && !SpendRequestItems(self, req.UseItemInfo))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		costume.Level += 1;
		_db.Updateable(costume).UpdateColumns(x => new { x.Level }).ExecuteCommand();
		return ResultUtil.CreateResult(new CostumeAllRounderUpgradeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult CostumeBurst(string data, string uid)
	{
		long self = long.Parse(uid);
		CostumeBurstRequest req = Parse(data, CostumeBurstRequest.Parser);
		CostumeInfoDao costume = _db.Queryable<CostumeInfoDao>().First(x => x.Uid == self && x.Id == req.CostumeId);
		if (costume == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		int nextLevel = (costume.BurstLevel ?? 0) + 1;
		D.CostumeBurstTable? row = DesignCache.Get("CostumeBurstTable", D.CostumeBurstTable.Parser)
			.FirstOrDefault(x => x.GroupId == req.CostumeId && x.Id == nextLevel);
		if (row != null && row.ItemType.Count > 0)
		{
			for (int i = 0; i < Math.Min(row.ItemType.Count, row.ItemCount.Count); i++)
			{
				int t = row.ItemType[i];
				int id = (i < row.ItemId.Count) ? row.ItemId[i] : 0;
				long cnt = row.ItemCount[i];
				if (t > 0 && cnt > 0 && InventoryOps.GetBalance(_db, self, t, id) < cnt)
				{
					return ResultUtil.CreateErrorResult(-1);
				}
			}
			for (int i = 0; i < Math.Min(row.ItemType.Count, row.ItemCount.Count); i++)
			{
				int t = row.ItemType[i];
				int id = (i < row.ItemId.Count) ? row.ItemId[i] : 0;
				long cnt = row.ItemCount[i];
				if (t > 0 && cnt > 0)
				{
					InventoryOps.Spend(_db, self, t, id, cnt);
				}
			}
		}
		else if (req.UseItemInfo.Count > 0 && !SpendRequestItems(self, req.UseItemInfo))
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		costume.BurstLevel = nextLevel;
		_db.Updateable(costume).UpdateColumns(x => new { x.BurstLevel }).ExecuteCommand();
		return ResultUtil.CreateResult(new CostumeBurstResponse { Level = nextLevel });
	}

	[BatchEndpoint(null)]
	public GameActionResult CostumeClear(string data, string uid)
	{
		long self = long.Parse(uid);
		CostumeClearRequest req = Parse(data, CostumeClearRequest.Parser);
		CostumeInfoDao costume = _db.Queryable<CostumeInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.CostumeIndex);
		if (costume == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		costume.UseChar = 0;
		_db.Updateable(costume).UpdateColumns(x => new { x.UseChar }).ExecuteCommand();

		CharInfoDao ch = _db.Queryable<CharInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.CharIndex);
		if (ch != null && ch.UseCostume == req.CostumeIndex)
		{
			ch.UseCostume = 0;
			_db.Updateable(ch).UpdateColumns(x => new { x.UseCostume }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new CostumeClearResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult CostumeSkillPotentialLock(string data, string uid)
	{
		long self = long.Parse(uid);
		CostumeSkillPotentialLockRequest req = Parse(data, CostumeSkillPotentialLockRequest.Parser);
		CostumeInfoDao costume = _db.Queryable<CostumeInfoDao>().First(x => x.Uid == self && x.InvenIndex == req.CostumeInvenIndex);
		if (costume == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		List<int> locks = new List<int>();
		if (!string.IsNullOrWhiteSpace(costume.PotentialLockId))
		{
			try { locks = JsonConvert.DeserializeObject<List<int>>(costume.PotentialLockId) ?? new List<int>(); }
			catch { locks = new List<int>(); }
		}
		if (req.IsLock != 0)
		{
			if (!locks.Contains(req.Id)) locks.Add(req.Id);
		}
		else
		{
			locks.Remove(req.Id);
		}
		costume.PotentialLockId = JsonConvert.SerializeObject(locks);
		_db.Updateable(costume).UpdateColumns(x => new { x.PotentialLockId }).ExecuteCommand();
		return ResultUtil.CreateResult(new CostumeSkillPotentialLockResponse { CostumeInfo = ToCostumeDb(costume) });
	}

	[BatchEndpoint(null)]
	public GameActionResult DeckCostumeSettingSave(string data, string uid)
	{
		long self = long.Parse(uid);
		DeckCostumeSettingSaveRequest req = Parse(data, DeckCostumeSettingSaveRequest.Parser);
		if (req.CostumeSettingInfo == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		long charIdx = req.CostumeSettingInfo.CharInvenIndex;
		int mode = (int)req.CostumeSettingInfo.BattleMode;
		int monsterId = req.CostumeSettingInfo.MonsterId;

		_db.Deleteable<DeckCostumeSettingInfoDao>()
			.Where(x => x.Uid == self && x.CharInvenIndex == charIdx && (x.BattleMode == mode || x.BattleMode == null))
			.ExecuteCommand();

		int seq = 0;
		foreach (DeckCostumeSettingSeqInfo s in req.CostumeSettingInfo.CostumeSeq)
		{
			_db.Insertable(new DeckCostumeSettingInfoDao
			{
				Uid = self,
				CharInvenIndex = charIdx,
				CostumeInvenIndex = s.CostumeInvenIndex,
				BurstLevel = s.BurstLevel,
				BattleMode = mode,
				MonsterId = monsterId,
				SeqIndex = seq++
			}).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new DeckCostumeSettingSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult TalentSlotSave(string data, string uid)
	{
		long self = long.Parse(uid);
		TalentSlotSaveRequest req = Parse(data, TalentSlotSaveRequest.Parser);
		string csv = string.Join(",", req.CharId);
		TalentSlotDao row = _db.Queryable<TalentSlotDao>().First(x => x.Uid == self);
		if (row == null)
		{
			_db.Insertable(new TalentSlotDao { Uid = self, CharIdsCsv = csv }).ExecuteCommand();
		}
		else
		{
			row.CharIdsCsv = csv;
			_db.Updateable(row).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new TalentSlotSaveResponse());
	}
}
