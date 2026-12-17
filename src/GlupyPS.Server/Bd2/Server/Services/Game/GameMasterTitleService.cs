using System;
using System.Linq.Expressions;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameMasterTitleService : IGameMasterTitleService, IBatchEndpointService
{
	private readonly ILogger<GameMasterTitleService> _logger;

	private readonly ISqlSugarClient _db;

	public GameMasterTitleService(ISqlSugarClient db, ILogger<GameMasterTitleService> logger)
	{
		_db = db;
		_logger = logger;
	}

	public GameActionResult MasterTitleInfoUpdate(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		MasterTitleInfoUpdateRequest masterTitleInfoUpdateRequest = MasterTitleInfoUpdateRequest.Parser.ParseFrom(Convert.FromBase64String(data));
		MasterTitleInfoDao masterTitleInfoDao = _db.Queryable<MasterTitleInfoDao>().First((Expression<Func<MasterTitleInfoDao, bool>>)((MasterTitleInfoDao x) => x.Uid == uidLong));
		if (masterTitleInfoDao != null)
		{
			masterTitleInfoDao.Seq = masterTitleInfoUpdateRequest.Seq;
			masterTitleInfoDao.Name = masterTitleInfoUpdateRequest.Name;
			masterTitleInfoDao.Month = masterTitleInfoUpdateRequest.Month;
			masterTitleInfoDao.Day = masterTitleInfoUpdateRequest.Day;
			_db.Updateable<MasterTitleInfoDao>(masterTitleInfoDao).ExecuteCommand();
		}
		else
		{
			MasterTitleInfoDao masterTitleInfoDao2 = new MasterTitleInfoDao
			{
				Uid = uidLong,
				Seq = masterTitleInfoUpdateRequest.Seq,
				Name = masterTitleInfoUpdateRequest.Name,
				Month = masterTitleInfoUpdateRequest.Month,
				Day = masterTitleInfoUpdateRequest.Day
			};
			_db.Insertable<MasterTitleInfoDao>(masterTitleInfoDao2).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new MasterTitleInfoUpdateResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult MasterTitleInfo(string data, string uid)
	{
		MasterTitleInfoResponse masterTitleInfoResponse = new MasterTitleInfoResponse();
		MasterTitleInfoDao masterTitleInfoDao = _db.Queryable<MasterTitleInfoDao>().First((Expression<Func<MasterTitleInfoDao, bool>>)((MasterTitleInfoDao x) => x.Uid == long.Parse(uid)));
		if (masterTitleInfoDao != null)
		{
			masterTitleInfoResponse.Name = masterTitleInfoDao.Name ?? "";
			masterTitleInfoResponse.Month = masterTitleInfoDao.Month;
			masterTitleInfoResponse.Day = masterTitleInfoDao.Day;
		}
		return ResultUtil.CreateResult(masterTitleInfoResponse);
	}
}
