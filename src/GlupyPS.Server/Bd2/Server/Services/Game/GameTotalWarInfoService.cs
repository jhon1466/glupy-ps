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

public class GameTotalWarInfoService : IGameTotalWarInfoService, IBatchEndpointService
{
	private readonly ILogger<GameTotalWarInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameTotalWarInfoService(ILogger<GameTotalWarInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult TotalWarRewardState(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		TotalWarRewardResponse totalWarRewardResponse = new TotalWarRewardResponse();
		TotalWarRewardStateDao totalWarRewardStateDao = _db.Queryable<TotalWarRewardStateDao>().First((Expression<Func<TotalWarRewardStateDao, bool>>)((TotalWarRewardStateDao x) => x.Uid == uidLong));
		if (totalWarRewardStateDao != null && totalWarRewardStateDao.IsRewardReceived == 1)
		{
			totalWarRewardResponse.RewardInfoBundle = new RewardDBInfoBundle();
		}
		return ResultUtil.CreateResult(totalWarRewardResponse);
	}
}
