using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using AutoMapper;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameHuntInfoService : IGameHuntInfoService, IBatchEndpointService
{
	private readonly ILogger<GameHuntInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameHuntInfoService(ILogger<GameHuntInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult DispatchInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		DispatchInfoResponse dispatchInfoResponse = new DispatchInfoResponse();
		List<DispatchInfoDao> list = _db.Queryable<DispatchInfoDao>().Where((Expression<Func<DispatchInfoDao, bool>>)((DispatchInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (DispatchInfoDao item in list)
		{
			dispatchInfoResponse.DispatchInfo.Add(new DispatchDBInfo
			{
				Id = item.DispatchId,
				EndTime = item.StartTime
			});
		}
		return ResultUtil.CreateResult(dispatchInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntDeckInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		MonsterHuntDeckInfoResponse monsterHuntDeckInfoResponse = new MonsterHuntDeckInfoResponse();
		List<MonsterHuntDeckInfoDao> source = _db.Queryable<MonsterHuntDeckInfoDao>().Where((Expression<Func<MonsterHuntDeckInfoDao, bool>>)((MonsterHuntDeckInfoDao x) => x.Uid == uidLong)).ToList();
		IEnumerable<IGrouping<int, MonsterHuntDeckInfoDao>> enumerable = from x in source
			group x by x.Slot;
		foreach (IGrouping<int, MonsterHuntDeckInfoDao> item in enumerable)
		{
			MonsterHuntDeckDBInfo monsterHuntDeckDBInfo = new MonsterHuntDeckDBInfo
			{
				Team = item.Key
			};
			foreach (MonsterHuntDeckInfoDao item2 in item.OrderBy((MonsterHuntDeckInfoDao x) => x.CharInvenIndex))
			{
				monsterHuntDeckDBInfo.DeckInfo.Add(new DeckDBInfo
				{
					CharInvenIndex = item2.CharInvenIndex,
					Sequence = item.ToList().IndexOf(item2)
				});
			}
			monsterHuntDeckInfoResponse.MonsterHuntDeckInfo.Add(monsterHuntDeckDBInfo);
		}
		return ResultUtil.CreateResult(monsterHuntDeckInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult HuntDispatchInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		HuntDispatchInfoResponse huntDispatchInfoResponse = new HuntDispatchInfoResponse();
		List<HuntDispatchInfoDao> list = _db.Queryable<HuntDispatchInfoDao>().Where((Expression<Func<HuntDispatchInfoDao, bool>>)((HuntDispatchInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (HuntDispatchInfoDao item in list)
		{
			huntDispatchInfoResponse.HuntDispatchInfo.Add(new HuntDispatchDBInfo
			{
				HuntDispatchId = item.DispatchId,
				StartTime = item.StartTime
			});
		}
		return ResultUtil.CreateResult(huntDispatchInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntScheduleInfo(string data, string uid)
	{
		MonsterHuntScheduleInfoResponse monsterHuntScheduleInfoResponse = new MonsterHuntScheduleInfoResponse();
		MonsterHuntScheduleConfigDao monsterHuntScheduleConfigDao = _db.Queryable<MonsterHuntScheduleConfigDao>().First();
		if (monsterHuntScheduleConfigDao != null)
		{
			monsterHuntScheduleInfoResponse.StartRegularSeason = monsterHuntScheduleConfigDao.StartRegularSeason;
			monsterHuntScheduleInfoResponse.MonsterHuntScheduleInfo.Add(new MonsterHuntScheduleInfo
			{
				SeasonInfo = new SeasonInfo
				{
					Season = monsterHuntScheduleConfigDao.Season,
					StartTime = monsterHuntScheduleConfigDao.SeasonStartTime,
					EndTime = monsterHuntScheduleConfigDao.SeasonEndTime
				},
				MonsterHuntId = monsterHuntScheduleConfigDao.MonsterHuntId,
				InfoOpenDay = monsterHuntScheduleConfigDao.InfoOpenDay,
				CalculateEndDate = monsterHuntScheduleConfigDao.CalculateEndDate
			});
		}
		List<MonsterHuntScheduleHistoryDao> list = _db.Queryable<MonsterHuntScheduleHistoryDao>().ToList();
		foreach (MonsterHuntScheduleHistoryDao item in list)
		{
			monsterHuntScheduleInfoResponse.SeasonHistory.Add(new MonsterHuntScheduleHistory
			{
				Season = item.Season,
				MonsterHuntId = item.MonsterHuntId
			});
		}
		return ResultUtil.CreateResult(monsterHuntScheduleInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult MonsterHuntUserInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		MonsterHuntUserInfoResponse monsterHuntUserInfoResponse = new MonsterHuntUserInfoResponse();
		MonsterHuntUserInfoDao monsterHuntUserInfoDao = _db.Queryable<MonsterHuntUserInfoDao>().First((Expression<Func<MonsterHuntUserInfoDao, bool>>)((MonsterHuntUserInfoDao x) => x.Uid == uidLong));
		MonsterHuntScheduleConfigDao monsterHuntScheduleConfigDao = _db.Queryable<MonsterHuntScheduleConfigDao>().First();
		if (monsterHuntUserInfoDao != null || monsterHuntScheduleConfigDao != null)
		{
			monsterHuntUserInfoResponse.MonsterHuntUserInfo = new MonsterHuntUserDBInfo
			{
				Season = (monsterHuntUserInfoDao?.Season ?? monsterHuntScheduleConfigDao.Season),
				MonsterHuntId = (monsterHuntScheduleConfigDao?.MonsterHuntId ?? 0),
				Level = Math.Max(1, monsterHuntUserInfoDao?.Rank ?? 1),
				StartHp = 0L,
				HighestFirstTurnDamage = 0,
				HighestHp = (monsterHuntUserInfoDao?.MaxScore ?? 0),
				HighestHpDate = 0L,
				CurrentLevelHighestDamage = (monsterHuntUserInfoDao?.Score ?? 0),
				DailyHighestDamage = 0L,
				SeasonReward = false
			};
			monsterHuntUserInfoResponse.Rank = Math.Max(1, monsterHuntUserInfoDao?.Rank ?? 1);
		}
		return ResultUtil.CreateResult(monsterHuntUserInfoResponse);
	}
}
