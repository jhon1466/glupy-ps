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
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameEventInfoService : IGameEventInfoService, IBatchEndpointService
{
	private readonly ILogger<GameEventInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameEventInfoService(ILogger<GameEventInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult CommunityRewardInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		CommunityRewardInfoResponse communityRewardInfoResponse = new CommunityRewardInfoResponse();
		List<CommunityRewardInfoDao> list = _db.Queryable<CommunityRewardInfoDao>().Where((Expression<Func<CommunityRewardInfoDao, bool>>)((CommunityRewardInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (CommunityRewardInfoDao item in list)
		{
			communityRewardInfoResponse.CommunityRewardInfo.Add(new CommunityRewardDBInfo
			{
				Type = item.Type,
				SubType = item.SubType
			});
		}
		return ResultUtil.CreateResult(communityRewardInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult EventHubInfo(string data, string uid)
	{
		EventHubInfoResponse eventHubInfoResponse = new EventHubInfoResponse();
		List<EventHubConfigDao> list = _db.Queryable<EventHubConfigDao>().ToList();
		List<EventHubSettingConfigDao> source = _db.Queryable<EventHubSettingConfigDao>().ToList();
		foreach (EventHubConfigDao hub in list)
		{
			EventHubDBInfo eventHubDBInfo = new EventHubDBInfo
			{
				Uid = hub.Uid,
				HubId = hub.HubId,
				StartTime = hub.StartTime,
				PlayEndTime = hub.PlayEndTime,
				EndTime = hub.EndTime
			};
			List<EventHubSettingConfigDao> list2 = source.Where((EventHubSettingConfigDao s) => s.HubUid == hub.Uid).ToList();
			foreach (EventHubSettingConfigDao item in list2)
			{
				EventHubSettingDBInfo eventHubSettingDBInfo = new EventHubSettingDBInfo
				{
					Slot = item.Slot,
					HubContentType = item.HubContentType
				};
				if (!string.IsNullOrEmpty(item.EventUids))
				{
					List<int> list3 = JsonConvert.DeserializeObject<List<int>>(item.EventUids);
					if (list3 != null)
					{
						eventHubSettingDBInfo.EventUid.Add((IEnumerable<int>)list3);
					}
				}
				eventHubDBInfo.SettingInfo.Add(eventHubSettingDBInfo);
			}
			eventHubInfoResponse.EventHubInfo.Add(eventHubDBInfo);
		}
		return ResultUtil.CreateResult(eventHubInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult EventExchangeInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		EventExchangeInfoResponse eventExchangeInfoResponse = new EventExchangeInfoResponse();
		List<EventExchangeInfoDao> list = _db.Queryable<EventExchangeInfoDao>().Where((Expression<Func<EventExchangeInfoDao, bool>>)((EventExchangeInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (EventExchangeInfoDao item in list)
		{
			eventExchangeInfoResponse.EventExchangeInfo.Add(new EventExchangeDBInfo
			{
				EventUid = item.EventUid,
				GroupId = item.GroupId,
				Page = item.Page,
				KeyCount = item.KeyCount
			});
		}
		return ResultUtil.CreateResult(eventExchangeInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult EventScheduleInfo(string data, string uid)
	{
		EventScheduleInfoResponse eventScheduleInfoResponse = new EventScheduleInfoResponse();
		List<EventScheduleConfigDao> list = _db.Queryable<EventScheduleConfigDao>().ToList();
		foreach (EventScheduleConfigDao item in list)
		{
			eventScheduleInfoResponse.EventScheduleInfo.Add(new EventScheduleDBInfo
			{
				Id = item.Id,
				EventType = (Define_EventType)item.EventType,
				EventId = item.EventId,
				EventSubId = item.EventSubId,
				StartDate = item.StartDate,
				EndDate = item.EndDate
			});
		}
		return ResultUtil.CreateResult(eventScheduleInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult ScheduleInfo(string data, string uid)
	{
		ScheduleInfoResponse scheduleInfoResponse = new ScheduleInfoResponse
		{
			ScheduleCalculateMileSeconds = 32400000
		};
		foreach (ScheduleDBInfo item in from scheduleInfoDao in _db.Queryable<ScheduleInfoDao>().ToList()
			select new ScheduleDBInfo
			{
				ContentId = scheduleInfoDao.Id,
				CurrentSeason = new SeasonInfo
				{
					Season = scheduleInfoDao.CurrentSeason,
					StartTime = scheduleInfoDao.CurrentStartTime,
					EndTime = scheduleInfoDao.CurrentEndTime
				},
				NextSeason = new SeasonInfo
				{
					Season = scheduleInfoDao.NextSeason,
					StartTime = scheduleInfoDao.NextStartTime,
					EndTime = scheduleInfoDao.NextEndTime
				}
			})
		{
			scheduleInfoResponse.ScheduleInfo.Add(item);
		}
		return ResultUtil.CreateResult(scheduleInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult EventMissionInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		EventMissionInfoResponse eventMissionInfoResponse = new EventMissionInfoResponse();
		List<EventMissionInfoDao> list = _db.Queryable<EventMissionInfoDao>().Where((Expression<Func<EventMissionInfoDao, bool>>)((EventMissionInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (EventMissionInfoDao item in list)
		{
			eventMissionInfoResponse.MissionInfo.Add(new EventMissionDBInfo
			{
				EventId = item.EventUid,
				GroupId = item.GroupId,
				Value = item.Value,
				IsComplete = (item.IsComplete == 1)
			});
		}
		return ResultUtil.CreateResult(eventMissionInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult MiniEventHubInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		MiniEventHubInfoResponse miniEventHubInfoResponse = new MiniEventHubInfoResponse();
		List<MiniEventHubInfoDao> list = _db.Queryable<MiniEventHubInfoDao>().Where((Expression<Func<MiniEventHubInfoDao, bool>>)((MiniEventHubInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (MiniEventHubInfoDao hubDao in list)
		{
			MiniEventHubDBInfo miniEventHubDBInfo = new MiniEventHubDBInfo
			{
				Uid = hubDao.HubUid,
				HubId = hubDao.HubId,
				StartTime = hubDao.StartTime,
				PlayEndTime = hubDao.PlayEndTime,
				EndTime = hubDao.EndTime
			};
			List<MiniEventHubSlotInfoDao> list2 = _db.Queryable<MiniEventHubSlotInfoDao>().Where((Expression<Func<MiniEventHubSlotInfoDao, bool>>)((MiniEventHubSlotInfoDao x) => x.HubIndex == hubDao.Index)).ToList();
			foreach (MiniEventHubSlotInfoDao item in list2)
			{
				miniEventHubDBInfo.SlotInfo.Add(new MiniEventHubSlotDBInfo
				{
					Id = item.Id,
					HubContentType = item.HubContentType,
					HubContentId = item.HubContentId,
					EventUid = item.EventUid,
					StartTime = item.StartTime,
					EndTime = item.EndTime
				});
			}
			miniEventHubInfoResponse.MiniEventHubInfo.Add(miniEventHubDBInfo);
		}
		return ResultUtil.CreateResult(miniEventHubInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult DailyStoryInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		DailyStoryInfoResponse dailyStoryInfoResponse = new DailyStoryInfoResponse();
		DailyStoryInfoDao dailyStoryInfoDao = _db.Queryable<DailyStoryInfoDao>().First((Expression<Func<DailyStoryInfoDao, bool>>)((DailyStoryInfoDao x) => x.Uid == uidLong));
		if (dailyStoryInfoDao != null && !string.IsNullOrEmpty(dailyStoryInfoDao.Info))
		{
			dailyStoryInfoResponse.Info.AddRange((IEnumerable<int>)JsonConvert.DeserializeObject<int[]>(dailyStoryInfoDao.Info));
		}
		return ResultUtil.CreateResult(dailyStoryInfoResponse);
	}
}
