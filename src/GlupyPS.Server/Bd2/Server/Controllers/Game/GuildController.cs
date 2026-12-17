using System;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace Bd2.Server.Controllers.Game;

[Authorize]
[ApiController]
[Route("Game/[Action]")]
public class GuildController : ControllerBase
{
	private readonly ISqlSugarClient _db;

	public GuildController(ISqlSugarClient db)
	{
		_db = db;
	}

	[HttpPut]
	public async Task<GameActionResult> GuildInfo([FromBody] string data)
	{
		GuildInfoRequest request = ProtoUtil.Deserialize<GuildInfoRequest>(data);
		long uid = long.Parse(User.FindFirst("user").Value);
		GuildUserInfoDao guildUserInfoDao = await _db.Queryable<GuildUserInfoDao>().SingleAsync((Expression<Func<GuildUserInfoDao, bool>>)((GuildUserInfoDao x) => x.Uid == uid));
		GuildInfoResponse guildInfoResponse = new GuildInfoResponse
		{
			GuildInfo = new GuildDBInfo()
		};
		if (guildUserInfoDao != null && guildUserInfoDao.GuildId != 0L && (request.Id == 0L || request.Id == guildUserInfoDao.GuildId))
		{
			guildInfoResponse.GuildInfo.GuildBaseInfo = new GuildBaseDBInfo
			{
				Id = guildUserInfoDao.GuildId
			};
			guildInfoResponse.MemberInfo.Add(new GuildMemberDBInfo
			{
				OwnerIndex = uid,
				UserId = uid.ToString(),
				Role = (Define_GuildMemberRole)guildUserInfoDao.Role
			});
		}
		return ResultUtil.CreateResult(guildInfoResponse);
	}

	[HttpPut]
	public async Task<GameActionResult> GuildRecommend([FromBody] string data)
	{
		GuildRecommendRequest request = ProtoUtil.Deserialize<GuildRecommendRequest>(data);
		GuildRecommendResponse response = new GuildRecommendResponse();
		foreach (var item in await (from x in _db.Queryable<GuildUserInfoDao>().Where((Expression<Func<GuildUserInfoDao, bool>>)((GuildUserInfoDao x) => x.GuildId != 0)).GroupBy((Expression<Func<GuildUserInfoDao, object>>)((GuildUserInfoDao x) => x.GuildId))
			select new
			{
				GuildId = x.GuildId,
				MemberCount = SqlFunc.AggregateCount<long>(x.Uid)
			}).ToListAsync())
		{
			if ((request.SearchMin == 0 || item.GuildId >= request.SearchMin) && (request.SearchMax == 0 || item.GuildId <= request.SearchMax))
			{
				response.GuildInfo.Add(new GuildDBInfo
				{
					GuildBaseInfo = new GuildBaseDBInfo
					{
						Id = item.GuildId
					},
					JoinType = request.JoinType,
					MemberCount = item.MemberCount
				});
			}
		}
		return ResultUtil.CreateResult(response);
	}

	[HttpPut]
	public async Task<GameActionResult> GuildJoinSendInfo([FromBody] string data)
	{
		return await Task.FromResult(ResultUtil.CreateResult(new GuildJoinSendInfoResponse()));
	}
}
