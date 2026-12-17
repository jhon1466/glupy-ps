using Bd2.Server.Common.Managers;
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

public class GameInventoryInfoService : IGameInventoryInfoService, IBatchEndpointService
{
	private readonly ILogger<GameInventoryInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameInventoryInfoService(ILogger<GameInventoryInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult RecipeInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		RecipeInfoResponse recipeInfoResponse = new RecipeInfoResponse();
		CookingLogic.GrantStarterRecipes(_db, uidLong);
		List<RecipeInfoDao> list = _db.Queryable<RecipeInfoDao>().Where((Expression<Func<RecipeInfoDao, bool>>)((RecipeInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (RecipeInfoDao item in list)
		{
			recipeInfoResponse.RecipeId.Add(item.RecipeId);
		}
		return ResultUtil.CreateResult(recipeInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult MyRoomItemInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		MyRoomItemInfoResponse myRoomItemInfoResponse = new MyRoomItemInfoResponse();
		List<MyRoomItemInfoDao> list = _db.Queryable<MyRoomItemInfoDao>().Where((Expression<Func<MyRoomItemInfoDao, bool>>)((MyRoomItemInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (MyRoomItemInfoDao item in list)
		{
			myRoomItemInfoResponse.TrophyInfo.Add(new MyRoomTrophyDBInfo
			{
				InvenIndex = item.InvenIndex,
				Id = item.Id,
				ContentsType = item.Type
			});
		}
		return ResultUtil.CreateResult(myRoomItemInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult EquipPresetInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		EquipPresetInfoResponse equipPresetInfoResponse = new EquipPresetInfoResponse();
		List<EquipPresetInfoDao> source = _db.Queryable<EquipPresetInfoDao>().Where((Expression<Func<EquipPresetInfoDao, bool>>)((EquipPresetInfoDao x) => x.Uid == uidLong)).ToList();
		IEnumerable<IGrouping<long, EquipPresetInfoDao>> enumerable = from x in source
			group x by x.CharInvenIndex;
		foreach (IGrouping<long, EquipPresetInfoDao> item in enumerable)
		{
			EquipPresetCharInfo equipPresetCharInfo = new EquipPresetCharInfo
			{
				CharInvenIndex = item.Key
			};
			foreach (EquipPresetInfoDao item2 in item)
			{
				equipPresetCharInfo.PresetInfo.Add(new EquipPresetDBInfo
				{
					Slot = item2.Slot,
					PresetName = (item2.PresetName ?? ""),
					PresetResourceId = item2.PresetResourceId,
					PresetResourceColor = item2.PresetResourceColor
				});
			}
			equipPresetInfoResponse.CharInfo.Add(equipPresetCharInfo);
		}
		return ResultUtil.CreateResult(equipPresetInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult ItemInfo(string data, string uid)
	{
		List<ItemInfoDao> list = _db.Queryable<ItemInfoDao>().Where((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.Uid == long.Parse(uid))).ToList();
		List<ItemSpecialInfoDao> list2 = _db.Queryable<ItemSpecialInfoDao>().Where((Expression<Func<ItemSpecialInfoDao, bool>>)((ItemSpecialInfoDao x) => x.Uid == long.Parse(uid))).ToList();
		List<ItemDBInfo> list3 = ((IMapperBase)_mapper).Map<List<ItemDBInfo>>((object)list);
		List<ItemDBInfo> list4 = ((IMapperBase)_mapper).Map<List<ItemDBInfo>>((object)list2);
		ItemInfoResponse itemInfoResponse = new ItemInfoResponse();
		itemInfoResponse.ItemInfo.AddRange((IEnumerable<ItemDBInfo>)list3);
		itemInfoResponse.ItemInfo.AddRange((IEnumerable<ItemDBInfo>)list4);
		return ResultUtil.CreateResult(itemInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult IdCardPresetInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		IdCardPresetInfoResponse idCardPresetInfoResponse = new IdCardPresetInfoResponse();
		List<IdCardPresetInfoDao> list = _db.Queryable<IdCardPresetInfoDao>().Where((Expression<Func<IdCardPresetInfoDao, bool>>)((IdCardPresetInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (IdCardPresetInfoDao item in list)
		{
			idCardPresetInfoResponse.PresetInfo.Add(GameProfileService.ToPreset(item));
		}
		return ResultUtil.CreateResult(idCardPresetInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult RootSortIdInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		RootSortIdInfoResponse rootSortIdInfoResponse = new RootSortIdInfoResponse();
		List<RootSortIdInfoDao> list = _db.Queryable<RootSortIdInfoDao>().Where((Expression<Func<RootSortIdInfoDao, bool>>)((RootSortIdInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (RootSortIdInfoDao item in list)
		{
			rootSortIdInfoResponse.RootSortInfo.Add(new RootSortIdInfo
			{
				Type = item.Type,
				Id = item.Id,
				SortId = item.SortId
			});
		}
		return ResultUtil.CreateResult(rootSortIdInfoResponse);
	}
}
