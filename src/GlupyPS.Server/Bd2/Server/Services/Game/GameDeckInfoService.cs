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
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameDeckInfoService : IGameDeckInfoService, IBatchEndpointService
{
	private readonly ILogger<GameDeckInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameDeckInfoService(ILogger<GameDeckInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult DeckInfo(string data, string uid)
	{
		DeckInfoResponse deckInfoResponse = new DeckInfoResponse();
		List<DeckInfoDao> deckRows = _db.Queryable<DeckInfoDao>().Where((Expression<Func<DeckInfoDao, bool>>)((DeckInfoDao it) => it.Uid == long.Parse(uid))).ToList();
		if (Bd2.Server.Common.Managers.DeckFix.Normalize(_db, long.Parse(uid), deckRows))
		{
			deckRows = _db.Queryable<DeckInfoDao>().Where((Expression<Func<DeckInfoDao, bool>>)((DeckInfoDao it) => it.Uid == long.Parse(uid))).ToList();
		}
		foreach (DeckInfoDao item in deckRows)
		{
			deckInfoResponse.DeckInfo.Add(((IMapperBase)_mapper).Map<DeckDBInfo>((object)item));
		}
		deckInfoResponse.TalentSlotInfo.AddRange((IEnumerable<int>)new int[4]);
		return ResultUtil.CreateResult(deckInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult DeckCostumeSettingInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		DeckCostumeSettingInfoResponse deckCostumeSettingInfoResponse = new DeckCostumeSettingInfoResponse();
		List<DeckCostumeSettingInfoDao> source = _db.Queryable<DeckCostumeSettingInfoDao>().Where((Expression<Func<DeckCostumeSettingInfoDao, bool>>)((DeckCostumeSettingInfoDao x) => x.Uid == uidLong)).ToList();
		// Una entrada por personaje, modo de batalla y monstruo: el juego los guarda por separado.
		foreach (var item in source.OrderBy(x => x.SeqIndex).GroupBy(x => (x.CharInvenIndex, Mode: x.BattleMode ?? 0, Monster: x.MonsterId ?? 0)))
		{
			DeckCostumeSettingDBInfo deckCostumeSettingDBInfo = new DeckCostumeSettingDBInfo
			{
				CharInvenIndex = item.Key.CharInvenIndex,
				BattleMode = (Define_BattleModeType)item.Key.Mode,
				MonsterId = item.Key.Monster
			};
			foreach (DeckCostumeSettingInfoDao item2 in item)
			{
				deckCostumeSettingDBInfo.CostumeSeq.Add(new DeckCostumeSettingSeqInfo
				{
					CostumeInvenIndex = item2.CostumeInvenIndex,
					BurstLevel = item2.BurstLevel
				});
			}
			deckCostumeSettingInfoResponse.CostumeSettingInfo.Add(deckCostumeSettingDBInfo);
		}
		return ResultUtil.CreateResult(deckCostumeSettingInfoResponse);
	}
}
