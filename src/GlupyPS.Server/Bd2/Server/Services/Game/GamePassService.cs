using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Design.common;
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

public sealed class GamePassService : IGamePassService
{
	private readonly ISqlSugarClient _db;

	private readonly IActionService _actionService;

	private readonly ILogger<GamePassService> _logger;

	public GamePassService(ISqlSugarClient db, IActionService actionService, ILogger<GamePassService> logger)
	{
		_db = db;
		_actionService = actionService;
		_logger = logger;
	}

	public GameActionResult PassReward(string data, string uid)
	{
		PassRewardRequest request = ProtoUtil.Deserialize<PassRewardRequest>(data);
		long uidLong = long.Parse(uid);
		PassTable pass = DesignDbHelper.LoadFromCommon<PassTable>("PassTable", PassTable.Parser).FirstOrDefault((PassTable x) => x.Id == request.PassId);
		if (pass == null)
		{
			return ResultUtil.CreateResult(new PassRewardResponse
			{
				RewardInfoBundle = new RewardDBInfoBundle()
			});
		}
		PassInfoDao passInfoDao = _db.Queryable<PassInfoDao>().First((Expression<Func<PassInfoDao, bool>>)((PassInfoDao x) => x.Uid == uidLong && x.PassId == request.PassId));
		if (passInfoDao == null)
		{
			return ResultUtil.CreateResult(new PassRewardResponse
			{
				RewardInfoBundle = new RewardDBInfoBundle()
			});
		}
		List<PassLevelTable> source = (from x in DesignDbHelper.LoadFromCommon<PassLevelTable>("PassLevelTable", PassLevelTable.Parser)
			where x.GroupId == pass.PassLevelGroupId
			orderby x.Id
			select x).ToList();
		int currentLevel = Math.Max(0, passInfoDao.Level);
		List<PassLevelTable> list = (request.IsAll ? source.Where((PassLevelTable x) => x.Id <= currentLevel).ToList() : source.Where((PassLevelTable x) => x.Id == request.Id).ToList());
		if (list.Count == 0)
		{
			return ResultUtil.CreateResult(new PassRewardResponse
			{
				RewardInfoBundle = new RewardDBInfoBundle()
			});
		}
		if (request.RewardType == Define_PassRewardType.SprPremium1 && passInfoDao.IsPremium != 1)
		{
			return ResultUtil.CreateResult(new PassRewardResponse
			{
				RewardInfoBundle = new RewardDBInfoBundle()
			});
		}
		if (request.RewardType == Define_PassRewardType.SprPremium2)
		{
			return ResultUtil.CreateResult(new PassRewardResponse
			{
				RewardInfoBundle = new RewardDBInfoBundle()
			});
		}
		HashSet<int> hashSet = ParseIds((request.RewardType == Define_PassRewardType.SprBasic) ? passInfoDao.NormalRewardReceived : passInfoDao.PremiumRewardReceived);
		RewardDBInfoBundle rewardDBInfoBundle = new RewardDBInfoBundle();
		foreach (PassLevelTable item in list)
		{
			if (hashSet.Contains(item.Id))
			{
				continue;
			}
			int num = ((request.RewardType == Define_PassRewardType.SprBasic) ? item.BasicRewardId : item.Pass1RewardId);
			int num2 = ((request.RewardType == Define_PassRewardType.SprBasic) ? item.BasicRewardType : item.Pass1RewardType);
			int num3 = ((request.RewardType == Define_PassRewardType.SprBasic) ? item.BasicRewardCount : item.Pass1RewardCount);
			if (num != 0 && num3 > 0)
			{
				ItemDBInfo itemDBInfo = ((num2 <= 4) ? _actionService.SendItemToUser(num, num2, num3, uid) : _actionService.SendItemToBag(num, num2, num3, uid));
				if (itemDBInfo != null && itemDBInfo.Count > 0)
				{
					rewardDBInfoBundle.ItemInfo.Add(itemDBInfo);
				}
				hashSet.Add(item.Id);
			}
		}
		string text = JsonConvert.SerializeObject((object)hashSet.OrderBy((int x) => x).ToList());
		if (request.RewardType == Define_PassRewardType.SprBasic)
		{
			passInfoDao.NormalRewardReceived = text;
		}
		else
		{
			passInfoDao.PremiumRewardReceived = text;
		}
		_db.Updateable<PassInfoDao>(passInfoDao).ExecuteCommand();
		_logger.LogInformation("PassReward: uid={Uid}, passId={PassId}, type={Type}, count={Count}", uid, request.PassId, request.RewardType, hashSet.Count);
		return ResultUtil.CreateResult(new PassRewardResponse
		{
			RewardInfoBundle = rewardDBInfoBundle
		});
	}

	public GameActionResult PassBuy(string data, string uid)
	{
		PassBuyRequest request = ProtoUtil.Deserialize<PassBuyRequest>(data);
		long uidLong = long.Parse(uid);
		if (request.PassBuyType != Define_PassBuyType.PbPremium1 && request.PassBuyType != Define_PassBuyType.PbPremium2)
		{
			return ResultUtil.CreateResult(new PassBuyResponse());
		}
		PassInfoDao passInfoDao = _db.Queryable<PassInfoDao>().First((Expression<Func<PassInfoDao, bool>>)((PassInfoDao x) => x.Uid == uidLong && x.PassId == request.PassId));
		if (passInfoDao == null)
		{
			return ResultUtil.CreateResult(new PassBuyResponse());
		}
		passInfoDao.IsPremium = 1;
		_db.Updateable<PassInfoDao>(passInfoDao).ExecuteCommand();
		_logger.LogInformation("PassBuy: premium unlocked, uid={Uid}, passId={PassId}, type={Type}", uid, request.PassId, request.PassBuyType);
		return ResultUtil.CreateResult(new PassBuyResponse
		{
			Exp = passInfoDao.Exp
		});
	}

	private static HashSet<int> ParseIds(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return new HashSet<int>();
		}
		try
		{
			return (JsonConvert.DeserializeObject<List<int>>(value) ?? new List<int>()).ToHashSet();
		}
		catch (JsonException)
		{
			return new HashSet<int>();
		}
	}
}
