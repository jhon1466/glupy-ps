using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using AutoMapper;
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

public class GameWorldInfoService : IGameWorldInfoService, IBatchEndpointService
{
	private readonly ILogger<GameWorldInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameWorldInfoService(ILogger<GameWorldInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult PackInfo(string data, string uid)
	{
		List<QuestInfoDao> source = _db.Queryable<QuestInfoDao>().Where((Expression<Func<QuestInfoDao, bool>>)((QuestInfoDao x) => x.Uid == long.Parse(uid))).ToList();
		PackInfoResponse packInfoResponse = new PackInfoResponse();
		foreach (IGrouping<int, QuestInfoDao> item in from x in source
			group x by x.PackId)
		{
			if (item.Count() > 1)
			{
				_logger.LogWarning("PackInfo: duplicate PackId={PackId} for uid={Uid}, rows={Rows}; using the latest row", item.Key, uid, item.Count());
			}
			QuestInfoDao questInfoDao = item.OrderByDescending((QuestInfoDao x) => x.Index).First();
			int count = JsonConvert.DeserializeObject<List<int>>(questInfoDao.QuestClear).Count;
			packInfoResponse.PackInfo.Add(new PackDBInfo
			{
				Id = questInfoDao.PackId,
				ClearQuestCount = count,
				IsPackComplete = (questInfoDao.IsPackComplete == 1)
			});
		}
		if (((IEnumerable<PackDBInfo>)packInfoResponse.PackInfo).Where((PackDBInfo x) => x.Id == 3).ToList().Count != 0)
		{
			int[] array = new int[6] { 3001, 3002, 3003, 3004, 3005, 3006 };
			int[] array2 = array;
			foreach (int id in array2)
			{
				if (((IEnumerable<PackDBInfo>)packInfoResponse.PackInfo).All((PackDBInfo x) => x.Id != id))
				{
					packInfoResponse.PackInfo.Add(new PackDBInfo
					{
						Id = id
					});
				}
			}
		}
		return ResultUtil.CreateResult(packInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult FieldTrapInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		FieldTrapInfoResponse fieldTrapInfoResponse = new FieldTrapInfoResponse();
		List<FieldTrapInfoDao> list = _db.Queryable<FieldTrapInfoDao>().Where((Expression<Func<FieldTrapInfoDao, bool>>)((FieldTrapInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (FieldTrapInfoDao item in list)
		{
			fieldTrapInfoResponse.FieldTrapDbInfo.Add(new FieldTrapDBInfo
			{
				PackId = item.PackId,
				MapId = item.MapId,
				TrapId = item.TrapId,
				State = item.State
			});
		}
		return ResultUtil.CreateResult(fieldTrapInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult WaypointInfo(string data, string uid)
	{
		FieldTrapInfoRequest fieldTrapInfoRequest = ProtoUtil.Deserialize<FieldTrapInfoRequest>(data);
		WayPointInfoDao wayPointInfoDao = _db.Queryable<WayPointInfoDao>().First((Expression<Func<WayPointInfoDao, bool>>)((WayPointInfoDao it) => it.Uid == long.Parse(uid) && it.PackId == fieldTrapInfoRequest.PackId));
		WaypointInfoResponse waypointInfoResponse = new WaypointInfoResponse();
		if (wayPointInfoDao != null)
		{
			waypointInfoResponse.WaypointId.AddRange((IEnumerable<int>)JsonConvert.DeserializeObject<int[]>(wayPointInfoDao.PointId));
		}
		return ResultUtil.CreateResult(waypointInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult SkyWayScheduleInfo(string data, string uid)
	{
		SkyWayScheduleInfoResponse skyWayScheduleInfoResponse = new SkyWayScheduleInfoResponse();
		List<SkyWayScheduleConfigDao> list = _db.Queryable<SkyWayScheduleConfigDao>().ToList();
		foreach (SkyWayScheduleConfigDao item in list)
		{
			SkyWayScheduleDBInfo skyWayScheduleDBInfo = new SkyWayScheduleDBInfo
			{
				GroupId = item.GroupId,
				BonusRate = item.BonusRate
			};
			if (!string.IsNullOrEmpty(item.Day))
			{
				List<int> list2 = JsonConvert.DeserializeObject<List<int>>(item.Day);
				if (list2 != null)
				{
					skyWayScheduleDBInfo.Day.Add((IEnumerable<int>)list2);
				}
			}
			skyWayScheduleInfoResponse.ScheduleInfo.Add(skyWayScheduleDBInfo);
		}
		return ResultUtil.CreateResult(skyWayScheduleInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult FieldObjectInfo(string data, string uid)
	{
		FieldObjectInfoRequest request = ProtoUtil.Deserialize<FieldObjectInfoRequest>(data);
		long uidLong = long.Parse(uid);
		FieldObjectInfoResponse fieldObjectInfoResponse = new FieldObjectInfoResponse();
		List<FieldObjectStateDao> list = _db.Queryable<FieldObjectStateDao>().Where((Expression<Func<FieldObjectStateDao, bool>>)((FieldObjectStateDao x) => x.Uid == uidLong && x.PackId == request.PackId)).ToList();
		foreach (FieldObjectStateDao item in list)
		{
			if (item.IsRewardObtained == 1 && !FieldBuffs.IsReusable(item.PackId, item.GroupId, item.ObjectId))
			{
				fieldObjectInfoResponse.FieldRewardObtainInfo.Add(new FieldObjectDBInfo
				{
					Id = item.ObjectId
				});
			}
			if (item.MapId != 0)
			{
				fieldObjectInfoResponse.FieldActionObjectInfo.Add(new FieldObjectDBInfo
				{
					Id = item.ObjectId,
					Position = new FieldObjectPositionDBInfo
					{
						MapId = item.MapId,
						X = (float)item.X,
						Y = (float)item.Y,
						Z = (float)item.Z
					}
				});
			}
		}
		_logger.LogInformation("FieldObjectInfo: packId={PackId}, states={Count}, uid={Uid}", request.PackId, list.Count, uid);
		return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)fieldObjectInfoResponse), 28);
	}

	[BatchEndpoint(null)]
	public GameActionResult SkyWayInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		SkyWayInfoResponse skyWayInfoResponse = new SkyWayInfoResponse();
		List<SkyWayInfoDao> list = _db.Queryable<SkyWayInfoDao>().Where((Expression<Func<SkyWayInfoDao, bool>>)((SkyWayInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (SkyWayInfoDao item in list)
		{
			skyWayInfoResponse.SkyWayInfo.Add(new SkyWayDBInfo
			{
				IsAuto = (item.IsAuto == 1),
				GroupId = item.GroupId,
				CurrentId = item.CurrentId,
				MaxClearLevel = item.MaxClearLevel
			});
		}
		return ResultUtil.CreateResult(skyWayInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult PackInGameInfo(string data, string uid)
	{
		PackInGameInfoRequest packInGameInfoRequest = ProtoUtil.Deserialize<PackInGameInfoRequest>(data);
		PackInGameInfoResponse packInGameInfoResponse = new PackInGameInfoResponse();
		PositionInfoDao positionInfoDao = _db.Queryable<PositionInfoDao>().First((Expression<Func<PositionInfoDao, bool>>)((PositionInfoDao x) => x.Uid == long.Parse(uid) && x.PackId == packInGameInfoRequest.PackId));
		packInGameInfoResponse.Position = ((positionInfoDao == null) ? "{}" : positionInfoDao.Position);
		foreach (MapActiveInfoDao item in _db.Queryable<MapActiveInfoDao>().Where((Expression<Func<MapActiveInfoDao, bool>>)((MapActiveInfoDao x) => x.Uid == long.Parse(uid) && x.PackId == packInGameInfoRequest.PackId)).ToList())
		{
			MapActiveInfo mapActiveInfo = new MapActiveInfo
			{
				MapId = item.MapId
			};
			mapActiveInfo.ActiveInfo.AddRange((IEnumerable<string>)JsonConvert.DeserializeObject<string[]>(item.Active));
			packInGameInfoResponse.MapActiveInfo.Add(mapActiveInfo);
		}
		packInGameInfoResponse.HuntingGroundInfo = new HuntingGroundDBInfo();
		QuestInfoDao questInfoDao = _db.Queryable<QuestInfoDao>().First((Expression<Func<QuestInfoDao, bool>>)((QuestInfoDao x) => x.PackId == packInGameInfoRequest.PackId && x.Uid == long.Parse(uid)));
		if (questInfoDao == null)
		{
			packInGameInfoResponse.QuestInfo.Add(new QuestDBInfo
			{
				Id = 1
			});
		}
		else
		{
			packInGameInfoResponse.ClearQuestIds.AddRange((IEnumerable<int>)JsonConvert.DeserializeObject<int[]>(questInfoDao.QuestClear));
			if (questInfoDao.QuestId != 0)
			{
				packInGameInfoResponse.QuestInfo.Add(new QuestDBInfo
				{
					Id = questInfoDao.QuestId
				});
			}
		}
		_logger.LogInformation("PackInGameInfo: uid={Uid}, packId={PackId}, activeQuestIds=[{QuestIds}], clearQuestIds=[{ClearQuestIds}]", uid, packInGameInfoRequest.PackId, string.Join(",", ((IEnumerable<QuestDBInfo>)packInGameInfoResponse.QuestInfo).Select((QuestDBInfo x) => x.Id)), string.Join(",", (IEnumerable<int>)packInGameInfoResponse.ClearQuestIds));
		_db.Updateable<UserInfoDao>().SetColumns((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.LastPlayPackId == packInGameInfoRequest.PackId)).Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao it) => it.OwnerIndex == long.Parse(uid)))
			.ExecuteCommand();
		if (packInGameInfoRequest.PackId < 1010)
		{
			List<MonsterDBInfo> monsterInfoListByPackId = BattleDeckManager.GetMonsterInfoListByPackId(packInGameInfoRequest.PackId);
			packInGameInfoResponse.MonsterInfo.AddRange((IEnumerable<MonsterDBInfo>)monsterInfoListByPackId);
		}
		packInGameInfoResponse.ReputationInfo.Add(new ReputationDBInfo
		{
			GroupId = 1,
			State = 1,
			ElapsedSeconds = 10086
		});
		return ResultUtil.CreateResult(packInGameInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult SaveFieldCharControlDeckType(string data, string uid)
	{
		SaveFieldCharControlDeckTypeRequest saveFieldCharControlDeckTypeRequest = ProtoUtil.Deserialize<SaveFieldCharControlDeckTypeRequest>(data);
		_logger.LogInformation("SaveFieldCharControlDeckType: Seq={}, Type={}", saveFieldCharControlDeckTypeRequest.Seq, saveFieldCharControlDeckTypeRequest.FieldCharControlDeckType);
		return ResultUtil.CreateResult(new SaveFieldCharControlDeckTypeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FieldDeckInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		FieldDeckInfoResponse fieldDeckInfoResponse = new FieldDeckInfoResponse();
		List<FieldDeckInfoDao> list = _db.Queryable<FieldDeckInfoDao>().Where((Expression<Func<FieldDeckInfoDao, bool>>)((FieldDeckInfoDao x) => x.Uid == uidLong)).ToList();
		if (list.Count > 0)
		{
			fieldDeckInfoResponse.FieldDeckInfo.AddRange((IEnumerable<FieldDeckDBInfo>)((IMapperBase)_mapper).Map<List<FieldDeckDBInfo>>((object)list));
		}
		else
		{
			CharInfoDao charInfoDao = _db.Queryable<CharInfoDao>().First((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.Uid == uidLong));
			if (charInfoDao != null)
			{
				fieldDeckInfoResponse.FieldDeckInfo.Add(new FieldDeckDBInfo
				{
					Sequence = 1,
					CharInvenIndex = charInfoDao.InvenIndex,
					CostumeInvenIndex = charInfoDao.UseCostume
				});
			}
			else
			{
				charInfoDao = _db.Queryable<CharInfoDao>().First();
				fieldDeckInfoResponse.FieldDeckInfo.Add(new FieldDeckDBInfo
				{
					Sequence = 1,
					CharInvenIndex = charInfoDao.InvenIndex,
					CostumeInvenIndex = charInfoDao.UseCostume
				});
			}
		}
		return ResultUtil.CreateResult(fieldDeckInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult FieldEventSpawnInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		FieldEventSpawnInfoResponse fieldEventSpawnInfoResponse = new FieldEventSpawnInfoResponse();
		FieldEventSpawnInfoDao fieldEventSpawnInfoDao = _db.Queryable<FieldEventSpawnInfoDao>().First((Expression<Func<FieldEventSpawnInfoDao, bool>>)((FieldEventSpawnInfoDao x) => x.Uid == uidLong));
		if (fieldEventSpawnInfoDao != null)
		{
			fieldEventSpawnInfoResponse.CurrentProgress = new FieldEventSpawnProgressInfo
			{
				StartTime = fieldEventSpawnInfoDao.StartTime,
				EventScheduleId = fieldEventSpawnInfoDao.EventScheduleId,
				SpawnEventId = fieldEventSpawnInfoDao.SpawnEventId,
				GroupId = fieldEventSpawnInfoDao.GroupId
			};
			if (!string.IsNullOrEmpty(fieldEventSpawnInfoDao.CaughtInfo))
			{
				List<FieldEventSpawnCaughtInfo> list = JsonConvert.DeserializeObject<List<FieldEventSpawnCaughtInfo>>(fieldEventSpawnInfoDao.CaughtInfo);
				if (list != null)
				{
					fieldEventSpawnInfoResponse.CurrentProgress.CaughtInfo.AddRange((IEnumerable<FieldEventSpawnCaughtInfo>)list);
				}
			}
			fieldEventSpawnInfoResponse.DailyNormalCount = fieldEventSpawnInfoDao.DailyNormalCount;
			fieldEventSpawnInfoResponse.DailySpecialCount = fieldEventSpawnInfoDao.DailySpecialCount;
		}
		return ResultUtil.CreateResult(fieldEventSpawnInfoResponse);
	}
}
