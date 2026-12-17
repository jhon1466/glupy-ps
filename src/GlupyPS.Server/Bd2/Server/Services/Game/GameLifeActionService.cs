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
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Services.Game;

// Modo acción de Life: fases con monstruos y botín, cristales de maná, artefactos (equipar, mejorar,
// combinar, deshacer, bloquear), conjuntos y mejora de habilidades.
public class GameLifeActionService : IGameLifeActionService, IBatchEndpointService
{
	public const int TypeManaCrystal = 73;

	public const int TypeArtifact = 74;

	private readonly ISqlSugarClient _db;

	public GameLifeActionService(ISqlSugarClient db)
	{
		_db = db;
	}

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private static GameActionResult Error()
	{
		return ResultUtil.CreateErrorResult(-1);
	}

	private static List<D.LifeActionArtifactTable> Artifacts => DesignCache.Get("LifeActionArtifactTable", D.LifeActionArtifactTable.Parser);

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

	private sealed class Ctx
	{
		public long Uid;

		public LifeStateDao Row;

		public LifeActionInfoResponse St;
	}

	private Ctx Load(long uid)
	{
		LifeStateDao row = _db.Queryable<LifeStateDao>().First(x => x.Uid == uid);
		if (row == null)
		{
			new GameLifeService(_db).LifeUserInfo("", uid.ToString());
			row = _db.Queryable<LifeStateDao>().First(x => x.Uid == uid);
		}
		LifeActionInfoResponse st = new LifeActionInfoResponse();
		if (!string.IsNullOrEmpty(row.Action))
		{
			try
			{
				st = LifeActionInfoResponse.Parser.ParseFrom(Convert.FromBase64String(row.Action));
			}
			catch
			{
				st = new LifeActionInfoResponse();
			}
		}
		if (row.NextBattleId <= 0)
		{
			row.NextBattleId = 1;
		}
		if (row.NextArtifactId <= 0)
		{
			row.NextArtifactId = 1;
		}
		if (st.ManagementStatus == null)
		{
			st.ManagementStatus = new LifeActionManagementStatusInfo();
		}
		if (st.CurrentStatus == null)
		{
			st.CurrentStatus = new LifeActionCurrentStatusInfo();
		}
		// Personajes jugables (tipo 0) con sus cuatro grupos de habilidad a nivel 1.
		foreach (D.LifeActionCharTable ch in DesignCache.Get("LifeActionCharTable", D.LifeActionCharTable.Parser).Where(x => x.Type == 0))
		{
			if (st.ManagementStatus.Character.Any(x => x.CharacterId == ch.Id))
			{
				continue;
			}
			D.LifeActionCharSkillGroupTable g = DesignCache.Get("LifeActionCharSkillGroupTable", D.LifeActionCharSkillGroupTable.Parser).FirstOrDefault(x => x.Id == ch.Id);
			LifeActionCharacterManagementInfo info = new LifeActionCharacterManagementInfo { CharacterId = ch.Id };
			if (g != null)
			{
				foreach (int sg in new[] { g.NormalAttackSkillGroupId, g.FirstActiveSkillGroupId, g.SecondActiveSkillGroupId, g.SpecialActiveSkillGroupId }.Where(x => x != 0))
				{
					info.SkillLevel.Add(new LifeActionSkillLevelInfo { SkillGroupId = sg, Level = 1 });
				}
			}
			st.ManagementStatus.Character.Add(info);
		}
		return new Ctx { Uid = uid, Row = row, St = st };
	}

	private void Save(Ctx c)
	{
		c.Row.Action = Convert.ToBase64String(c.St.ToByteArray());
		_db.Updateable(c.Row).UpdateColumns(x => new { x.Action, x.NextBattleId, x.NextArtifactId }).ExecuteCommand();
	}

