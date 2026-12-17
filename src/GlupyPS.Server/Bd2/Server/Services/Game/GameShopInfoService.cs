using System;
using System.Collections.Generic;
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

public class GameShopInfoService : IGameShopInfoService, IBatchEndpointService
{
	private readonly ILogger<GameShopInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameShopInfoService(ILogger<GameShopInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult CashShopInfo(string data, string uid)
	{
		CashShopInfoResponse cashShopInfoResponse = new CashShopInfoResponse();
		List<CashShopConfigDao> list = _db.Queryable<CashShopConfigDao>().ToList();
		foreach (CashShopConfigDao item in list)
		{
			cashShopInfoResponse.ProductInfo.Add(new CashProductDBInfo
			{
				GroupId = item.GroupId,
				Id = item.ProductId,
				SaleGroup = item.SaleGroup,
				StartTime = item.StartTime,
				EndTime = item.EndTime,
				EndDelayMinutes = item.EndDelayMinutes
			});
			cashShopInfoResponse.DailyResetTime = item.DailyResetTime;
			cashShopInfoResponse.WeeklyResetTime = item.WeeklyResetTime;
			cashShopInfoResponse.MonthlyResetTime = item.MonthlyResetTime;
		}
		return ResultUtil.CreateResult(cashShopInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult CharScoutInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		CharScoutInfoResponse charScoutInfoResponse = new CharScoutInfoResponse();
		CharScoutInfoDao charScoutInfoDao = _db.Queryable<CharScoutInfoDao>().First((Expression<Func<CharScoutInfoDao, bool>>)((CharScoutInfoDao x) => x.Uid == uidLong));
		if (charScoutInfoDao != null)
		{
			if (!string.IsNullOrEmpty(charScoutInfoDao.AppearCharIds))
			{
				List<int> list = JsonConvert.DeserializeObject<List<int>>(charScoutInfoDao.AppearCharIds);
				if (list != null)
				{
					charScoutInfoResponse.AppearCharId.Add((IEnumerable<int>)list);
				}
			}
			charScoutInfoResponse.UseResetCount = charScoutInfoDao.UseResetCount;
			charScoutInfoResponse.NextAutoResetTime = charScoutInfoDao.NextAutoResetTime;
			if (!string.IsNullOrEmpty(charScoutInfoDao.ScoutCompleteCharIds))
			{
				List<int> list2 = JsonConvert.DeserializeObject<List<int>>(charScoutInfoDao.ScoutCompleteCharIds);
				if (list2 != null)
				{
					charScoutInfoResponse.ScoutCompleteCharId.Add((IEnumerable<int>)list2);
				}
			}
		}
		return ResultUtil.CreateResult(charScoutInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult CashBonusInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		CashBonusInfoResponse cashBonusInfoResponse = new CashBonusInfoResponse();
		List<CashBonusInfoDao> list = _db.Queryable<CashBonusInfoDao>().Where((Expression<Func<CashBonusInfoDao, bool>>)((CashBonusInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (CashBonusInfoDao item in list)
		{
			CashBonusDBInfo cashBonusDBInfo = new CashBonusDBInfo
			{
				GroupId = item.GroupId,
				ContentsGroupId = item.ContentsGroupId,
				BuyCount = item.BuyCount
			};
			if (!string.IsNullOrEmpty(item.RewardedId))
			{
				cashBonusDBInfo.RewardedId.AddRange((IEnumerable<int>)JsonConvert.DeserializeObject<int[]>(item.RewardedId));
			}
			cashBonusInfoResponse.BonusInfo.Add(cashBonusDBInfo);
		}
		return ResultUtil.CreateResult(cashBonusInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult AvatarShopWishListInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		AvatarShopWishListInfoResponse avatarShopWishListInfoResponse = new AvatarShopWishListInfoResponse();
		List<AvatarShopWishListInfoDao> list = _db.Queryable<AvatarShopWishListInfoDao>().Where((Expression<Func<AvatarShopWishListInfoDao, bool>>)((AvatarShopWishListInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (AvatarShopWishListInfoDao item in list)
		{
			avatarShopWishListInfoResponse.ShopId.Add(item.ShopId);
		}
		return ResultUtil.CreateResult(avatarShopWishListInfoResponse);
	}
}
