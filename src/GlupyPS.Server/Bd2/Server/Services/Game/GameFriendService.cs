using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using Google.Protobuf;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace Bd2.Server.Services.Game;

// Amigos (2.40.16): solicitudes, aceptación, rechazo, eliminación, búsqueda y recomendados usando cuentas de game.db.
public class GameFriendService : IGameFriendService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameFriendService> _logger;

	public GameFriendService(ISqlSugarClient db, ILogger<GameFriendService> logger)
	{
		_db = db;
		_logger = logger;
	}

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private FriendDBInfo? BuildFriendInfo(long targetUid, long date = 0)
	{
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == targetUid);
		if (u == null) return null;
		return new FriendDBInfo
		{
			OwnerIndex = u.OwnerIndex,
			UserId = u.UserId ?? $"UID_{u.OwnerIndex}",
			PortraitCostumeId = u.PortraitCostumeId,
			Date = (date > 0) ? date : u.LoginDate,
			LastLoginDate = u.LoginDate
		};
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendSend(string data, string uid)
	{
		long self = long.Parse(uid);
		FriendSendRequest req = Parse(data, FriendSendRequest.Parser);
		if (req.OwnerIndex <= 0 || req.OwnerIndex == self)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (!_db.Queryable<UserInfoDao>().Any(x => x.OwnerIndex == req.OwnerIndex))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (_db.Queryable<FriendInfoListDao>().Any(x => x.Uid == self && x.FriendUid == req.OwnerIndex))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (!_db.Queryable<FriendRequestDao>().Any(x => x.FromUid == self && x.ToUid == req.OwnerIndex))
		{
			_db.Insertable(new FriendRequestDao { FromUid = self, ToUid = req.OwnerIndex, CreatedAt = ResetTimes.NowMs() }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new FriendSendResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendSendList(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, FriendSendListRequest.Parser);
		FriendSendListResponse res = new FriendSendListResponse();
		foreach (FriendRequestDao r in _db.Queryable<FriendRequestDao>().Where(x => x.FromUid == self).ToList())
		{
			FriendDBInfo? info = BuildFriendInfo(r.ToUid, r.CreatedAt);
			if (info != null) res.FriendInfo.Add(info);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendSendRemove(string data, string uid)
	{
		long self = long.Parse(uid);
		FriendSendRemoveRequest req = Parse(data, FriendSendRemoveRequest.Parser);
		_db.Deleteable<FriendRequestDao>().Where(x => x.FromUid == self && x.ToUid == req.OwnerIndex).ExecuteCommand();
		return ResultUtil.CreateResult(new FriendSendRemoveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendReceiveList(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, FriendReceiveListRequest.Parser);
		FriendReceiveListResponse res = new FriendReceiveListResponse();
		foreach (FriendRequestDao r in _db.Queryable<FriendRequestDao>().Where(x => x.ToUid == self).ToList())
		{
			FriendDBInfo? info = BuildFriendInfo(r.FromUid, r.CreatedAt);
			if (info != null) res.FriendInfo.Add(info);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendAccept(string data, string uid)
	{
		long self = long.Parse(uid);
		FriendAcceptRequest req = Parse(data, FriendAcceptRequest.Parser);
		if (req.OwnerIndex <= 0 || req.OwnerIndex == self)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		FriendRequestDao pending = _db.Queryable<FriendRequestDao>().First(x => x.FromUid == req.OwnerIndex && x.ToUid == self);
		if (pending == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		long now = ResetTimes.NowMs();
		_db.Deleteable<FriendRequestDao>().Where(x => (x.FromUid == req.OwnerIndex && x.ToUid == self) || (x.FromUid == self && x.ToUid == req.OwnerIndex)).ExecuteCommand();

		if (!_db.Queryable<FriendInfoListDao>().Any(x => x.Uid == self && x.FriendUid == req.OwnerIndex))
			_db.Insertable(new FriendInfoListDao { Uid = self, FriendUid = req.OwnerIndex, FriendType = 1, FriendDate = now }).ExecuteCommand();
		if (!_db.Queryable<FriendInfoListDao>().Any(x => x.Uid == req.OwnerIndex && x.FriendUid == self))
			_db.Insertable(new FriendInfoListDao { Uid = req.OwnerIndex, FriendUid = self, FriendType = 1, FriendDate = now }).ExecuteCommand();

		return ResultUtil.CreateResult(new FriendAcceptResponse { FriendInfo = BuildFriendInfo(req.OwnerIndex, now) });
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendRefuse(string data, string uid)
	{
		long self = long.Parse(uid);
		FriendRefuseRequest req = Parse(data, FriendRefuseRequest.Parser);
		_db.Deleteable<FriendRequestDao>().Where(x => x.FromUid == req.OwnerIndex && x.ToUid == self).ExecuteCommand();
		return ResultUtil.CreateResult(new FriendRefuseResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendRemove(string data, string uid)
	{
		long self = long.Parse(uid);
		FriendRemoveRequest req = Parse(data, FriendRemoveRequest.Parser);
		_db.Deleteable<FriendInfoListDao>().Where(x => (x.Uid == self && x.FriendUid == req.OwnerIndex) || (x.Uid == req.OwnerIndex && x.FriendUid == self)).ExecuteCommand();
		return ResultUtil.CreateResult(new FriendRemoveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendSearch(string data, string uid)
	{
		FriendSearchRequest req = Parse(data, FriendSearchRequest.Parser);
		FriendDBInfo? info = BuildFriendInfo(req.OwnerIndex);
		if (info == null) return ResultUtil.CreateErrorResult(-1);
		return ResultUtil.CreateResult(new FriendSearchResponse { FriendInfo = info });
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendRecommend(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, FriendRecommendRequest.Parser);
		HashSet<long> existing = new HashSet<long>(_db.Queryable<FriendInfoListDao>().Where(x => x.Uid == self).Select(x => x.FriendUid).ToList());
		existing.Add(self);

		FriendRecommendResponse res = new FriendRecommendResponse();
		foreach (UserInfoDao u in _db.Queryable<UserInfoDao>().Take(20).ToList())
		{
			if (existing.Contains(u.OwnerIndex)) continue;
			FriendDBInfo? info = BuildFriendInfo(u.OwnerIndex);
			if (info != null) res.FriendInfo.Add(info);
		}
		return ResultUtil.CreateResult(res);
	}
}
