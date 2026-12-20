using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices.Game;
using Google.Protobuf;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace Bd2.Server.Controllers.Game;

[ApiController]
[Authorize]
[Route("Game/[Action]")]
public class WorldController : ControllerBase
{
	private static readonly ConcurrentDictionary<string, long> PausedAt = new ConcurrentDictionary<string, long>();

	private readonly ILogger<WorldController> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IGameUserService _gameUserService;

	public WorldController(ILogger<WorldController> logger, ISqlSugarClient db, IGameUserService gameUserService)
	{
		_logger = logger;
		_db = db;
		_gameUserService = gameUserService;
	}

	[HttpPut]
	public GameActionResult SaveTotalBattlePower([FromBody] string data)
	{
		SaveTotalBattlePowerRequest saveTotalBattlePowerRequest = ProtoUtil.Deserialize<SaveTotalBattlePowerRequest>(data);
		try
		{
			HttpContext.RequestServices.GetService<Bd2.Server.iServices.Game.IGameProfileService>()?.SaveTotalBattlePower(long.Parse(User.FindFirst("user").Value), saveTotalBattlePowerRequest.TotalBattlePower);
		}
		catch
		{
		}
		SaveTotalBattlePowerResponse data2 = new SaveTotalBattlePowerResponse
		{
			HighestTotalBattlePower = saveTotalBattlePowerRequest.TotalBattlePower
		};
		return ResultUtil.CreateResult(data2);
	}

	[HttpPut]
	public GameActionResult TodayQuestInfo([FromBody] string data)
	{
		long num = long.Parse(User.FindFirst("user").Value);
		TodayQuestInfoResponse todayQuestInfoResponse = new TodayQuestInfoResponse();
		DateTimeOffset utcNow = DateTimeOffset.UtcNow;
		DateTimeOffset dateTimeOffset = new DateTimeOffset(utcNow.Year, utcNow.Month, utcNow.Day, 23, 59, 59, TimeSpan.FromHours(8.0));
		long num2 = (long)(dateTimeOffset - utcNow).TotalSeconds;
		if (num2 < 0)
		{
			num2 = 0L;
		}
		todayQuestInfoResponse.TodayEndTime = num2;
		_logger.LogInformation("TodayQuestInfo: uid={Uid}, no daily-quest data configured", num);
		return ResultUtil.CreateResult(todayQuestInfoResponse);
	}

	[HttpPut]
	public GameActionResult HuntingGroundInfo([FromBody] string data)
	{
		int[] array = new int[5] { 201, 202, 203, 204, 205 };
		HuntingGroundDBInfo huntingGroundInfo = new HuntingGroundDBInfo
		{
			CurrentId = 1,
			HighestId = 3
		};
		HuntingGroundInfoResponse data2 = new HuntingGroundInfoResponse
		{
			HuntingGroundInfo = huntingGroundInfo
		};
		return ResultUtil.CreateResult(data2);
	}

	[HttpPut]
	public GameActionResult HuntingGroundInfoList([FromBody] string data)
	{
		HuntingGroundInfoListRequest huntingGroundInfoListRequest = ProtoUtil.Deserialize<HuntingGroundInfoListRequest>(data);
		_logger.LogInformation("HuntingGroundInfoList: packId count={Count}", huntingGroundInfoListRequest.PackId.Count);
		HuntingGroundInfoListResponse huntingGroundInfoListResponse = new HuntingGroundInfoListResponse();
		foreach (int item in huntingGroundInfoListRequest.PackId)
		{
			huntingGroundInfoListResponse.HuntingGroundInfo.Add(new HuntingGroundDBInfo
			{
				CurrentId = 1,
				HighestId = 3
			});
		}
		return ResultUtil.CreateResult(huntingGroundInfoListResponse);
	}

	[HttpPut]
	public async Task<GameActionResult> SaveUserPosition([FromBody] string data)
	{
		SaveUserPositionRequest position = ProtoUtil.Deserialize<SaveUserPositionRequest>(data);
		return await _gameUserService.SaveUserPosition(position, User.FindFirst("user").Value);
	}

	[HttpPut]
	public async Task<GameActionResult> ActiveMap([FromBody] string data)
	{
		ActiveMapRequest map = ProtoUtil.Deserialize<ActiveMapRequest>(data);
		return await _gameUserService.ActiveMap(map, User.FindFirst("user").Value);
	}

