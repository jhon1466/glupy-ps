using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using AutoMapper;
using Bd2.Server.Common.Managers;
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

public class GameEvilCastleInfoService : IGameEvilCastleInfoService, IBatchEndpointService
{
	private readonly ILogger<GameEvilCastleInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameEvilCastleInfoService(ILogger<GameEvilCastleInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	public GameActionResult EvilCastleRogueLikeAllUserScoreInfo(string data, string uid)
	{
		int num = _db.Queryable<EvilCastleRogueLikeInfoDao>().Sum<int>((Expression<Func<EvilCastleRogueLikeInfoDao, int>>)((EvilCastleRogueLikeInfoDao x) => x.Obsidian));
		return ResultUtil.CreateResult(new EvilCastleRogueLikeAllUserScoreInfoResponse
		{
			AllUserTotalScore = num
		});
	}

	public GameActionResult EvilCastleInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		EvilCastleInfoResponse evilCastleInfoResponse = new EvilCastleInfoResponse();
		List<EvilCastleInfoDao> list = _db.Queryable<EvilCastleInfoDao>().Where((Expression<Func<EvilCastleInfoDao, bool>>)((EvilCastleInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (EvilCastleInfoDao item in list)
		{
			evilCastleInfoResponse.EvilCastleInfo.Add(new EvilCastleDBInfo
			{
				Rank = item.Rank,
				StageIndex = item.StageIndex,
				Retry = item.Retry,
				Point = item.Point,
				SeasonHighestPoint = item.SeasonHighestPoint,
				IsRewarded = (item.IsRewarded == 1),
				StageClearTime = item.StageClearTime
			});
			evilCastleInfoResponse.Season = item.Season;
			evilCastleInfoResponse.RegularSeason = item.RegularSeason;
		}
		if (list.Count > 0)
		{
			EvilCastleInfoDao evilCastleInfoDao = list[0];
			evilCastleInfoResponse.EvilCastleTotalInfo = new EvilCastleTotalDBInfo
			{
				Rank = evilCastleInfoDao.TotalRank,
				Point = evilCastleInfoDao.TotalPoint,
				IsRewarded = (evilCastleInfoDao.TotalIsRewarded == 1)
			};
		}
		return ResultUtil.CreateResult(evilCastleInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleTowerInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		EvilCastleTowerInfoResponse evilCastleTowerInfoResponse = new EvilCastleTowerInfoResponse();
		List<EvilCastleTowerInfoDao> list = _db.Queryable<EvilCastleTowerInfoDao>().Where((Expression<Func<EvilCastleTowerInfoDao, bool>>)((EvilCastleTowerInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (EvilCastleTowerInfoDao item in list)
		{
			EvilCastleTowerDBInfo evilCastleTowerDBInfo = new EvilCastleTowerDBInfo
			{
				Id = item.TowerId,
				BattleMode = item.BattleMode
			};
			if (!string.IsNullOrEmpty(item.BattleChallengeIndex))
			{
				List<int> list2 = JsonConvert.DeserializeObject<List<int>>(item.BattleChallengeIndex);
				if (list2 != null)
				{
					evilCastleTowerDBInfo.BattleChallengeIndex.Add((IEnumerable<int>)list2);
				}
			}
			evilCastleTowerInfoResponse.Info.Add(evilCastleTowerDBInfo);
		}
		return ResultUtil.CreateResult(evilCastleTowerInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleEnter(string data, string uid)
	{
		EvilCastleEnterRequest evilCastleEnterRequest = ProtoUtil.Deserialize<EvilCastleEnterRequest>(data);
		long uidLong = long.Parse(uid);
		EvilCastleEnterResponse evilCastleEnterResponse = new EvilCastleEnterResponse();
		evilCastleEnterResponse.CharInfo.AddRange((IEnumerable<CharDBInfo>)((IMapperBase)_mapper).Map<List<CharDBInfo>>((object)_db.Queryable<CharInfoDao>().Where((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.Uid == uidLong)).ToList()));
		evilCastleEnterResponse.DeckInfo.AddRange((IEnumerable<DeckDBInfo>)((IMapperBase)_mapper).Map<List<DeckDBInfo>>((object)_db.Queryable<DeckInfoDao>().Where((Expression<Func<DeckInfoDao, bool>>)((DeckInfoDao x) => x.Uid == uidLong)).ToList()));
		if (evilCastleEnterRequest.PackId > 0 && evilCastleEnterRequest.PackId < 1010)
		{
			evilCastleEnterResponse.MonsterInfo.AddRange((IEnumerable<MonsterDBInfo>)BattleDeckManager.GetMonsterInfoListByPackId(evilCastleEnterRequest.PackId));
		}
		return ResultUtil.CreateResult(evilCastleEnterResponse);
	}

	public GameActionResult EvilCastleRogueLikeInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		EvilCastleRogueLikeInfoResponse evilCastleRogueLikeInfoResponse = new EvilCastleRogueLikeInfoResponse();
		EvilCastleRogueLikeInfoDao evilCastleRogueLikeInfoDao = _db.Queryable<EvilCastleRogueLikeInfoDao>().First((Expression<Func<EvilCastleRogueLikeInfoDao, bool>>)((EvilCastleRogueLikeInfoDao x) => x.Uid == uidLong));
		if (evilCastleRogueLikeInfoDao != null)
		{
			evilCastleRogueLikeInfoResponse.StateInfo = new EvilCastleRogueLikeStateInfo
			{
				Floor = evilCastleRogueLikeInfoDao.Floor,
				Room = evilCastleRogueLikeInfoDao.Room,
				State = evilCastleRogueLikeInfoDao.State
			};
			evilCastleRogueLikeInfoResponse.Level = evilCastleRogueLikeInfoDao.Level;
			evilCastleRogueLikeInfoResponse.ReRoll = evilCastleRogueLikeInfoDao.ReRoll;
			evilCastleRogueLikeInfoResponse.GroupId = evilCastleRogueLikeInfoDao.GroupId;
			evilCastleRogueLikeInfoResponse.Id = evilCastleRogueLikeInfoDao.RogueLikeId;
			evilCastleRogueLikeInfoResponse.BattleLevel = evilCastleRogueLikeInfoDao.BattleLevel;
			evilCastleRogueLikeInfoResponse.MaxTryLevel = evilCastleRogueLikeInfoDao.MaxTryLevel;
			evilCastleRogueLikeInfoResponse.Obsidian = evilCastleRogueLikeInfoDao.Obsidian;
			evilCastleRogueLikeInfoResponse.RogueLikeGold = evilCastleRogueLikeInfoDao.RogueLikeGold;
			evilCastleRogueLikeInfoResponse.Season = evilCastleRogueLikeInfoDao.Season;
			evilCastleRogueLikeInfoResponse.RegularSeason = evilCastleRogueLikeInfoDao.RegularSeason;
			evilCastleRogueLikeInfoResponse.SeasonReward = evilCastleRogueLikeInfoDao.IsSeasonReward == 1;
			evilCastleRogueLikeInfoResponse.MaxRewardLevel = evilCastleRogueLikeInfoDao.MaxRewardLevel;
		}
		return ResultUtil.CreateResult(evilCastleRogueLikeInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult EvilCastleRewardInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		EvilCastleRewardInfoResponse evilCastleRewardInfoResponse = new EvilCastleRewardInfoResponse();
		List<EvilCastleInfoDao> list = _db.Queryable<EvilCastleInfoDao>().Where((Expression<Func<EvilCastleInfoDao, bool>>)((EvilCastleInfoDao x) => x.Uid == uidLong && x.IsRewarded == 1)).ToList();
		foreach (EvilCastleInfoDao item in list)
		{
			evilCastleRewardInfoResponse.EndSeasonInfo.Add(new EvilCastleEndSeasonDBInfo
			{
				Rank = item.Rank,
				StageIndex = item.StageIndex,
				Point = item.Point,
				IsRewarded = (item.IsRewarded == 1)
			});
		}
		if (list.Count > 0)
		{
			EvilCastleInfoDao evilCastleInfoDao = list[0];
			evilCastleRewardInfoResponse.EndSeasonTotalInfo = new EvilCastleEndSeasonTotalDBInfo
			{
				Rank = evilCastleInfoDao.TotalRank,
				Point = evilCastleInfoDao.TotalPoint,
				IsRewarded = (evilCastleInfoDao.TotalIsRewarded == 1)
			};
		}
		evilCastleRewardInfoResponse.RewardInfoBundle = new RewardDBInfoBundle();
		return ResultUtil.CreateResult(evilCastleRewardInfoResponse);
	}

	public GameActionResult EvilCastleDailyRewardState(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		EvilCastleDailyRewardStateResponse evilCastleDailyRewardStateResponse = new EvilCastleDailyRewardStateResponse();
		EvilCastleDailyRewardStateDao evilCastleDailyRewardStateDao = _db.Queryable<EvilCastleDailyRewardStateDao>().First((Expression<Func<EvilCastleDailyRewardStateDao, bool>>)((EvilCastleDailyRewardStateDao x) => x.Uid == uidLong));
		if (evilCastleDailyRewardStateDao != null)
		{
			evilCastleDailyRewardStateResponse.IsObtainableDailyReward = evilCastleDailyRewardStateDao.IsObtainableDailyReward == 1;
		}
		return ResultUtil.CreateResult(evilCastleDailyRewardStateResponse);
	}
}