	// Recalcula lo que el juego ve de cada personaje: artefactos equipados y bonificaciones de conjunto.
	private void Refresh(Ctx c)
	{
		foreach (LifeActionCharacterManagementInfo ch in c.St.ManagementStatus.Character)
		{
			ch.EquippedArtifact.Clear();
			ch.SetEffect.Clear();
			List<LifeActionManagementArtifactInfo> equipped = c.St.Artifact.Where(a => a.EquipCharacterId == ch.CharacterId).OrderBy(a => a.EquipSlot).ToList();
			ch.EquippedArtifact.AddRange(equipped.Select(a => a.Clone()));
			foreach (IGrouping<int, LifeActionManagementArtifactInfo> set in equipped.GroupBy(a => Artifacts.FirstOrDefault(t => t.Id == a.Artifact.ArtifactId)?.SetType ?? 0).Where(g => g.Key != 0))
			{
				D.LifeActionArtifactSetTable row = DesignCache.Get("LifeActionArtifactSetTable", D.LifeActionArtifactSetTable.Parser).FirstOrDefault(s => s.SetType == set.Key);
				if (row == null)
				{
					continue;
				}
				int pieces = set.Count();
				for (int i = 0; i < row.StatsType.Count; i++)
				{
					// Cada efecto del conjunto se activa con 2, 4, ... piezas.
					if (pieces >= (i + 1) * 2)
					{
						ch.SetEffect.Add(new LifeActionSetEffectInfo { SetType = set.Key, StatsType = row.StatsType[i], Value = row.Value[i], CalculationType = row.CalculationType[i] });
					}
				}
			}
		}
		c.St.CurrentStatus.ManaCrystal = InventoryOps.GetBalance(_db, c.Uid, TypeManaCrystal, 0);
		c.St.CurrentStatus.ArtifactCount = c.St.Artifact.Count;
		c.St.CurrentStatus.ActiveArtifactCount = c.St.Artifact.Count(a => a.EquipCharacterId != 0);
	}

	private LifeActionCharacterManagementInfo Character(Ctx c, int id)
	{
		return c.St.ManagementStatus.Character.FirstOrDefault(x => x.CharacterId == id);
	}

	private static LifeActionArtifactOptionInfo RollOption(int groupId)
	{
		List<D.LifeActionArtifactOptionTable> rows = DesignCache.Get("LifeActionArtifactOptionTable", D.LifeActionArtifactOptionTable.Parser).Where(o => o.GroupId == groupId).ToList();
		if (rows.Count == 0)
		{
			return null;
		}
		D.LifeActionArtifactOptionTable r = rows[Weighted(rows.Select(x => Math.Max(0, (int)x.GetRatio)).ToList())];
		return new LifeActionArtifactOptionInfo { GroupId = r.GroupId, OptionId = r.Id, StatsType = r.StatsType, Value = r.Value, CalculationType = r.CalculationType, GrowthValue = r.GrowthValue };
	}

	private static LifeActionArtifactInfo RollArtifact(int artifactId, long instanceId)
	{
		D.LifeActionArtifactTable t = Artifacts.FirstOrDefault(a => a.Id == artifactId);
		if (t == null)
		{
			return null;
		}
		LifeActionArtifactInfo a = new LifeActionArtifactInfo { ArtifactInstanceId = instanceId, ArtifactId = t.Id, Grade = t.Grade, Level = 1, MainOption = RollOption(t.MainOptionGroupId) };
		foreach (int g in t.SubOptionGroupId)
		{
			LifeActionArtifactOptionInfo o = RollOption(g);
			if (o != null)
			{
				a.SubOption.Add(o);
			}
		}
		return a;
	}

	private LifeActionManagementArtifactInfo AddArtifact(Ctx c, LifeActionArtifactInfo a)
	{
		bool isNew = !c.St.CurrentStatus.CollectionArtifactId.Contains(a.ArtifactId);
		if (isNew)
		{
			c.St.CurrentStatus.CollectionArtifactId.Add(a.ArtifactId);
		}
		a.CollectionNew = isNew;
		LifeActionManagementArtifactInfo m = new LifeActionManagementArtifactInfo { Artifact = a };
		c.St.Artifact.Add(m);
		return m;
	}

	private LifeActionManagementArtifactInfo Find(Ctx c, long instanceId)
	{
		return c.St.Artifact.FirstOrDefault(a => a.Artifact?.ArtifactInstanceId == instanceId);
	}

