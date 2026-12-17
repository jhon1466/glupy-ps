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

// Combate extendido (2.40.16): salidas/reintentos, estadísticas, replays y códigos de registro de batalla.
public class GameBattleExtraService : IGameBattleExtraService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameBattleExtraService> _logger;

	public GameBattleExtraService(ISqlSugarClient db, ILogger<GameBattleExtraService> logger)
	{
		_db = db;
		_logger = logger;
	}

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private static BattleRecordHistoryInfo DecodeRecord(string? b64)
	{
		if (string.IsNullOrEmpty(b64))
		{
			return new BattleRecordHistoryInfo();
		}
		try
		{
			return BattleRecordHistoryInfo.Parser.ParseFrom(Convert.FromBase64String(b64));
		}
		catch
		{
			return new BattleRecordHistoryInfo();
		}
	}

	private static BattleStatisticsDBInfo DecodeStats(string? b64)
	{
		if (string.IsNullOrEmpty(b64))
		{
			return new BattleStatisticsDBInfo();
		}
		try
		{
			return BattleStatisticsDBInfo.Parser.ParseFrom(Convert.FromBase64String(b64));
		}
		catch
		{
			return new BattleStatisticsDBInfo();
		}
	}

	private void SaveStats(long uid, int battleMode, BattleStatisticsDBInfo? stats)
	{
		if (stats == null)
		{
			return;
		}
		string b64 = Convert.ToBase64String(stats.ToByteArray());
		BattleStatisticsDao row = _db.Queryable<BattleStatisticsDao>().First(x => x.Uid == uid && x.BattleMode == battleMode);
		if (row == null)
		{
			_db.Insertable(new BattleStatisticsDao
			{
				Uid = uid,
				BattleMode = battleMode,
				StatsBase64 = b64,
				UpdatedAt = ResetTimes.NowMs()
			}).ExecuteCommand();
		}
		else
		{
			row.StatsBase64 = b64;
			row.UpdatedAt = ResetTimes.NowMs();
			_db.Updateable(row).ExecuteCommand();
		}
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleEndTest(string data, string uid)
	{
		long self = long.Parse(uid);
		BattleEndTestRequest req = Parse(data, BattleEndTestRequest.Parser);
		SaveStats(self, 0, req.BattleStatisticsInfo);

		BattleEndTestResponse res = new BattleEndTestResponse
		{
			BattleResult = req.BattleResult
		};
		foreach (CharDBInfo ch in req.CharInfo)
		{
			CharInfoDao dao = _db.Queryable<CharInfoDao>().First(x => x.Uid == self && x.InvenIndex == ch.InvenIndex);
			if (dao != null)
			{
				dao.Hp = ch.Hp;
				_db.Updateable(dao).UpdateColumns(x => new { x.Hp }).ExecuteCommand();
			}
			res.CharInfo.Add(ch);
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleExit(string data, string uid)
	{
		Parse(data, BattleExitRequest.Parser);
		return ResultUtil.CreateResult(new BattleExitResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleGiveUp(string data, string uid)
	{
		long self = long.Parse(uid);
		Parse(data, BattleGiveUpRequest.Parser);
		UserInfoDao u = _db.Queryable<UserInfoDao>().First(x => x.OwnerIndex == self);
		BattleGiveUpResponse res = new BattleGiveUpResponse();
		if (u != null)
		{
			res.UserInfo = new UserDBInfo
			{
				OwnerIndex = u.OwnerIndex,
				UserId = u.UserId ?? "",
				Gold = u.Gold,
				FreeJewelry = u.FreeJewelry,
				Jewelry = u.Jewelry,
				Exp = u.Exp
			};
		}
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult BattlePhaseChange(string data, string uid)
	{
		Parse(data, BattlePhaseChangeRequest.Parser);
		return ResultUtil.CreateResult(new BattlePhaseChangeResponse
		{
			CurrentPhaseGroupId = 1,
			CurrentPhaseId = 1,
			TurnCount = 1,
			IsBattleVerifyOn = false,
			BattleIndex = 1
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleRecordSave(string data, string uid)
	{
		long self = long.Parse(uid);
		BattleRecordSaveRequest req = Parse(data, BattleRecordSaveRequest.Parser);
		int mode = (int)req.BattleMode;
		string b64 = (req.RecordHistory == null) ? "" : Convert.ToBase64String(req.RecordHistory.ToByteArray());
		BattleRecordDao row = _db.Queryable<BattleRecordDao>().First(x => x.Uid == self && x.BattleMode == mode && x.ContentId == req.ContentId);
		if (row == null)
		{
			_db.Insertable(new BattleRecordDao
			{
				Uid = self,
				BattleMode = mode,
				ContentId = req.ContentId,
				Code = "",
				HighestDamage = 0,
				RecordBase64 = b64,
				UpdatedAt = ResetTimes.NowMs()
			}).ExecuteCommand();
		}
		else
		{
			row.RecordBase64 = b64;
			row.UpdatedAt = ResetTimes.NowMs();
			_db.Updateable(row).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new BattleRecordSaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleRecordInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		BattleRecordInfoRequest req = Parse(data, BattleRecordInfoRequest.Parser);
		int mode = (int)req.BattleMode;
		BattleRecordDao row = _db.Queryable<BattleRecordDao>().First(x => x.Uid == self && x.BattleMode == mode && x.ContentId == req.ContentId);
		BattleRecordInfoResponse res = new BattleRecordInfoResponse
		{
			BattleMode = req.BattleMode,
			ContentId = req.ContentId,
			HighestDamage = row?.HighestDamage ?? 0,
			Code = row?.Code ?? "",
			RecordHistory = DecodeRecord(row?.RecordBase64)
		};
		return ResultUtil.CreateResult(res);
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleRecordCodeCreate(string data, string uid)
	{
		long self = long.Parse(uid);
		BattleRecordCodeCreateRequest req = Parse(data, BattleRecordCodeCreateRequest.Parser);
		int mode = (int)req.BattleMode;
		BattleRecordDao row = _db.Queryable<BattleRecordDao>().First(x => x.Uid == self && x.BattleMode == mode && x.ContentId == req.ContentId);
		if (row == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (string.IsNullOrEmpty(row.Code))
		{
			row.Code = $"GLUPY-{self}-{mode}-{req.ContentId}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
			row.UpdatedAt = ResetTimes.NowMs();
			_db.Updateable(row).UpdateColumns(x => new { x.Code, x.UpdatedAt }).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new BattleRecordCodeCreateResponse { Code = row.Code });
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleRecordCodeInfo(string data, string uid)
	{
		BattleRecordCodeInfoRequest req = Parse(data, BattleRecordCodeInfoRequest.Parser);
		if (string.IsNullOrWhiteSpace(req.Code))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		BattleRecordDao row = _db.Queryable<BattleRecordDao>().First(x => x.Code == req.Code);
		if (row == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		return ResultUtil.CreateResult(new BattleRecordCodeInfoResponse
		{
			BattleMode = (Define_BattleModeType)row.BattleMode,
			ContentId = row.ContentId,
			Code = row.Code ?? "",
			HighestDamage = row.HighestDamage,
			RecordHistory = DecodeRecord(row.RecordBase64)
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleRecordCodeHistoryDelete(string data, string uid)
	{
		long self = long.Parse(uid);
		BattleRecordCodeHistoryDeleteRequest req = Parse(data, BattleRecordCodeHistoryDeleteRequest.Parser);
		int mode = (int)req.BattleMode;
		BattleRecordDao row = !string.IsNullOrWhiteSpace(req.Code)
			? _db.Queryable<BattleRecordDao>().First(x => x.Uid == self && x.Code == req.Code)
			: _db.Queryable<BattleRecordDao>().First(x => x.Uid == self && x.BattleMode == mode && x.ContentId == req.ContentId);
		if (row == null)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		row.Code = "";
		row.UpdatedAt = ResetTimes.NowMs();
		_db.Updateable(row).UpdateColumns(x => new { x.Code, x.UpdatedAt }).ExecuteCommand();
		return ResultUtil.CreateResult(new BattleRecordCodeHistoryDeleteResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleReplaySave(string data, string uid)
	{
		long self = long.Parse(uid);
		BattleReplaySaveRequest req = Parse(data, BattleReplaySaveRequest.Parser);
		string b64 = Convert.ToBase64String(req.ToByteArray());
		BattleReplayDao row = _db.Queryable<BattleReplayDao>().First(x => x.Uid == self && x.BattleMode == 0 && x.ContentId == 0);
		if (row == null)
		{
			_db.Insertable(new BattleReplayDao
			{
				Uid = self,
				BattleMode = 0,
				ContentId = 0,
				ReplayBase64 = b64,
				UpdatedAt = ResetTimes.NowMs()
			}).ExecuteCommand();
		}
		else
		{
			row.ReplayBase64 = b64;
			row.UpdatedAt = ResetTimes.NowMs();
			_db.Updateable(row).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new BattleReplaySaveResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleReplayInfo(string data, string uid)
	{
		Parse(data, BattleReplayInfoRequest.Parser);
		return ResultUtil.CreateResult(new BattleReplayInfoResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleResume(string data, string uid)
	{
		Parse(data, BattleResumeRequest.Parser);
		return ResultUtil.CreateResult(new BattleResumeResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleRetry(string data, string uid)
	{
		Parse(data, BattleRetryRequest.Parser);
		return ResultUtil.CreateResult(new BattleRetryResponse());
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleRetryPreviousTurn(string data, string uid)
	{
		BattleRetryPreviousTurnRequest req = Parse(data, BattleRetryPreviousTurnRequest.Parser);
		return ResultUtil.CreateResult(new BattleRetryPreviousTurnResponse
		{
			BattleIndex = req.BattleIndex,
			TurnCount = 1
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult BattleStatisticsInfo(string data, string uid)
	{
		long self = long.Parse(uid);
		BattleStatisticsInfoRequest req = Parse(data, BattleStatisticsInfoRequest.Parser);
		BattleStatisticsDao row = _db.Queryable<BattleStatisticsDao>().First(x => x.Uid == self && x.BattleMode == req.BattleMode);
		return ResultUtil.CreateResult(new BattleStatisticsInfoResponse
		{
			BattleStatisticsInfo = DecodeStats(row?.StatsBase64)
		});
	}
}
