using Bd2.Server.Common.Proto.Design.common;
using D = Bd2.Server.Common.Proto.Design.common;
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

namespace Bd2.Server.Services.Game;

// Mundo, packs, misiones, campo, batallas rápidas/background y recomendaciones (29 endpoints, 2.40.16).
public class GameWorldQuestService : IGameWorldQuestService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameWorldQuestService> _logger;

	public GameWorldQuestService(ISqlSugarClient db, ILogger<GameWorldQuestService> logger)
	{
		_db = db;
		_logger = logger;
	}

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private UserMiscStateDao EnsureMisc(long uid)
	{
		UserMiscStateDao s = _db.Queryable<UserMiscStateDao>().First(x => x.Uid == uid);
		if (s == null)
		{
			s = new UserMiscStateDao { Uid = uid, ClaimedKeysJson = "[]" };
			s.Index = _db.Insertable(s).ExecuteReturnIdentity();
		}
		return s;
	}

	private bool ClaimOnce(long uid, string key)
	{
		UserMiscStateDao st = EnsureMisc(uid);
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
	public GameActionResult FieldEventSpawnStart(string data, string uid)
	{
		FieldEventSpawnStartRequest req = Parse(data, FieldEventSpawnStartRequest.Parser);
		return ResultUtil.CreateResult(new FieldEventSpawnStartResponse
		{
			Progress = new FieldEventSpawnProgressInfo { EventScheduleId = req.EventScheduleId, GroupId = req.GroupId }
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult FieldEventSpawnReward(string data, string uid)
	{
		long self = long.Parse(uid);
		FieldEventSpawnRewardRequest req = Parse(data, FieldEventSpawnRewardRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		// Monstruo del evento de campo: su recompensa está en la tabla de monstruos del mapa del evento.
		D.FieldEventMonsterTable em = TableReward.T("FieldEventMonsterTable", D.FieldEventMonsterTable.Parser).FirstOrDefault(x => x.GroupId == req.GroupId && x.EventMonsterId == req.MonsterId)
			?? TableReward.T("FieldEventMonsterTable", D.FieldEventMonsterTable.Parser).FirstOrDefault(x => x.EventMonsterId == req.MonsterId);
		if (em == null || !ClaimOnce(self, $"fevspawn:{req.EventScheduleId}:{req.SpawnEventId}:{req.MonsterId}:{DateTime.Now:yyyyMMdd}")) return ResultUtil.CreateErrorResult(-1);
		GiveFieldMonster(self, em.PackId, em.EventMonsterId, bundle);
		return ResultUtil.CreateResult(new FieldEventSpawnRewardResponse { RewardBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult FieldMonsterDamage(string data, string uid)
	{
		Parse(data, FieldMonsterDamageRequest.Parser);
		return ResultUtil.CreateResult(new FieldMonsterDamageResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FieldMonsterReward(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, FieldMonsterRewardRequest.Parser);
		// La petición no dice qué monstruo: la recompensa del monstruo ya se entrega al vencerlo (BattleEnd).
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		FieldMonsterRewardResponse res = new FieldMonsterRewardResponse();
		res.ItemInfo.AddRange(bundle.ItemInfo);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult FieldObjectPreview(string data, string uid)
	{
		Parse(data, FieldObjectPreviewRequest.Parser);
		return ResultUtil.CreateResult(new FieldObjectPreviewResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FieldObjectResearch(string data, string uid)
	{
		long self = long.Parse(uid);
		FieldObjectResearchRequest req = Parse(data, FieldObjectResearchRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		Dictionary<int, long>? ro = PackRaw.Row(req.PackId, "FieldResearchObjectTable", req.ObjectId);
		if (ClaimOnce(self, $"fobjres:{req.PackId}:{req.ObjectId}"))
		{
			if (ro != null)
			{
				TableReward.Give(_db, self, (int)PackRaw.Get(ro, 16), (int)PackRaw.Get(ro, 15), (int)PackRaw.Get(ro, 14), bundle);
			}
			else
			{
				Dictionary<int, long>? grp = PackRaw.Row(req.PackId, "FieldRewardObjectGroupTable", req.ObjectId);
				if (grp != null)
				{
					TableReward.Group(_db, self, (int)PackRaw.Get(grp, 10), bundle);
				}
			}
		}
		FieldObjectResearchResponse res = new FieldObjectResearchResponse();
		res.RewardItem.AddRange(bundle.ItemInfo);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult FieldObjectRespawn(string data, string uid)
	{
		Parse(data, FieldObjectRespawnRequest.Parser);
		return ResultUtil.CreateResult(new FieldObjectRespawnResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FieldObjectRewardList(string data, string uid)
	{
		long self = long.Parse(uid);
		FieldObjectRewardListRequest req = Parse(data, FieldObjectRewardListRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		int granted = 0;
		foreach (FieldObjectBaseInfo o in req.FieldObjectInfo)
		{
			Dictionary<int, long> grp = FieldBuffs.ObjectGroup(req.PackId, o.GroupId, o.Id);
			if (grp == null || FieldBuffs.IsReusable(req.PackId, o.GroupId, o.Id)) continue;
			// Mismo registro que al abrirlo a mano: así no se cobra dos veces y al volver a entrar sale ya recogido.
			FieldObjectStateDao state = _db.Queryable<FieldObjectStateDao>().First(x => x.Uid == self && x.PackId == req.PackId && x.GroupId == o.GroupId && x.ObjectId == o.Id);
			if (state?.IsRewardObtained == 1) continue;
			bool first = ClaimOnce(self, $"fobj:{req.PackId}:{o.GroupId}:{o.Id}");
			if (state == null) _db.Insertable(new FieldObjectStateDao { Uid = self, PackId = req.PackId, GroupId = o.GroupId, ObjectId = o.Id, IsRewardObtained = 1 }).ExecuteCommand();
			else
			{
				state.IsRewardObtained = 1;
				_db.Updateable(state).UpdateColumns(x => new { x.IsRewardObtained }).ExecuteCommand();
			}
			if (!first) continue;
			TableReward.Group(_db, self, (int)PackRaw.Get(grp, 10), bundle);
			granted++;
		}
		return ResultUtil.CreateResult(new FieldObjectRewardListResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult InteractionTrigger(string data, string uid)
	{
		Parse(data, InteractionTriggerRequest.Parser);
		return ResultUtil.CreateResult(new InteractionTriggerResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult Overwhelm(string data, string uid)
	{
		long self = long.Parse(uid);
		OverwhelmRequest req = Parse(data, OverwhelmRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		int pack = req.QuestInfo.Select(x => x.PackId).FirstOrDefault(x => x != 0);
		if (pack == 0) pack = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self)?.LastPlayPackId ?? 0;
		foreach (OverwhelmMonsterInfo m in req.MonsterInfo)
			GiveFieldMonster(self, pack, m.MonsterId, bundle);
		OverwhelmResponse res = new OverwhelmResponse { RewardBundle = bundle };
		// Vencer sin combatir da la misma experiencia que el combate, al equipo de la formación.
		int exp = req.MonsterInfo.Sum(m => BattleDeckManager.GetBattleDeckTable(pack, m.BattleDeck)?.Exp ?? 0);
		List<long> team = _db.Queryable<DeckInfoDao>().Where(x => x.Uid == self).Select(x => x.CharInvenIndex).ToList();
		res.CharInfo.AddRange(CharExp.Add(_db, self, team, exp).Select(GameCharExtraService.ToCharDb));
		foreach (OverwhelmMonsterInfo m in req.MonsterInfo)
		{
			res.MonsterInfo.Add(new MonsterDBInfo
			{
				MonsterId = m.MonsterId,
				BattleDeck = m.BattleDeck,
				GroupId = m.GroupId,
				ActiveFlag = false,
				RespawnTime = ResetTimes.NowMs() + 60_000L
			});
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult PackDetailInfo(string data, string uid)
	{
		Parse(data, PackDetailInfoRequest.Parser);
		return ResultUtil.CreateResult(new PackDetailInfoResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult PackEventStoryClear(string data, string uid)
	{
		long self = long.Parse(uid);
		PackEventStoryClearRequest req = Parse(data, PackEventStoryClearRequest.Parser);
		if (!ClaimOnce(self, $"packevstory:{req.EventUid}:{req.GroupId}:{req.Id}")) return ResultUtil.CreateErrorResult(-1);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		D.PackEventStoryTable story = TableReward.T("PackEventStoryTable", D.PackEventStoryTable.Parser).FirstOrDefault(x => x.GroupId == req.GroupId && x.Id == req.Id);
		if (story != null) TableReward.Give(_db, self, story.RewardType, story.RewardId, story.RewardCount, bundle);
		return ResultUtil.CreateResult(new PackEventStoryClearResponse
		{
			RewardInfoBundle = bundle,
			ClearInfo = new PackEventStoryDBInfo { EventUid = req.EventUid, GroupId = req.GroupId, Id = req.Id }
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult PackEventStoryReplayClear(string data, string uid)
	{
		long self = long.Parse(uid);
		PackEventStoryReplayClearRequest req = Parse(data, PackEventStoryReplayClearRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		// Repetir una historia de evento no vuelve a dar su recompensa: solo la primera vez (si no se cobró al terminarla).
		D.PackEventStoryTable story = TableReward.T("PackEventStoryTable", D.PackEventStoryTable.Parser).FirstOrDefault(x => x.GroupId == req.GroupId && x.Id == req.Id);
		if (story != null && ClaimOnce(self, $"packevreplay:{req.GroupId}:{req.Id}"))
		{
			TableReward.Give(_db, self, story.RewardType, story.RewardId, story.RewardCount, bundle);
		}
		return ResultUtil.CreateResult(new PackEventStoryReplayClearResponse { RewardInfoBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult PackRewardObjectCount(string data, string uid)
	{
		Parse(data, PackRewardObjectCountRequest.Parser);
		return ResultUtil.CreateResult(new PackRewardObjectCountResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult PackSubQuestClearInfo(string data, string uid)
	{
		Parse(data, PackSubQuestClearInfoRequest.Parser);
		return ResultUtil.CreateResult(new PackSubQuestClearInfoResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult PackSummaryInfoList(string data, string uid)
	{
		Parse(data, PackSummaryInfoListRequest.Parser);
		return ResultUtil.CreateResult(new PackSummaryInfoListResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult QuestInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		QuestInfoRequest req = Parse(data, QuestInfoRequest.Parser);
		QuestInfoDao row = _db.Queryable<QuestInfoDao>().First(x => x.Uid == self && x.PackId == req.PackId);
		QuestInfoResponse res = new QuestInfoResponse();
		if (row != null)
		{
			if (row.QuestId > 0) res.QuestInfo.Add(new QuestDBInfo { Id = row.QuestId });
			if (!string.IsNullOrWhiteSpace(row.QuestClear))
			{
				try
				{
					List<int>? cleared = JsonConvert.DeserializeObject<List<int>>(row.QuestClear);
					if (cleared != null) res.ClearQuestIds.AddRange(cleared);
				}
				catch { }
			}
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult QuestGiveUp(string data, string uid)
	{
		long self = long.Parse(uid);
		QuestGiveUpRequest req = Parse(data, QuestGiveUpRequest.Parser);
		QuestInfoDao row = _db.Queryable<QuestInfoDao>().First(x => x.Uid == self && x.PackId == req.PackId);
		if (row != null && row.QuestId == req.QuestId)
		{
			row.QuestId = 0;
			_db.Updateable(row).UpdateColumns(x => new { x.QuestId }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new QuestGiveUpResponse { QuestId = req.QuestId });
	}

	[BatchEndpoint(null)]
	public GameActionResult QuestImmortalReset(string data, string uid)
	{
		Parse(data, QuestImmortalResetRequest.Parser);
		return ResultUtil.CreateResult(new QuestImmortalResetResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult QuestRetryBattleSkipSave(string data, string uid)
	{
		long self = long.Parse(uid);
		QuestRetryBattleSkipSaveRequest req = Parse(data, QuestRetryBattleSkipSaveRequest.Parser);
		UserMiscStateDao st = EnsureMisc(self);
		HashSet<int> packs = new HashSet<int>();
		if (!string.IsNullOrWhiteSpace(st.QuestRetrySkipPacksCsv))
			foreach (string p in st.QuestRetrySkipPacksCsv.Split(','))
				if (int.TryParse(p, out int id)) packs.Add(id);
		if (req.IsBattleSkip) packs.Add(req.PackId);
		else packs.Remove(req.PackId);
		st.QuestRetrySkipPacksCsv = string.Join(",", packs.OrderBy(x => x));
		_db.Updateable(st).UpdateColumns(x => new { x.QuestRetrySkipPacksCsv }).ExecuteCommand();
		return ResultUtil.CreateResult(new QuestRetryBattleSkipSaveResponse { IsBattleSkip = req.IsBattleSkip });
	}

	[BatchEndpoint(null)]
	public GameActionResult SkyWayEnter(string data, string uid)
	{
		SkyWayEnterRequest req = Parse(data, SkyWayEnterRequest.Parser);
		SkyWayEnterResponse res = new SkyWayEnterResponse();
		for (int i = 1; i <= 3; i++)
			res.MonsterInfo.Add(new MonsterDBInfo { MonsterId = req.GroupId * 100 + i, BattleDeck = i, GroupId = req.GroupId, ActiveFlag = true });
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult DispatchReward(string data, string uid)
	{
		long self = long.Parse(uid);
		DispatchRewardRequest req = Parse(data, DispatchRewardRequest.Parser);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		foreach (int id in req.DispatchId.Distinct())
		{
			D.DispatchTable d = TableReward.T("DispatchTable", D.DispatchTable.Parser).FirstOrDefault(x => x.Id == id);
			if (d != null) TableReward.Group(_db, self, d.RewardGroupId, bundle);
		}
		DispatchRewardResponse res = new DispatchRewardResponse();
		res.ItemInfo.AddRange(bundle.ItemInfo);
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult BackgroundBattleRun(string data, string uid)
	{
		long self = long.Parse(uid);
		BackgroundBattleRunRequest req = Parse(data, BackgroundBattleRunRequest.Parser);
		int count = Math.Max(1, req.BattleCount);
		BackgroundBattleStateDao row = _db.Queryable<BackgroundBattleStateDao>().First(x => x.Uid == self && x.BattleMode == req.BattleMode);
		if (row == null)
		{
			_db.Insertable(new BackgroundBattleStateDao
			{
				Uid = self,
				BattleMode = req.BattleMode,
				TotalBattleCount = count,
				CompletedBattleCount = count,
				WinCount = count,
				LoseCount = 0,
				StateType = 2
			}).ExecuteCommand();
		}
		else
		{
			row.TotalBattleCount = count;
			row.CompletedBattleCount = count;
			row.WinCount = count;
			row.LoseCount = 0;
			row.StateType = 2;
			_db.Updateable(row).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new BackgroundBattleRunResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult BackgroundBattleStatus(string data, string uid)
	{
		long self = long.Parse(uid);
		BackgroundBattleStatusRequest req = Parse(data, BackgroundBattleStatusRequest.Parser);
		BackgroundBattleStateDao row = _db.Queryable<BackgroundBattleStateDao>().First(x => x.Uid == self && x.BattleMode == req.BattleMode);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (row != null && row.CompletedBattleCount > 0 && row.StateType == 2)
		{
			// Las batallas en segundo plano repiten la última batalla del mapa: misma recompensa que ella.
			GiveDeck(self, row.BattleMode, 0, row.WinCount, bundle);
			row.StateType = 0;
			_db.Updateable(row).UpdateColumns(x => new { x.StateType }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new BackgroundBattleStatusResponse
		{
			TotalBattleCount = row?.TotalBattleCount ?? 0,
			CompletedBattleCount = row?.CompletedBattleCount ?? 0,
			StateType = row?.StateType ?? 0,
			WinCount = row?.WinCount ?? 0,
			LoseCount = row?.LoseCount ?? 0,
			RewardInfoBundle = bundle
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult BackgroundBattleCancel(string data, string uid)
	{
		long self = long.Parse(uid);
		BackgroundBattleCancelRequest req = Parse(data, BackgroundBattleCancelRequest.Parser);
		BackgroundBattleStateDao row = _db.Queryable<BackgroundBattleStateDao>().First(x => x.Uid == self && x.BattleMode == req.BattleMode);
		if (row != null)
		{
			row.StateType = 0;
			_db.Updateable(row).UpdateColumns(x => new { x.StateType }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new BackgroundBattleCancelResponse
		{
			TotalBattleCount = row?.TotalBattleCount ?? 0,
			CompletedBattleCount = row?.CompletedBattleCount ?? 0,
			WinCount = row?.WinCount ?? 0,
			LoseCount = row?.LoseCount ?? 0
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult QuickBattle(string data, string uid)
	{
		long self = long.Parse(uid);
		QuickBattleRequest req = Parse(data, QuickBattleRequest.Parser);
		int count = Math.Max(1, req.BattleCount);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (!GiveDeck(self, req.BattleMode, req.BattleIndex, count, bundle)) return ResultUtil.CreateErrorResult(-1);
		return ResultUtil.CreateResult(new QuickBattleResponse { RewardBundle = bundle });
	}

	[BatchEndpoint(null)]
	public GameActionResult PopularEquipInfo(string data, string uid)
	{
		Parse(data, PopularEquipInfoRequest.Parser);
		return ResultUtil.CreateResult(new PopularEquipInfoResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult RecommendDeckInfo(string data, string uid)
	{
		Parse(data, RecommendDeckInfoRequest.Parser);
		return ResultUtil.CreateResult(new RecommendDeckInfoResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult RecommendDeckUserOptionSave(string data, string uid)
	{
		long self = long.Parse(uid);
		RecommendDeckUserOptionSaveRequest req = Parse(data, RecommendDeckUserOptionSaveRequest.Parser);
		UserMiscStateDao st = EnsureMisc(self);
		st.RecommendDeckOptionJson = JsonConvert.SerializeObject(new
		{
			IsSave = req.OptionInfo?.IsSave ?? false,
			IsOnlyCharOwnDisplay = req.OptionInfo?.IsOnlyCharOwnDisplay ?? false
		});
		_db.Updateable(st).UpdateColumns(x => new { x.RecommendDeckOptionJson }).ExecuteCommand();
		return ResultUtil.CreateResult(new RecommendDeckUserOptionSaveResponse());
	}

	// Recompensa de un monstruo de campo según FieldMonsterTable de su mapa.
	private void GiveFieldMonster(long uid, int packId, int monsterId, RewardDBInfoBundle bundle)
	{
		var m = PackRaw.FieldMonsterReward(packId, monsterId);
		if (m.type != 0) TableReward.Give(_db, uid, m.type, m.id, m.count, bundle);
	}

	// Batalla rápida: la recompensa del mazo de batalla (BattleDeckTable) del mapa, por cada batalla.
	private bool GiveDeck(long uid, int battleMode, int battleIndex, int times, RewardDBInfoBundle bundle)
	{
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == uid);
		if (u == null || times <= 0) return false;
		BattleDeckTable deck = null;
		try { deck = battleIndex > 0 ? BattleDeckManager.GetBattleDeckTable(u.LastPlayPackId, battleIndex) : null; } catch { }
		if (deck == null) return false;
		TableReward.Give(_db, uid, deck.RewardType, deck.RewardId, deck.RewardCount, bundle, times);
		return true;
	}
}