	private List<LifeActionCostInfo> PayCost(Ctx c, Dictionary<(int type, int id), long> cost)
	{
		List<LifeActionCostInfo> list = new List<LifeActionCostInfo>();
		foreach (KeyValuePair<(int type, int id), long> k in cost)
		{
			InventoryOps.Spend(_db, c.Uid, k.Key.type, k.Key.id, k.Value);
			list.Add(new LifeActionCostInfo { ItemType = k.Key.type, ItemId = k.Key.id, ItemCount = k.Value, RemainingCount = InventoryOps.GetBalance(_db, c.Uid, k.Key.type, k.Key.id) });
		}
		return list;
	}

	private bool CanPay(Ctx c, Dictionary<(int type, int id), long> cost)
	{
		return cost.All(k => InventoryOps.GetBalance(_db, c.Uid, k.Key.type, k.Key.id) >= k.Value);
	}

	private static void AddCost(Dictionary<(int type, int id), long> d, int type, int id, long count)
	{
		if (type != 0 && count > 0)
		{
			d[(type, id)] = d.GetValueOrDefault((type, id)) + count;
		}
	}

	// ---------- información ----------

	[BatchEndpoint(null)]
	public GameActionResult LifeActionInfo(string data, string uid)
	{
		Ctx c = Load(long.Parse(uid));
		Refresh(c);
		Save(c);
		return ResultUtil.CreateResult(c.St);
	}

	// ---------- combate ----------

