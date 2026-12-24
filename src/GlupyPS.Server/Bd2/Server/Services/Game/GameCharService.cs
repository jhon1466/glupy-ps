using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using AutoMapper;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices.Game;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameCharService : IGameCharService
{
	private readonly ILogger<GameCharService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameCharService(ISqlSugarClient db, ILogger<GameCharService> logger, IMapper mapper)
	{
		_mapper = mapper;
		_db = db;
		_logger = logger;
	}

	private static GameActionResult Fail()
	{
		return ResultUtil.CreateErrorResult(-1);
	}

	private CharInfoDao OwnChar(long uid, long invenIndex)
	{
		return _db.Queryable<CharInfoDao>().First(x => x.Uid == uid && x.InvenIndex == invenIndex);
	}

	private static Bd2.Server.Common.Proto.Design.common.CharGrowthTable Growth(int id)
	{
		return Bd2.Server.Common.DB.DesignCache.Get("CharGrowthTable", Bd2.Server.Common.Proto.Design.common.CharGrowthTable.Parser).FirstOrDefault(x => x.Id == id);
	}

	// Subir de nivel: la experiencia sale del valor (magicValue) de cada agua bendita usada; se cobra lo que usa
	// el cliente (agua y oro si lo incluye) y el nivel no pasa del máximo de su crecimiento.
	public async Task<GameActionResult> CharLevelUp(CharLevelUpRequest charLevelUp, string uid)
	{
		await Task.CompletedTask;
		long u = long.Parse(uid);
		CharInfoDao ch = OwnChar(u, charLevelUp.InvenIndex);
		CharTable charData = ch == null ? null : CharManager.GetCharData(ch.Id);
		if (charData == null)
		{
			return Fail();
		}
		List<ResourceTable> resources = Bd2.Server.Common.DB.DesignCache.Get("ResourceTable", ResourceTable.Parser);
		int exp = 0;
		foreach (ItemDBInfo item in charLevelUp.HolyWaterInfo)
		{
			int id = item.Id;
			if (id == 0 && item.InvenIndex > 0)
			{
				id = _db.Queryable<ItemInfoDao>().First(x => x.Uid == u && x.InvenIndex == item.InvenIndex)?.Id ?? 0;
			}
			int value = resources.FirstOrDefault(x => x.Id == id)?.MagicValue ?? 0;
			exp += value * item.Count;
		}
		var growth = Growth(charData.CharGrowthId);
		int maxLevel = growth?.MaxLevel ?? int.MaxValue;
		if (exp <= 0 || ch.Level >= maxLevel)
		{
			return Fail();
		}
		InventoryOps.SpendResult paid = InventoryOps.SpendDeclared(_db, u, charLevelUp.HolyWaterInfo.Select(x => new ItemDBInfo { InvenIndex = x.InvenIndex, Id = x.Id, Type = x.Type == 0 ? 8 : x.Type, Count = x.Count }));
		if (!paid.Ok)
		{
			return Fail();
		}
		CharInfoDao levelUp = CharManager.CharLevelUp(ch, charData.CharGrowthId, exp);
		if (levelUp.Level >= maxLevel)
		{
			levelUp.Level = maxLevel;
			levelUp.Exp = 0;
		}
		levelUp.Hp = CharHp.Max(_db, levelUp);
		_db.Updateable(levelUp).ExecuteCommand();
		return ResultUtil.CreateResult(new CharLevelUpResponse
		{
			CharInfo = ((IMapperBase)_mapper).Map<CharDBInfo>((object)levelUp)
		});
	}

	// Ascender de clase: solo al nivel máximo y con los materiales de CharGrowthTable (classupItem*).
	public async Task<GameActionResult> CharClassUp(CharClassUpRequest charClassUp, string uid)
	{
		await Task.CompletedTask;
		long u = long.Parse(uid);
		CharInfoDao ch = OwnChar(u, charClassUp.InvenIndex);
		CharTable charData = ch == null ? null : CharManager.GetCharData(ch.Id);
		var growth = charData == null ? null : Growth(charData.CharGrowthId);
		if (charData == null || charData.NextCharId == 0 || CharManager.GetCharData(charData.NextCharId) == null || growth == null || ch.Level < growth.MaxLevel)
		{
			return Fail();
		}
		InventoryOps.SpendResult paid = InventoryOps.SpendAll(_db, u, InventoryOps.Costs(growth.ClassupItemType, growth.ClassupItemId, growth.ClassupItemCount));
		if (!paid.Ok)
		{
			return Fail();
		}
		ch.Id = charData.NextCharId;
		ch.Hp = CharHp.Max(_db, ch);
		_db.Updateable(ch).ExecuteCommand();
		return ResultUtil.CreateResult(new CharClassUpResponse
		{
			CharInfo = ((IMapperBase)_mapper).Map<CharDBInfo>((object)ch)
		});
	}

	public async Task<GameActionResult> CostumeUse(CostumeUseRequest use, string uid)
	{
		foreach (CostumeUseInfo costumeUseInfo in use.CostumeUseInfo)
		{
			await _db.Updateable<CostumeInfoDao>().SetColumns((Expression<Func<CostumeInfoDao, bool>>)((CostumeInfoDao x) => x.UseChar == (long?)null)).Where((Expression<Func<CostumeInfoDao, bool>>)((CostumeInfoDao x) => x.UseChar == (long?)costumeUseInfo.CharIndex))
				.ExecuteCommandAsync();
			await _db.Updateable<CostumeInfoDao>().SetColumns((Expression<Func<CostumeInfoDao, bool>>)((CostumeInfoDao x) => x.UseChar == (long?)costumeUseInfo.CharIndex)).Where((Expression<Func<CostumeInfoDao, bool>>)((CostumeInfoDao x) => x.InvenIndex == costumeUseInfo.CostumeIndex))
				.ExecuteCommandAsync();
			await _db.Updateable<CharInfoDao>().SetColumns((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.UseCostume == costumeUseInfo.CostumeIndex)).Where((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.InvenIndex == costumeUseInfo.CharIndex))
				.ExecuteCommandAsync();
		}
		return ResultUtil.CreateResult(new CostumeUseResponse());
	}

	// Activar nodos de potencial del traje: coste de CostumeNodeTable y requisito de nodos previos.
	public async Task<GameActionResult> CostumeNodeActivation(CostumeNodeActivationRequest open, string uid)
	{
		await Task.CompletedTask;
		long u = long.Parse(uid);
		CostumeInfoDao costume = _db.Queryable<CostumeInfoDao>().First(x => x.Uid == u && x.InvenIndex == open.CostumeInvenIndex);
		if (costume == null)
		{
			return Fail();
		}
		List<int> active = string.IsNullOrEmpty(costume.PotentialId) ? new List<int>() : (JsonConvert.DeserializeObject<List<int>>(costume.PotentialId) ?? new List<int>());
		List<CostumeNodeTable> nodes = Bd2.Server.Common.DB.DesignCache.Get("CostumeNodeTable", CostumeNodeTable.Parser).Where(x => x.GroupId == costume.Id).ToList();
		List<(int, int, long)> costs = new List<(int, int, long)>();
		List<int> adding = new List<int>();
		foreach (int id in open.Id.Distinct())
		{
			if (active.Contains(id))
			{
				continue;
			}
			CostumeNodeTable node = nodes.FirstOrDefault(x => x.Id == id);
			if (node == null && nodes.Count > 0)
			{
				return Fail();
			}
			if (node != null)
			{
				if (node.ConditionNodeId.Any(c => !active.Contains(c) && !adding.Contains(c) && !open.Id.Contains(c)))
				{
					return Fail();
				}
				costs.AddRange(InventoryOps.Costs(node.ActiveItemType, node.ActiveItemId, node.ActiveItemCount));
			}
			adding.Add(id);
		}
		if (adding.Count == 0)
		{
			return ResultUtil.CreateResult(new CostumeNodeActivationResponse());
		}
		// Si la tabla no tiene el traje, se cobra lo que declara el cliente.
		InventoryOps.SpendResult paid = nodes.Count > 0 ? InventoryOps.SpendAll(_db, u, costs) : InventoryOps.SpendDeclared(_db, u, open.ItemInfo);
		if (!paid.Ok)
		{
			return Fail();
		}
		active.AddRange(adding);
		costume.PotentialId = JsonConvert.SerializeObject(active);
		_db.Updateable(costume).ExecuteCommand();
		return ResultUtil.CreateResult(new CostumeNodeActivationResponse());
	}

	public async Task<GameActionResult> CostumePotentialConnect(CostumePotentialConnectRequest req, string uid)
	{
		List<CharInfoDao> charInfoDaos = new List<CharInfoDao>();
		foreach (CostumePotentialConnectInfo costumePotentialConnectInfo in req.CostumePotentialConnectInfo)
		{
			CharInfoDao charInfoDao = await _db.Queryable<CharInfoDao>().FirstAsync((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.InvenIndex == costumePotentialConnectInfo.InvenIndex));
			charInfoDao.ConnectPotentialCostume = costumePotentialConnectInfo.CostumeId;
			await _db.Updateable<CharInfoDao>(charInfoDao).ExecuteCommandAsync();
			charInfoDaos.Add(charInfoDao);
		}
		CostumePotentialConnectResponse costumePotentialConnectResponse = new CostumePotentialConnectResponse();
		costumePotentialConnectResponse.CharInfo.AddRange((IEnumerable<CharDBInfo>)((IMapperBase)_mapper).Map<List<CharDBInfo>>((object)charInfoDaos));
		return ResultUtil.CreateResult(costumePotentialConnectResponse);
	}

	public async Task<GameActionResult> CharImprintLevelUp(CharImprintLevelUpRequest req, string uid)
	{
		CharInfoDao charInfoDao = OwnChar(long.Parse(uid), req.CharInvenIndex);
		if (charInfoDao == null || !InventoryOps.SpendDeclared(_db, long.Parse(uid), req.ItemInfo).Ok)
		{
			return Fail();
		}
		CharAwakeInfoDao charAwakeInfoDao = await _db.Queryable<CharAwakeInfoDao>().FirstAsync((Expression<Func<CharAwakeInfoDao, bool>>)((CharAwakeInfoDao x) => x.OwnerIndex == long.Parse(uid) && x.UniqueCharId == charInfoDao.UniqueCharId));
		bool isNew = charAwakeInfoDao == null;
		if (isNew)
		{
			charAwakeInfoDao = new CharAwakeInfoDao
			{
				OwnerIndex = long.Parse(uid),
				UniqueCharId = charInfoDao.UniqueCharId
			};
		}
		foreach (CharImprintLevelUpInfo levelUpInfo in req.LevelUpInfo)
		{
			switch (levelUpInfo.Slot)
			{
			case 1:
				charAwakeInfoDao.ImprintSlot1Level = levelUpInfo.TargetLevel;
				break;
			case 2:
				charAwakeInfoDao.ImprintSlot2Level = levelUpInfo.TargetLevel;
				break;
			case 3:
				charAwakeInfoDao.ImprintSlot3Level = levelUpInfo.TargetLevel;
				break;
			}
		}
		if (isNew)
		{
			await _db.Insertable<CharAwakeInfoDao>(charAwakeInfoDao).ExecuteCommandAsync();
		}
		else
		{
			await _db.Updateable<CharAwakeInfoDao>(charAwakeInfoDao).ExecuteCommandAsync();
		}
		return ResultUtil.CreateResult(new CharImprintLevelUpResponse());
	}

	public async Task<GameActionResult> CharAwakeActive(CharAwakeActiveRequest req, string uid)
	{
		long u = long.Parse(uid);
		CharInfoDao charInfoDao = OwnChar(u, req.CharInvenIndex);
		if (charInfoDao == null || !InventoryOps.SpendDeclared(_db, u, req.ItemInfo).Ok)
		{
			return Fail();
		}
		CharAwakeInfoDao awake = await _db.Queryable<CharAwakeInfoDao>().FirstAsync(x => x.OwnerIndex == u && x.UniqueCharId == charInfoDao.UniqueCharId);
		if (awake == null)
		{
			await _db.Insertable(new CharAwakeInfoDao { OwnerIndex = u, UniqueCharId = charInfoDao.UniqueCharId, IsAwake = 1 }).ExecuteCommandAsync();
		}
		else
		{
			awake.IsAwake = 1;
			await _db.Updateable(awake).ExecuteCommandAsync();
		}
		return ResultUtil.CreateResult(new CharAwakeActiveResponse());
	}

	private void BuyItem(List<ItemDBInfo> items, long uid)
	{
		foreach (ItemDBInfo item in items)
		{
			if (item.Type == 4)
			{
				_db.Updateable<UserInfoDao>().SetColumns((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.Gold == x.Gold - (long)item.Count)).Where((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == uid))
					.ExecuteCommand();
			}
			else
			{
				_db.Updateable<ItemInfoDao>().SetColumns((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.Count == x.Count - item.Count)).Where((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.InvenIndex == item.InvenIndex))
					.ExecuteCommand();
			}
		}
	}
}
