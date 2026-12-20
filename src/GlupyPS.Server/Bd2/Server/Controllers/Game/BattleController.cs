using System.Linq;
using Bd2.Server.Services.Game;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using Bd2.Server.Common.Cache;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Google.Protobuf;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace Bd2.Server.Controllers.Game;

[Authorize]
[ApiController]
[Route("Game/[Action]")]
public class BattleController : ControllerBase
{
	private readonly ILogger<BattleController> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IActionService _actionService;

	public BattleController(ILogger<BattleController> logger, ISqlSugarClient db, IActionService actionService)
	{
		_db = db;
		_logger = logger;
		_actionService = actionService;
	}

	[HttpPut]
	public GameActionResult BattleEnter([FromBody] string data)
	{
		BattleEnterRequest battleEnterRequest = ProtoUtil.Deserialize<BattleEnterRequest>(data);
		BattleEnterResponse battleEnterResponse = new BattleEnterResponse();
		battleEnterResponse.BattleDeck = battleEnterRequest.BattleDeck;
		// Sin evento de mejora mundial ni bonificaciones inventadas: solo las que da el juego.
		BattleDeckCache.CacheInsertAddMinutes(User.FindFirst("user").Value, battleEnterRequest, 60);
		return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)battleEnterResponse), 52);
	}

	[HttpPut]
	public GameActionResult BattleStart([FromBody] string data)
	{
		BattleStartRequest battleStartRequest = ProtoUtil.Deserialize<BattleStartRequest>(data);
		BattleStartResponse battleStartResponse = new BattleStartResponse
		{
			BattleRandomSeed = new Random().Next(0, 1000000)
		};
		return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)battleStartResponse), 14);
	}

	[HttpPut]
	public GameActionResult BattleEnd([FromBody] string data)
	{
		BattleEndRequest battleEndRequest = ProtoUtil.Deserialize<BattleEndRequest>(data);
		BattleEnterRequest battleEnterRequest = BattleDeckCache.CacheValue(User.FindFirst("user").Value) as BattleEnterRequest;
		BattleDeckCache.CacheNull(User.FindFirst("user").Value);
		long ecUid = long.Parse(User.FindFirst("user").Value);
		int battleMode = battleEnterRequest?.BattleMode ?? 0;
		// Evil Castle: el roguelike usa personajes de la partida, no los del inventario.
		if (battleMode == GameEvilCastleService.ModeRogueLike || battleMode == GameEvilCastleService.ModeRogueLikeCrystal)
		{
			BattleEndResponse rl = new BattleEndResponse { BattleResult = battleEndRequest.BattleResult, RewardBundle = new RewardDBInfoBundle() };
			new GameEvilCastleService(_db).OnRogueLikeBattleEnd(ecUid, battleEndRequest, rl);
			return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)rl), 14);
		}
		BattleDeckTable battleDeckTable = null;
		try
		{
			battleDeckTable = battleEnterRequest == null ? null : BattleDeckManager.GetBattleDeckTable(battleEndRequest.PackId, battleEnterRequest.BattleDeck);
		}
		catch (KeyNotFoundException)
		{
		}
		RewardDBInfoBundle rewardDBInfoBundle = new RewardDBInfoBundle();
		for (int i = 0; battleDeckTable != null && i < battleDeckTable.RewardId.Count; i++)
		{
			ItemDBInfo itemDBInfo = new ItemDBInfo();
			if (battleDeckTable.RewardType[i] <= 4)
			{
				_actionService.SendItemToUser(battleDeckTable.RewardId[i], battleDeckTable.RewardType[i], battleDeckTable.RewardCount[i], User.FindFirst("user").Value);
				itemDBInfo.Type = battleDeckTable.RewardType[i];
				itemDBInfo.Count = battleDeckTable.RewardCount[i];
			}
			else if (battleDeckTable.RewardType[i] == 9)
			{
				itemDBInfo = _actionService.SendItemToBag(battleDeckTable.RewardId[i], battleDeckTable.RewardType[i], battleDeckTable.RewardCount[i], User.FindFirst("user").Value);
			}
			else
			{
				itemDBInfo = _actionService.SendItemToBag(battleDeckTable.RewardId[i], battleDeckTable.RewardType[i], battleDeckTable.RewardCount[i], User.FindFirst("user").Value);
			}
			rewardDBInfoBundle.ItemInfo.Add(itemDBInfo);
		}
		foreach (CharDBInfo charDbInfo in battleEndRequest.CharInfo)
		{
			CharInfoDao charInfoDao = _db.Queryable<CharInfoDao>().First((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.InvenIndex == charDbInfo.InvenIndex));
			if (charInfoDao != null && charDbInfo.Hp > charInfoDao.Hp)
			{
				charInfoDao.Hp = charDbInfo.Hp;
				_db.Updateable<CharInfoDao>(charInfoDao).ExecuteCommand();
			}
		}
		BattleEndResponse battleEndResponse = new BattleEndResponse();
		battleEndResponse.BattleResult = battleEndRequest.BattleResult;
		battleEndResponse.CharInfo.AddRange((IEnumerable<CharDBInfo>)battleEndRequest.CharInfo);
		battleEndResponse.RewardBundle = rewardDBInfoBundle;
		if (battleMode == GameEvilCastleService.ModeEvilCastle)
		{
			new GameEvilCastleService(_db).OnEvilCastleBattleEnd(ecUid, battleEnterRequest, battleEndRequest, battleEndResponse);
		}
		else if (battleMode == GameEvilCastleService.ModeGreed || battleMode == GameEvilCastleService.ModeRage || battleMode == GameEvilCastleService.ModeEnvy)
		{
			new GameEvilCastleService(_db).OnTowerBattleEnd(ecUid, battleEnterRequest, battleEndRequest, battleEndResponse);
		}
		return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)battleEndResponse), 14);
	}

	[HttpPut]
	public GameActionResult BattleVerifyState([FromBody] string data)
	{
		BattleVerifyStateRequest battleVerifyStateRequest = ProtoUtil.Deserialize<BattleVerifyStateRequest>(data);
		BattleVerifyStateResponse battleVerifyStateResponse = new BattleVerifyStateResponse();
		battleVerifyStateResponse.State = 3;
		battleVerifyStateResponse.TeamType = Define_TeamType.TtBlue;
		return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)battleVerifyStateResponse), 14);
	}

	[HttpPut]
	public GameActionResult FieldMonsterEvent([FromBody] string data)
	{
		FieldMonsterEventRequest fieldMonsterEventRequest = ProtoUtil.Deserialize<FieldMonsterEventRequest>(data);
		_logger.LogWarning("场景怪物事件 {}", fieldMonsterEventRequest);
		FieldMonsterEventResponse fieldMonsterEventResponse = new FieldMonsterEventResponse();
		fieldMonsterEventResponse.MonsterInfo = new MonsterDBInfo
		{
			MonsterId = fieldMonsterEventRequest.MonsterId,
			RespawnTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
			GroupId = 3,
			ActiveFlag = true
		};
		// Recompensa real del monstruo de campo (FieldMonsterTable del mapa actual).
		long fmUid = long.Parse(User.FindFirst("user").Value);
		int fmPack = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == fmUid)?.LastPlayPackId ?? 0;
		try
		{
			var fm = fmPack == 0 ? null : Bd2.Server.Common.DB.DesignDbHelper.LoadFromPack(fmPack, "FieldMonsterTable", Bd2.Server.Common.Proto.Design.pack.FieldMonsterTable.Parser).FirstOrDefault(x => x.Id == fieldMonsterEventRequest.MonsterId);
			if (fm != null && fm.RewardType != 0 && fm.RewardCount > 0)
			{
				RewardDBInfoBundle fmBundle = new RewardDBInfoBundle();
				TableReward.Give(_db, fmUid, fm.RewardType, fm.RewardId, fm.RewardCount, fmBundle);
				fieldMonsterEventResponse.ItemInfo.AddRange(fmBundle.ItemInfo);
			}
		}
		catch (Exception)
		{
		}
		return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)fieldMonsterEventResponse), 14);
	}

	[HttpPut]
	public GameActionResult FieldObjectReward([FromBody] string data)
	{
		FieldObjectRewardRequest fieldObjectRewardRequest = ProtoUtil.Deserialize<FieldObjectRewardRequest>(data);
		long uid = long.Parse(User.FindFirst("user").Value);
		FieldObjectStateDao fieldObjectStateDao = _db.Queryable<FieldObjectStateDao>().First((Expression<Func<FieldObjectStateDao, bool>>)((FieldObjectStateDao x) => x.Uid == uid && x.PackId == fieldObjectRewardRequest.PackId && x.GroupId == fieldObjectRewardRequest.FieldObjectGroupId && x.ObjectId == fieldObjectRewardRequest.FieldObjectId));
		if (fieldObjectStateDao == null)
		{
			fieldObjectStateDao = new FieldObjectStateDao
			{
				Uid = uid,
				PackId = fieldObjectRewardRequest.PackId,
				GroupId = fieldObjectRewardRequest.FieldObjectGroupId,
				ObjectId = fieldObjectRewardRequest.FieldObjectId
			};
		}
		if (fieldObjectStateDao.IsRewardObtained == 1)
		{
			_logger.LogWarning("FieldObjectReward: already obtained uid={Uid} pack={Pack} group={Group} object={Object}", uid, fieldObjectRewardRequest.PackId, fieldObjectRewardRequest.FieldObjectGroupId, fieldObjectRewardRequest.FieldObjectId);
			return ResultUtil.CreateResult(new FieldObjectRewardResponse());
		}
		FieldObjectRewardResponse fieldObjectRewardResponse = new FieldObjectRewardResponse();
		fieldObjectRewardResponse.MonsterInfo = new MonsterDBInfo
		{
			ActiveFlag = true
		};
		RewardDBInfoBundle rewardDBInfoBundle = new RewardDBInfoBundle();
		// Cofre de campo: su grupo (FieldRewardObjectGroupTable) apunta a un grupo de RewardGroupTable.
		Dictionary<int, long> chest = PackRaw.Row(fieldObjectRewardRequest.PackId, "FieldRewardObjectGroupTable", fieldObjectRewardRequest.FieldObjectGroupId);
		if (chest == null)
		{
			// El cliente puede mandar el grupo vacío: se saca del propio objeto (FieldRewardObjectTable, campo 3).
			Dictionary<int, long> obj = PackRaw.Row(fieldObjectRewardRequest.PackId, "FieldRewardObjectTable", fieldObjectRewardRequest.FieldObjectId);
			int objGroup = (int)PackRaw.Get(obj, 3);
			if (objGroup > 0) chest = PackRaw.Row(fieldObjectRewardRequest.PackId, "FieldRewardObjectGroupTable", objGroup);
		}
		int rewardGroupId = (int)PackRaw.Get(chest, 10);
		TableReward.Group(_db, uid, rewardGroupId, rewardDBInfoBundle);
		if (chest != null)
		{
			// Solo se marca como abierto si el cofre existe: si no, no se "gasta" sin dar nada.
			fieldObjectStateDao.IsRewardObtained = 1;
			_db.Storageable<FieldObjectStateDao>(fieldObjectStateDao).WhereColumns((Expression<Func<FieldObjectStateDao, object>>)((FieldObjectStateDao x) => new { x.Uid, x.PackId, x.GroupId, x.ObjectId })).ExecuteCommand();
		}
		_logger.LogInformation("FieldObjectReward: uid={Uid} pack={Pack} group={Group} object={Object} chestFound={Found} rewardGroup={RewardGroup} items={Items}", uid, fieldObjectRewardRequest.PackId, fieldObjectRewardRequest.FieldObjectGroupId, fieldObjectRewardRequest.FieldObjectId, chest != null, rewardGroupId, rewardDBInfoBundle.ViewItemInfo.Count);
		fieldObjectRewardResponse.RewardInfoBundle = rewardDBInfoBundle;
		return ResultUtil.CreateResult(fieldObjectRewardResponse);
	}
}