	[BatchEndpoint(null)]
	public GameActionResult LifeActionBattleEnter(string data, string uid)
	{
		LifeActionBattleEnterRequest req = Parse(data, LifeActionBattleEnterRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		// Reintento del mismo intento de entrada: se devuelve la misma partida.
		if (c.St.PendingBattle != null && c.St.PendingBattleId != 0 && c.St.PendingBattle.StageId == req.StageId && c.St.PendingBattle.CharacterId == req.CharacterId && !string.IsNullOrEmpty(req.EnterRequestId) && c.Row.Pending == "enter:" + req.EnterRequestId)
		{
			return ResultUtil.CreateResult(new LifeActionBattleEnterResponse { BattleInfo = c.St.PendingBattle, Replayed = true });
		}
		D.LifeActionStageTable stage = DesignCache.Get("LifeActionStageTable", D.LifeActionStageTable.Parser).FirstOrDefault(s => s.Id == req.StageId);
		LifeActionCharacterManagementInfo ch = Character(c, req.CharacterId);
		if (stage == null || ch == null)
		{
			return Error();
		}
		// Las fases se desbloquean en orden dentro de cada modo.
		D.LifeActionStageTable prev = DesignCache.Get("LifeActionStageTable", D.LifeActionStageTable.Parser).FirstOrDefault(s => s.Mode == stage.Mode && s.Stage == stage.Stage - 1);
		if (prev != null && (c.St.StageInfo.FirstOrDefault(s => s.StageId == prev.Id)?.ClearCount ?? 0) <= 0)
		{
			return Error();
		}
		Refresh(c);
		long battleId = c.Row.NextBattleId++;
		LifeActionBattleInfo battle = new LifeActionBattleInfo
		{
			BattleId = battleId,
			StageId = stage.Id,
			CharacterId = ch.CharacterId,
			CharacterSnapshot = new LifeActionCharacterSnapshotInfo { SnapshotVersion = 1, CharacterId = ch.CharacterId }
		};
		battle.CharacterSnapshot.SkillLevel.AddRange(ch.SkillLevel);
		battle.CharacterSnapshot.SetEffect.AddRange(ch.SetEffect);
		foreach (LifeActionManagementArtifactInfo a in ch.EquippedArtifact)
		{
			battle.CharacterSnapshot.EquippedArtifact.Add(new LifeActionEquippedArtifactInfo { EquipSlot = a.EquipSlot, ArtifactInstanceId = a.Artifact.ArtifactInstanceId, ArtifactId = a.Artifact.ArtifactId });
			battle.CharacterSnapshot.ManagementArtifact.Add(a);
		}
		int k = 0;
		foreach (D.LifeActionSpawnTable sp in DesignCache.Get("LifeActionSpawnTable", D.LifeActionSpawnTable.Parser).Where(s => s.StageId == stage.Id).OrderBy(s => s.SpawnIndex))
		{
			if (sp.Monster.Count == 0)
			{
				continue;
			}
			int idx = Weighted(sp.Ratio.Select(x => (int)Math.Round(x * 1000)).ToList());
			LifeActionSpawnInfo spawn = new LifeActionSpawnInfo { SpawnIndex = sp.SpawnIndex, MonsterId = sp.Monster[idx] };
			int pool = (idx < sp.DropItemPoolGroupId.Count) ? sp.DropItemPoolGroupId[idx] : 0;
			foreach (D.LifeActionDropItemPoolTable drop in DesignCache.Get("LifeActionDropItemPoolTable", D.LifeActionDropItemPoolTable.Parser).Where(d => d.GroupId == pool))
			{
				if (drop.RewardType.Count == 0 || Random.Shared.NextDouble() * 100.0 >= drop.DropPossibility)
				{
					continue;
				}
				int r = Weighted(drop.RewardRatio.Select(x => (int)Math.Round(x * 1000)).ToList());
				LifeActionRewardInfo reward = new LifeActionRewardInfo
				{
					RewardId = $"{battleId}-{sp.SpawnIndex}-{++k}",
					ItemType = drop.RewardType[r],
					ItemId = drop.RewardId[r],
					ItemCount = drop.RewardCount[r]
				};
				if (reward.ItemType == TypeArtifact)
				{
					LifeActionArtifactInfo art = RollArtifact(reward.ItemId, 0);
					if (art == null)
					{
						continue;
					}
					reward.MainOption = art.MainOption;
					reward.SubOption.AddRange(art.SubOption);
				}
				spawn.RewardInfo.Add(reward);
			}
			battle.SpawnInfo.Add(spawn);
		}
		c.St.PendingBattleId = battleId;
		c.St.PendingBattle = battle;
		c.St.ManagementStatus.LastCharacterId = ch.CharacterId;
		c.Row.Pending = "enter:" + req.EnterRequestId;
		_db.Updateable(c.Row).UpdateColumns(x => new { x.Pending }).ExecuteCommand();
		Save(c);
		return ResultUtil.CreateResult(new LifeActionBattleEnterResponse { BattleInfo = battle, Replayed = false });
	}

	// Entrega el botín recogido (solo lo que existía en la partida) y, si se venció al jefe, la recompensa de la fase.
	private LifeActionSettlementInfo Settle(Ctx c, long battleId, IEnumerable<LifeActionBattleRecord> records, bool allowClear, out bool replayed)
	{
		replayed = false;
		if (c.St.PendingBattle == null || c.St.PendingBattleId != battleId)
		{
			if (c.St.Settlement != null && c.St.Settlement.BattleId == battleId)
			{
				replayed = true;
				return c.St.Settlement;
			}
			return null;
		}
		LifeActionBattleInfo battle = c.St.PendingBattle;
		Dictionary<string, LifeActionRewardInfo> rewards = battle.SpawnInfo.SelectMany(s => s.RewardInfo).ToDictionary(r => r.RewardId);
		LifeActionGrantResultInfo grant = new LifeActionGrantResultInfo { Version = 1 };
		HashSet<string> taken = new HashSet<string>();
		bool bossDefeated = false;
		int bossTime = 0;
		foreach (LifeActionBattleRecord rec in records)
		{
			bossDefeated |= rec.BossDefeated;
			if (rec.BossDefeated && rec.BossDefeatTimeMs > 0)
			{
				bossTime = (bossTime == 0) ? rec.BossDefeatTimeMs : Math.Min(bossTime, rec.BossDefeatTimeMs);
			}
			foreach (string id in rec.AcquiredRewardId)
			{
				if (rewards.TryGetValue(id, out var r) && taken.Add(id))
				{
					grant.Reward.Add(GrantOne(c, r, grant));
				}
			}
		}
		D.LifeActionStageTable stage = DesignCache.Get("LifeActionStageTable", D.LifeActionStageTable.Parser).FirstOrDefault(s => s.Id == battle.StageId);
		bool firstClear = false;
		if (allowClear && bossDefeated && stage != null)
		{
			LifeActionStageInfo info = c.St.StageInfo.FirstOrDefault(s => s.StageId == stage.Id);
			if (info == null)
			{
				info = new LifeActionStageInfo { StageId = stage.Id };
				c.St.StageInfo.Add(info);
			}
			info.ClearCount++;
			if (bossTime > 0 && (info.BestBossDefeatTimeMs == 0 || bossTime < info.BestBossDefeatTimeMs))
			{
				info.BestBossDefeatTimeMs = bossTime;
			}
			if (!info.FirstClearRewardClaimed)
			{
				info.FirstClearRewardClaimed = true;
				firstClear = true;
				for (int i = 0; i < stage.ClearRewardType.Count; i++)
				{
					grant.FirstClear.Add(GrantOne(c, new LifeActionRewardInfo { RewardId = "clear-" + i, ItemType = stage.ClearRewardType[i], ItemId = stage.ClearRewardId[i], ItemCount = stage.ClearRewardCount[i] }, grant));
				}
				for (int i = 0; i < stage.ClearUnlockRewardType.Count; i++)
				{
					grant.FirstClear.Add(GrantOne(c, new LifeActionRewardInfo { RewardId = "unlock-" + i, ItemType = stage.ClearUnlockRewardType[i], ItemId = stage.ClearUnlockRewardId[i], ItemCount = 1 }, grant));
				}
			}
		}
		LifeActionSettlementInfo settlement = new LifeActionSettlementInfo
		{
			BattleId = battleId,
			Result = bossDefeated ? 1 : 2,
			SettleSource = allowClear ? 1 : 2,
			FirstClearGranted = firstClear,
			GrantResult = grant,
			StageId = battle.StageId
		};
		c.St.Settlement = settlement;
		c.St.PendingBattleId = 0;
		c.St.PendingBattle = null;
		return settlement;
	}

	private LifeActionGrantItemInfo GrantOne(Ctx c, LifeActionRewardInfo r, LifeActionGrantResultInfo grant)
	{
		LifeActionGrantItemInfo g = new LifeActionGrantItemInfo { RewardId = r.RewardId, ItemType = r.ItemType, ItemId = r.ItemId, ItemCount = r.ItemCount };
		if (r.ItemType == TypeArtifact)
		{
			for (int n = 0; n < Math.Max(1, r.ItemCount); n++)
			{
				LifeActionArtifactInfo art = RollArtifact(r.ItemId, c.Row.NextArtifactId++);
				if (art == null)
				{
					continue;
				}
				if (r.MainOption != null && n == 0)
				{
					art.MainOption = r.MainOption.Clone();
					art.SubOption.Clear();
					art.SubOption.AddRange(r.SubOption);
				}
				AddArtifact(c, art);
				grant.Artifact.Add(art);
				g.ArtifactInstanceId = art.ArtifactInstanceId;
			}
		}
		else if (r.ItemType != 0 && r.ItemCount > 0)
		{
			InventoryOps.Grant(_db, c.Uid, r.ItemType, r.ItemId, r.ItemCount);
		}
		return g;
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeActionBattleEnd(string data, string uid)
	{
		LifeActionBattleEndRequest req = Parse(data, LifeActionBattleEndRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeActionSettlementInfo s = Settle(c, req.BattleId, (req.Record == null) ? new LifeActionBattleRecord[0] : new[] { req.Record }, allowClear: true, out var replayed);
		if (s == null)
		{
			return Error();
		}
		Refresh(c);
		Save(c);
		return ResultUtil.CreateResult(new LifeActionBattleEndResponse { Settlement = s, Replayed = replayed });
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeActionAbortedReward(string data, string uid)
	{
		LifeActionAbortedRewardRequest req = Parse(data, LifeActionAbortedRewardRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeActionSettlementInfo s = Settle(c, req.BattleId, req.Record, allowClear: false, out var replayed);
		if (s == null)
		{
			return ResultUtil.CreateResult(new LifeActionAbortedRewardResponse { Outcome = 0 });
		}
		Refresh(c);
		Save(c);
		return ResultUtil.CreateResult(new LifeActionAbortedRewardResponse { Outcome = 1, Settlement = s, Replayed = replayed });
	}

	// ---------- artefactos ----------

	private IEnumerable<LifeActionCharacterManagementInfo> Chars(Ctx c, IEnumerable<int> ids)
	{
		return c.St.ManagementStatus.Character.Where(x => ids.Contains(x.CharacterId)).Select(x => x.Clone());
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeActionArtifactEquip(string data, string uid)
	{
		LifeActionArtifactEquipRequest req = Parse(data, LifeActionArtifactEquipRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeActionManagementArtifactInfo a = Find(c, req.ArtifactInstanceId);
		D.LifeActionArtifactTable t = (a == null) ? null : Artifacts.FirstOrDefault(x => x.Id == a.Artifact.ArtifactId);
		if (a == null || t == null || Character(c, req.CharacterId) == null)
		{
			return Error();
		}
		HashSet<int> touched = new HashSet<int> { req.CharacterId };
		if (a.EquipCharacterId != 0)
		{
			touched.Add(a.EquipCharacterId);
		}
		// Un hueco por tipo de pieza: lo que hubiera ahí se quita.
		foreach (LifeActionManagementArtifactInfo other in c.St.Artifact.Where(x => x.EquipCharacterId == req.CharacterId && x.EquipSlot == t.PartsType && x != a))
		{
			other.EquipCharacterId = 0;
			other.EquipSlot = 0;
			other.Artifact.IsActive = false;
		}
		a.EquipCharacterId = req.CharacterId;
		a.EquipSlot = t.PartsType;
		a.Artifact.IsActive = true;
		Refresh(c);
		Save(c);
		LifeActionArtifactEquipResponse resp = new LifeActionArtifactEquipResponse();
		resp.Character.AddRange(Chars(c, touched));
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeActionArtifactUnequip(string data, string uid)
	{
		LifeActionArtifactUnequipRequest req = Parse(data, LifeActionArtifactUnequipRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeActionManagementArtifactInfo a = Find(c, req.ArtifactInstanceId);
		if (a == null || a.EquipCharacterId == 0)
		{
			return Error();
		}
		int ch = a.EquipCharacterId;
		a.EquipCharacterId = 0;
		a.EquipSlot = 0;
		a.Artifact.IsActive = false;
		Refresh(c);
		Save(c);
		LifeActionArtifactUnequipResponse resp = new LifeActionArtifactUnequipResponse();
		resp.Character.AddRange(Chars(c, new[] { ch }));
		return ResultUtil.CreateResult(resp);
	}

	// Intercambia dónde está equipado cada artefacto de la lista (pares).
	[BatchEndpoint(null)]
	public GameActionResult LifeActionArtifactSwap(string data, string uid)
	{
		LifeActionArtifactSwapRequest req = Parse(data, LifeActionArtifactSwapRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		HashSet<int> touched = new HashSet<int>();
		for (int i = 0; i + 1 < req.ArtifactInstanceId.Count; i += 2)
		{
			LifeActionManagementArtifactInfo a = Find(c, req.ArtifactInstanceId[i]);
			LifeActionManagementArtifactInfo b = Find(c, req.ArtifactInstanceId[i + 1]);
			if (a == null || b == null)
			{
				return Error();
			}
			(a.EquipCharacterId, b.EquipCharacterId) = (b.EquipCharacterId, a.EquipCharacterId);
			(a.EquipSlot, b.EquipSlot) = (b.EquipSlot, a.EquipSlot);
			a.Artifact.IsActive = a.EquipCharacterId != 0;
			b.Artifact.IsActive = b.EquipCharacterId != 0;
			touched.Add(a.EquipCharacterId);
			touched.Add(b.EquipCharacterId);
		}
		touched.Remove(0);
		Refresh(c);
		Save(c);
		LifeActionArtifactSwapResponse resp = new LifeActionArtifactSwapResponse();
		resp.Character.AddRange(Chars(c, touched));
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeActionArtifactLock(string data, string uid)
	{
		LifeActionArtifactLockRequest req = Parse(data, LifeActionArtifactLockRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeActionManagementArtifactInfo a = Find(c, req.ArtifactInstanceId);
		if (a == null)
		{
			return Error();
		}
		a.IsLock = req.IsLock;
		Save(c);
		return ResultUtil.CreateResult(new LifeActionArtifactLockResponse { Artifact = a });
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeActionArtifactUpgrade(string data, string uid)
	{
		LifeActionArtifactUpgradeRequest req = Parse(data, LifeActionArtifactUpgradeRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeActionManagementArtifactInfo a = Find(c, req.ArtifactInstanceId);
		D.LifeActionArtifactTable t = (a == null) ? null : Artifacts.FirstOrDefault(x => x.Id == a.Artifact.ArtifactId);
		int count = Math.Max(1, req.Count);
		if (t == null || a.Artifact.Level + count > t.MaxLevel)
		{
			return Error();
		}
		Dictionary<(int type, int id), long> cost = new Dictionary<(int, int), long>();
		for (int lv = a.Artifact.Level; lv < a.Artifact.Level + count; lv++)
		{
			D.LifeActionArtifactGrowthTable g = DesignCache.Get("LifeActionArtifactGrowthTable", D.LifeActionArtifactGrowthTable.Parser).FirstOrDefault(x => x.GroupId == t.GrowthGroupId && x.Id == lv);
			if (g == null)
			{
				return Error();
			}
			for (int i = 0; i < g.UpgradeItemType.Count; i++)
			{
				AddCost(cost, g.UpgradeItemType[i], g.UpgradeItemId[i], g.UpgradeItemCount[i]);
			}
			AddCost(cost, g.UpgradePriceType, g.UpgradePriceId, g.UpgradePriceCount);
		}
		if (!CanPay(c, cost))
		{
			return Error();
		}
		List<LifeActionCostInfo> paid = PayCost(c, cost);
		a.Artifact.Level += count;
		if (a.Artifact.MainOption != null)
		{
			a.Artifact.MainOption.Value += a.Artifact.MainOption.GrowthValue * count;
		}
		Refresh(c);
		Save(c);
		LifeActionArtifactUpgradeResponse resp = new LifeActionArtifactUpgradeResponse { Artifact = a };
		resp.Cost.AddRange(paid);
		return ResultUtil.CreateResult(resp);
	}

	private bool Free(LifeActionManagementArtifactInfo a)
	{
		return a != null && !a.IsLock && a.EquipCharacterId == 0;
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeActionArtifactCombine(string data, string uid)
	{
		LifeActionArtifactCombineRequest req = Parse(data, LifeActionArtifactCombineRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		List<LifeActionManagementArtifactInfo> used = req.ArtifactInstanceId.Distinct().Select(id => Find(c, id)).ToList();
		if (used.Count == 0 || used.Any(a => !Free(a)))
		{
			return Error();
		}
		List<int> grades = used.Select(a => a.Artifact.Grade).OrderBy(g => g).ToList();
		D.LifeActionArtifactCombineTable row = DesignCache.Get("LifeActionArtifactCombineTable", D.LifeActionArtifactCombineTable.Parser).FirstOrDefault(r => r.ConsumeArtifactGrade.OrderBy(g => g).SequenceEqual(grades));
		if (row == null)
		{
			return Error();
		}
		Dictionary<(int type, int id), long> cost = new Dictionary<(int, int), long>();
		AddCost(cost, row.CombinePriceType, row.CombinePriceId, row.CombinePriceCount);
		if (!CanPay(c, cost))
		{
			return Error();
		}
		LifeActionArtifactCombineResponse resp = new LifeActionArtifactCombineResponse();
		resp.Cost.AddRange(PayCost(c, cost));
		foreach (LifeActionManagementArtifactInfo a in used)
		{
			c.St.Artifact.Remove(a);
			resp.DeletedArtifactInstanceId.Add(a.Artifact.ArtifactInstanceId);
		}
		double roll = Random.Shared.NextDouble();
		int grade = (roll < row.Grade1Ratio) ? 1 : ((roll < row.Grade1Ratio + row.Grade2Ratio) ? 2 : 3);
		List<D.LifeActionArtifactTable> candidates = Artifacts.Where(t => t.Grade == grade).ToList();
		if (candidates.Count == 0)
		{
			candidates = Artifacts.Where(t => t.Grade == grades.Max()).ToList();
		}
		LifeActionArtifactInfo art = RollArtifact(candidates[Random.Shared.Next(candidates.Count)].Id, c.Row.NextArtifactId++);
		LifeActionManagementArtifactInfo added = AddArtifact(c, art);
		resp.Artifact.Add(added);
		if (art.CollectionNew)
		{
			resp.NewCollectionArtifactId.Add(art.ArtifactId);
		}
		Refresh(c);
		Save(c);
		return ResultUtil.CreateResult(resp);
	}

	[BatchEndpoint(null)]
	public GameActionResult LifeActionArtifactSplit(string data, string uid)
	{
		LifeActionArtifactSplitRequest req = Parse(data, LifeActionArtifactSplitRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		List<LifeActionManagementArtifactInfo> used = req.ArtifactInstanceId.Distinct().Select(id => Find(c, id)).ToList();
		if (used.Count == 0 || used.Any(a => !Free(a)))
		{
			return Error();
		}
		LifeActionArtifactSplitResponse resp = new LifeActionArtifactSplitResponse();
		Dictionary<(int type, int id), long> reward = new Dictionary<(int, int), long>();
		foreach (LifeActionManagementArtifactInfo a in used)
		{
			D.LifeActionArtifactSplitTable row = DesignCache.Get("LifeActionArtifactSplitTable", D.LifeActionArtifactSplitTable.Parser).FirstOrDefault(r => r.Id == a.Artifact.Grade);
			if (row != null)
			{
				AddCost(reward, row.RewardType, row.RewardId, row.RewardCount);
			}
			c.St.Artifact.Remove(a);
			resp.DeletedArtifactInstanceId.Add(a.Artifact.ArtifactInstanceId);
		}
		foreach (KeyValuePair<(int type, int id), long> r in reward)
		{
			InventoryOps.Grant(_db, c.Uid, r.Key.type, r.Key.id, (int)r.Value);
			resp.Reward.Add(new LifeActionCostInfo { ItemType = r.Key.type, ItemId = r.Key.id, ItemCount = r.Value, RemainingCount = InventoryOps.GetBalance(_db, c.Uid, r.Key.type, r.Key.id) });
		}
		Refresh(c);
		Save(c);
		return ResultUtil.CreateResult(resp);
	}

	// ---------- habilidades ----------

	[BatchEndpoint(null)]
	public GameActionResult LifeActionSkillUpgrade(string data, string uid)
	{
		LifeActionSkillUpgradeRequest req = Parse(data, LifeActionSkillUpgradeRequest.Parser);
		Ctx c = Load(long.Parse(uid));
		LifeActionSkillLevelInfo skill = Character(c, req.CharacterId)?.SkillLevel.FirstOrDefault(s => s.SkillGroupId == req.SkillGroupId);
		if (skill == null)
		{
			return Error();
		}
		D.LifeActionSkillTable next = DesignCache.Get("LifeActionSkillTable", D.LifeActionSkillTable.Parser).FirstOrDefault(s => s.GroupId == req.SkillGroupId && s.Id == skill.Level + 1);
		if (next == null)
		{
			return Error();
		}
		Dictionary<(int type, int id), long> cost = new Dictionary<(int, int), long>();
		AddCost(cost, next.ItemType, next.ItemId, next.ItemCount);
		if (!CanPay(c, cost))
		{
			return Error();
		}
		LifeActionSkillUpgradeResponse resp = new LifeActionSkillUpgradeResponse { CharacterId = req.CharacterId, SkillGroupId = req.SkillGroupId };
		resp.Cost.AddRange(PayCost(c, cost));
		skill.Level = next.Id;
		resp.Level = skill.Level;
		Refresh(c);
		Save(c);
		return ResultUtil.CreateResult(resp);
	}
}
