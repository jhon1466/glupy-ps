using System;
using System.Linq.Expressions;
using AutoMapper;
using Bd2.Server.Common.Enums;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.DAO.Game;
using Bd2.Server.iServices;
using EasyTool;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace Bd2.Server.Services;

public class ActionService : IActionService
{
	private readonly ILogger<ActionService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public ActionService(ILogger<ActionService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_mapper = mapper;
		_db = db;
		_logger = logger;
	}

	private void AddFreeJewelry(int count, string uid)
	{
		_db.Updateable<UserInfoDao>().SetColumns((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.FreeJewelry == x.FreeJewelry + (long)count)).Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == long.Parse(uid)))
			.ExecuteCommand();
		_logger.LogInformation("Add FreeJewelry {}", uid);
	}

	private void AddGold(int count, string uid)
	{
		_db.Updateable<UserInfoDao>().SetColumns((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.Gold == x.Gold + (long)count)).Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == long.Parse(uid)))
			.ExecuteCommand();
	}

	private void AddBonusHuntingAP(int count, string uid)
	{
		_db.Updateable<UserInfoDao>().SetColumns((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.BonusHuntingAp == x.BonusHuntingAp + count)).Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == long.Parse(uid)))
			.ExecuteCommand();
	}

	private void AddTorchLightAP(int count, string uid)
	{
		_db.Updateable<UserInfoDao>().SetColumns((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.TorchLightAp == x.TorchLightAp + count)).Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == long.Parse(uid)))
			.ExecuteCommand();
	}

	public ItemDBInfo SendItemToUser(int itemId, int type, int count, string uid)
	{
		switch ((ItemType)type)
		{
		case ItemType.FreeJewelry:
			AddFreeJewelry(count, uid);
			break;
		case ItemType.Gold:
			AddGold(count, uid);
			break;
		case ItemType.BonusHuntingAP:
			AddBonusHuntingAP(count, uid);
			break;
		case ItemType.TorchLightAP:
			AddTorchLightAP(count, uid);
			break;
		}
		return new ItemDBInfo
		{
			Type = type,
			Count = count
		};
	}

	public ItemDBInfo SendItemToBag(int itemId, int type, int count, string uid)
	{
		_logger.LogWarning("发送道具 {} {} {}", type, itemId, count);
		if (type == (int)ItemType.CookingRecipe)
		{
			return Bd2.Server.Common.Managers.InventoryOps.Grant(_db, long.Parse(uid), type, itemId, count);
		}
		InventoryItemResolution inventoryItemResolution = InventoryItemResolver.Resolve(type, itemId);
		if (!inventoryItemResolution.IsValid || inventoryItemResolution.Category == InventoryItemCategory.BossCostume || (type == 11 && inventoryItemResolution.Category != InventoryItemCategory.PlayerCostume))
		{
			_logger.LogError("拒绝写入无效或不可作为玩家背包物品的数据: type={Type}, id={Id}, category={Category}", type, itemId, inventoryItemResolution.Category);
			return new ItemDBInfo
			{
				Type = type,
				Id = itemId,
				Count = 0
			};
		}
		bool flag;
		switch ((ItemType)type)
		{
		case ItemType.Food:
		case ItemType.Resource:
		case ItemType.RandomBox:
		case ItemType.QuestItem:
		case ItemType.UseItem:
		case ItemType.MyRoomNormalItem:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			ItemInfoDao itemInfoDao = _db.Queryable<ItemInfoDao>().First((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.Id == itemId && x.Type == type && x.Uid == long.Parse(uid)));
			if (itemInfoDao == null)
			{
				itemInfoDao = new ItemInfoDao
				{
					Uid = long.Parse(uid),
					Id = itemId,
					Type = type,
					Count = count,
					TimeValue = TimerUtil.GetCurrentTimestamp()
				};
				itemInfoDao.InvenIndex = _db.Insertable<ItemInfoDao>(itemInfoDao).ExecuteReturnIdentity();
			}
			else
			{
				itemInfoDao.Count += count;
				_db.Updateable<ItemInfoDao>(itemInfoDao).ExecuteCommand();
				itemInfoDao.Count = count;
			}
			return ((IMapperBase)_mapper).Map<ItemDBInfo>((object)itemInfoDao);
		}
		ItemSpecialInfoDao itemSpecialInfoDao = new ItemSpecialInfoDao
		{
			Uid = long.Parse(uid),
			Id = itemId,
			Type = type,
			Count = count,
			ExpiryTime = 0L
		};
		ItemSpecialInfoDao itemSpecialInfoDao2 = _db.Insertable<ItemSpecialInfoDao>(itemSpecialInfoDao).ExecuteReturnEntity();
		return ((IMapperBase)_mapper).Map<ItemDBInfo>((object)itemSpecialInfoDao2);
	}
}
