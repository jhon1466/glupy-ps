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
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameCharacterInfoService : IGameCharacterInfoService, IBatchEndpointService
{
	private readonly ILogger<GameCharacterInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameCharacterInfoService(ILogger<GameCharacterInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult CharInfo(string data, string uid)
	{
		List<CharInfoDao> list = _db.Queryable<CharInfoDao>().Where((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.Uid == (long)int.Parse(uid))).ToList();
		List<CharDBInfo> list2 = ((IMapperBase)_mapper).Map<List<CharDBInfo>>((object)list);
		CharInfoResponse charInfoResponse = new CharInfoResponse();
		charInfoResponse.CharInfo.AddRange((IEnumerable<CharDBInfo>)list2);
		return ResultUtil.CreateResult(charInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult CostumeInfo(string data, string uid)
	{
		List<CostumeInfoDao> list = _db.Queryable<CostumeInfoDao>().Where((Expression<Func<CostumeInfoDao, bool>>)((CostumeInfoDao x) => x.Uid == (long)int.Parse(uid))).ToList();
		List<CostumeDBInfo> list2 = ((IMapperBase)_mapper).Map<List<CostumeDBInfo>>((object)list);
		CostumeInfoResponse costumeInfoResponse = new CostumeInfoResponse();
		costumeInfoResponse.CostumeInfo.AddRange((IEnumerable<CostumeDBInfo>)list2);
		return ResultUtil.CreateResult(costumeInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult CharAwakeInfo(string data, string uid)
	{
		List<CharAwakeInfoDao> list = _db.Queryable<CharAwakeInfoDao>().Where((Expression<Func<CharAwakeInfoDao, bool>>)((CharAwakeInfoDao x) => x.OwnerIndex == long.Parse(uid))).ToList();
		CharAwakeInfoResponse charAwakeInfoResponse = new CharAwakeInfoResponse();
		foreach (CharAwakeInfoDao item in list)
		{
			charAwakeInfoResponse.CharAwakeInfo.Add(new CharAwakeDBInfo
			{
				UniqueCharId = item.UniqueCharId,
				ImprintSlot1Level = item.ImprintSlot1Level,
				ImprintSlot2Level = item.ImprintSlot2Level,
				ImprintSlot3Level = item.ImprintSlot3Level,
				IsAwake = (item.IsAwake == 1),
				OwnerIndex = item.OwnerIndex
			});
		}
		return ResultUtil.CreateResult(charAwakeInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult AvatarInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		AvatarInfoResponse avatarInfoResponse = new AvatarInfoResponse();
		AvatarInfoDao avatarInfoDao = _db.Queryable<AvatarInfoDao>().First((Expression<Func<AvatarInfoDao, bool>>)((AvatarInfoDao x) => x.Uid == uidLong));
		if (avatarInfoDao != null)
		{
			avatarInfoResponse.AvatarUseInfo = new AvatarUseDBInfo
			{
				UseCharId = avatarInfoDao.UseCharId,
				UseHairId = avatarInfoDao.UseHairId,
				UseHairAccessoryId = avatarInfoDao.UseHairAccessoryId,
				UseFaceAccessoryId = avatarInfoDao.UseFaceAccessoryId,
				UseCostumeId = avatarInfoDao.UseCostumeId,
				UseBodyAccessoryId = avatarInfoDao.UseBodyAccessoryId,
				UseHandAccessoryId = avatarInfoDao.UseHandAccessoryId,
				UsePetId = avatarInfoDao.UsePetId,
				UseMountId = avatarInfoDao.UseMountId,
				UseEffectId = avatarInfoDao.UseEffectId,
				Date = avatarInfoDao.Date
			};
		}
		return ResultUtil.CreateResult(avatarInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult PrestigeSkinInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		PrestigeSkinInfoResponse prestigeSkinInfoResponse = new PrestigeSkinInfoResponse();
		List<PrestigeSkinInfoDao> list = _db.Queryable<PrestigeSkinInfoDao>().Where((Expression<Func<PrestigeSkinInfoDao, bool>>)((PrestigeSkinInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (PrestigeSkinInfoDao item in list)
		{
			prestigeSkinInfoResponse.PrestigeSkinInfo.Add(new PrestigeSkinDBInfo
			{
				CostumeId = item.CostumeId,
				CostumeDesignId = item.CostumeDesignId,
				IsSet = (item.IsSet == 1)
			});
		}
		return ResultUtil.CreateResult(prestigeSkinInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult SpineInteractionAchievementInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		SpineInteractionAchievementInfoResponse spineInteractionAchievementInfoResponse = new SpineInteractionAchievementInfoResponse();
		List<SpineInteractionAchievementInfoDao> list = _db.Queryable<SpineInteractionAchievementInfoDao>().Where((Expression<Func<SpineInteractionAchievementInfoDao, bool>>)((SpineInteractionAchievementInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (SpineInteractionAchievementInfoDao item in list)
		{
			spineInteractionAchievementInfoResponse.SpineInteractionAchievementInfo.Add(new SpineInteractionAchievementDBInfo
			{
				InteractionGroupId = item.InteractionGroupId,
				GroupId = item.GroupId
			});
		}
		return ResultUtil.CreateResult(spineInteractionAchievementInfoResponse);
	}
}