	[HttpPut]
	public GameActionResult WaypointUse([FromBody] string data)
	{
		WaypointUseRequest waypointUseRequest = ProtoUtil.Deserialize<WaypointUseRequest>(data);
		_logger.LogInformation("WaypointUse: {}", waypointUseRequest);
		return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)new WaypointUseResponse()), 10);
	}

	[HttpPut]
	public GameActionResult AchievementUpdate([FromBody] string data)
	{
		AchievementUpdateRequest achievementUpdateRequest = ProtoUtil.Deserialize<AchievementUpdateRequest>(data);
		_logger.LogInformation("AchievementUpdate: {}", achievementUpdateRequest);
		// Guarda el progreso del logro (antes solo se registraba y se perdía).
		long uid = long.Parse(User.FindFirst("user").Value);
		int groupId = achievementUpdateRequest.GroupId;
		if (groupId > 0 && achievementUpdateRequest.AddValue > 0)
		{
			AchievementInfoDao row = _db.Queryable<AchievementInfoDao>().First(x => x.Uid == uid && x.GroupId == groupId);
			if (row == null)
				_db.Insertable(new AchievementInfoDao { Uid = uid, GroupId = groupId, Value = achievementUpdateRequest.AddValue, MaxClearId = 0 }).ExecuteCommand();
			else
			{
				row.Value += achievementUpdateRequest.AddValue;
				_db.Updateable(row).UpdateColumns(x => new { x.Value }).ExecuteCommand();
			}
		}
		return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)new AchievementUpdateResponse()), 11);
	}

	[HttpPut]
	public async Task<GameActionResult> WaypointSave([FromBody] string data)
	{
		WaypointSaveRequest req = ProtoUtil.Deserialize<WaypointSaveRequest>(data);
		return await _gameUserService.WaypointSave(req, User.FindFirst("user").Value);
	}

	[HttpPut]
	public GameActionResult FieldObjectPositionUpdate([FromBody] string data)
	{
		FieldObjectPositionUpdateRequest fieldObjectPositionUpdateRequest = ProtoUtil.Deserialize<FieldObjectPositionUpdateRequest>(data);
		long uid = long.Parse(User.FindFirst("user").Value);
		FieldObjectPositionDBInfo position = fieldObjectPositionUpdateRequest.Position;
		if (position != null)
		{
			FieldObjectStateDao fieldObjectStateDao = new FieldObjectStateDao
			{
				Uid = uid,
				PackId = fieldObjectPositionUpdateRequest.PackId,
				GroupId = fieldObjectPositionUpdateRequest.GroupId,
				ObjectId = fieldObjectPositionUpdateRequest.ObjectId,
				MapId = position.MapId,
				X = position.X,
				Y = position.Y,
				Z = position.Z
			};
			_db.Storageable<FieldObjectStateDao>(fieldObjectStateDao).WhereColumns((Expression<Func<FieldObjectStateDao, object>>)((FieldObjectStateDao x) => new { x.Uid, x.PackId, x.GroupId, x.ObjectId })).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new FieldObjectPositionUpdateResponse());
	}

	[HttpPut]
	public async Task<GameActionResult> MonsterInfo([FromBody] string data)
	{
		MonsterInfoRequest req = ProtoUtil.Deserialize<MonsterInfoRequest>(data);
		return await _gameUserService.MonsterInfo(req, User.FindFirst("user").Value);
	}

	[HttpPut]
	public async Task<GameActionResult> FieldMonsterRegen([FromBody] string data)
	{
		FieldMonsterRegenRequest request = ProtoUtil.Deserialize<FieldMonsterRegenRequest>(data);
		long uid = long.Parse(User.FindFirst("user").Value);
		UserInfoDao userInfoDao = await _db.Queryable<UserInfoDao>().FirstAsync((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == uid));
		FieldMonsterRegenResponse fieldMonsterRegenResponse = new FieldMonsterRegenResponse();
		if (userInfoDao != null && userInfoDao.LastPlayPackId > 0 && userInfoDao.LastPlayPackId < 1010)
		{
			MonsterDBInfo monsterDBInfo = BattleDeckManager.GetMonsterInfoListByPackId(userInfoDao.LastPlayPackId).FirstOrDefault((MonsterDBInfo x) => x.MonsterId == request.MonsterId);
			if (monsterDBInfo != null)
			{
				monsterDBInfo.ActiveFlag = true;
				monsterDBInfo.RespawnTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
				monsterDBInfo.LifeEndTime = monsterDBInfo.RespawnTime;
				fieldMonsterRegenResponse.MonsterInfo = monsterDBInfo;
			}
		}
		return ResultUtil.CreateResult(fieldMonsterRegenResponse);
	}

	[HttpPut]
	public async Task<GameActionResult> TimePause([FromBody] string data)
	{
		TimePauseRequest timePauseRequest = ProtoUtil.Deserialize<TimePauseRequest>(data);
		string value = User.FindFirst("user").Value;
		long num = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		int num2 = 0;
		if (!PausedAt.TryAdd(value, num) && PausedAt.TryRemove(value, out var value2))
		{
			num2 = (int)Math.Max(0L, num - value2);
		}
		_logger.LogInformation("TimePause: actionType={ActionType}, addSeconds={AddSeconds}", timePauseRequest.ActionType, num2);
		return await Task.FromResult(ResultUtil.CreateResult(new TimePauseResponse
		{
			AddSeconds = num2
		}));
	}

	[HttpPut]
	public async Task<GameActionResult> HuntDispatch([FromBody] string data)
	{
		HuntDispatchRequest req = ProtoUtil.Deserialize<HuntDispatchRequest>(data);
		return await _gameUserService.HuntDispatch(req, User.FindFirst("user").Value);
	}

	[HttpPut]
	public GameActionResult ServerNowTime([FromBody] string data)
	{
		ServerNowTimeResponse data2 = new ServerNowTimeResponse
		{
			ServerTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
		};
		return ResultUtil.CreateResult(data2);
	}
}
