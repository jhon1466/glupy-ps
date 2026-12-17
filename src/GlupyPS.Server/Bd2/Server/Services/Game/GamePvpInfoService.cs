using System;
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

public class GamePvpInfoService : IGamePvpInfoService, IBatchEndpointService
{
	private readonly ILogger<GamePvpInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GamePvpInfoService(ILogger<GamePvpInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult PvpBattleUserInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		PvpBattleUserInfoResponse pvpBattleUserInfoResponse = new PvpBattleUserInfoResponse();
		PvpBattleUserInfoDao pvpBattleUserInfoDao = _db.Queryable<PvpBattleUserInfoDao>().First((Expression<Func<PvpBattleUserInfoDao, bool>>)((PvpBattleUserInfoDao x) => x.Uid == uidLong));
		if (pvpBattleUserInfoDao != null)
		{
			pvpBattleUserInfoResponse.BaseInfo = new PvpBattleUserBaseInfo
			{
				Vp = pvpBattleUserInfoDao.Vp,
				Rank = pvpBattleUserInfoDao.Rank,
				WinCount = pvpBattleUserInfoDao.WinCount,
				LoseCount = pvpBattleUserInfoDao.LoseCount
			};
			pvpBattleUserInfoResponse.IsSeasonReward = pvpBattleUserInfoDao.IsSeasonReward == 1;
			pvpBattleUserInfoResponse.PvpTableChangeSeason = pvpBattleUserInfoDao.PvpTableChangeSeason;
		}
		return ResultUtil.CreateResult(pvpBattleUserInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult ColosseumUserInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		ColosseumUserInfoResponse colosseumUserInfoResponse = new ColosseumUserInfoResponse();
		ColosseumUserInfoDao colosseumUserInfoDao = _db.Queryable<ColosseumUserInfoDao>().First((Expression<Func<ColosseumUserInfoDao, bool>>)((ColosseumUserInfoDao x) => x.Uid == uidLong));
		if (colosseumUserInfoDao != null)
		{
			colosseumUserInfoResponse.Season = colosseumUserInfoDao.Season;
			colosseumUserInfoResponse.RegularSeason = colosseumUserInfoDao.RegularSeason;
			colosseumUserInfoResponse.RankTableChangeSeason = colosseumUserInfoDao.RankTableChangeSeason;
			colosseumUserInfoResponse.BaseInfo = new ColosseumUserBaseInfo
			{
				Vp = colosseumUserInfoDao.Vp,
				Rank = colosseumUserInfoDao.Rank,
				WinCount = colosseumUserInfoDao.WinCount,
				LoseCount = colosseumUserInfoDao.LoseCount,
				TopPercent = colosseumUserInfoDao.TopPercent
			};
			colosseumUserInfoResponse.IsSeasonReward = colosseumUserInfoDao.IsSeasonReward == 1;
			colosseumUserInfoResponse.ApBuyCount = colosseumUserInfoDao.ApBuyCount;
		}
		return ResultUtil.CreateResult(colosseumUserInfoResponse);
	}
}
