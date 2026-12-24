using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.Common.Managers;
using System.Linq;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading.Tasks;
using AutoMapper;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices.Game;
using Google.Protobuf.Collections;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace Bd2.Server.Controllers.Game;

[ApiController]
[Authorize]
[Route("Game/[Action]")]
public class UserActionController : ControllerBase
{
	private readonly ILogger<UserActionController> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IGameUserService _gameUserService;

	private readonly IMapper _mapper;

	public UserActionController(ILogger<UserActionController> logger, ISqlSugarClient db, IGameUserService gameUserService, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_gameUserService = gameUserService;
		_mapper = mapper;
	}

	[HttpPut]
	public GameActionResult UpdateAgeGate([FromBody] string data)
	{
		UpdateAgeGateRequest updateAgeGateRequest = ProtoUtil.Deserialize<UpdateAgeGateRequest>(data);
		long uid = long.Parse(User.FindFirst("user").Value);
		AgeGateInfoDao ageGateInfoDao = new AgeGateInfoDao
		{
			Uid = uid,
			IsJp = (updateAgeGateRequest.IsJp ? 1 : 0),
			Year = updateAgeGateRequest.Year,
			Month = updateAgeGateRequest.Month,
			Day = updateAgeGateRequest.Day
		};
		if (_db.Queryable<AgeGateInfoDao>().Any((Expression<Func<AgeGateInfoDao, bool>>)((AgeGateInfoDao x) => x.Uid == uid)))
		{
			_db.Updateable<AgeGateInfoDao>(ageGateInfoDao).ExecuteCommand();
		}
		else
		{
			_db.Insertable<AgeGateInfoDao>(ageGateInfoDao).ExecuteCommand();
		}
		_logger.LogInformation("UpdateAgeGate: uid={Uid}, isJp={IsJp}, date={Year:D4}-{Month:D2}-{Day:D2}", uid, updateAgeGateRequest.IsJp, updateAgeGateRequest.Year, updateAgeGateRequest.Month, updateAgeGateRequest.Day);
		return ResultUtil.CreateResult(new UpdateAgeGateResponse());
	}

	[HttpPut]
	public GameActionResult PackBuy([FromBody] string data)
	{
		PackBuyRequest packBuyRequest = ProtoUtil.Deserialize<PackBuyRequest>(data);
		// El juego lo manda al entrar por cada capítulo que le toca y no tiene: hay que guardarlo.
		if (Bd2.Server.Common.Managers.PackManager.Get(packBuyRequest.PackId) == null) return ResultUtil.CreateErrorResult(-1);
		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		Bd2.Server.Common.Managers.PackProgress.Open(_db, long.Parse(User.FindFirst("user").Value), packBuyRequest.PackId, bundle);
		return ResultUtil.CreateResult(new PackBuyResponse
		{
			PackInfo = new PackDBInfo
			{
				Id = packBuyRequest.PackId
			},
			RewardInfoBundle = bundle
		});
	}

	[HttpPut]
	public async Task<GameActionResult> UserPortraitChange([FromBody] string data)
	{
		UserPortraitChangeRequest req = ProtoUtil.Deserialize<UserPortraitChangeRequest>(data);
		return await _gameUserService.UserPortraitChange(req, User.FindFirst("user").Value);
	}

	[HttpPut]
	public async Task<GameActionResult> TutorialClear([FromBody] string data)
	{
		TutorialClearRequest tutorial = ProtoUtil.Deserialize<TutorialClearRequest>(data);
		return await _gameUserService.TutorialClear(tutorial, User.FindFirst("user").Value);
	}

	[HttpPut]
	public GameActionResult Cooking([FromBody] string data)
	{
		// Cocinar una receta conocida: gasta sus ingredientes por cada plato, da el plato y experiencia de talento.
		CookingRequest req = ProtoUtil.Deserialize<CookingRequest>(data);
		long uid = long.Parse(User.FindFirst("user").Value);
		int times = Math.Max(1, req.CookingCount);
		CharInfoDao ch = _db.Queryable<CharInfoDao>().First(x => x.Uid == uid && x.InvenIndex == req.InvenIndex);
		CookingLogic.GrantStarterRecipes(_db, uid);
		Bd2.Server.Common.Proto.Design.common.CookingTable recipe = CookingLogic.Recipes().FirstOrDefault(x => x.Id == req.RecipeId);
		if (ch == null || recipe == null || ch.TalentLevel < recipe.TalentLevel || !CookingLogic.Known(_db, uid).Contains(recipe.Id))
			return ResultUtil.CreateErrorResult(-1);
		InventoryOps.SpendResult paid = InventoryOps.SpendAll(_db, uid, CookingLogic.Materials(recipe, times));
		if (!paid.Ok) return ResultUtil.CreateErrorResult(-1);
		CookingResponse res = new CookingResponse();
		res.ItemInfo.Add(InventoryOps.Grant(_db, uid, CookingLogic.FoodType, recipe.ResultItemId, recipe.ResultItemCount * times));
		res.AddTalentExp = CookingLogic.AddTalentExp(_db, ch, times);
		return ResultUtil.CreateResult(res);
	}

	[HttpPut]
	public GameActionResult TrapDamage([FromBody] string data)
	{
		TrapDamageRequest trapDamageRequest = ProtoUtil.Deserialize<TrapDamageRequest>(data);
		long uid = long.Parse(User.FindFirst("user").Value);
		List<CharInfoDao> list = _db.Queryable<CharInfoDao>().Where((Expression<Func<CharInfoDao, bool>>)((CharInfoDao x) => x.Uid == uid)).ToList();
		TrapDamageResponse trapDamageResponse = new TrapDamageResponse();
		trapDamageResponse.CharInfo.AddRange((IEnumerable<CharDBInfo>)((IMapperBase)_mapper).Map<List<CharDBInfo>>((object)list));
		_logger.LogInformation("TrapDamage: trapId={TrapId}, charCount={Count}", trapDamageRequest.TrapId, list.Count);
		return ResultUtil.CreateResult(trapDamageResponse);
	}

	[HttpPut]
	public GameActionResult CharImmortal([FromBody] string data)
	{
		CharImmortalRequest charImmortalRequest = ProtoUtil.Deserialize<CharImmortalRequest>(data);
		List<CharInfoDao> list = Revive(charImmortalRequest.InvenIndex);
		CharImmortalResponse charImmortalResponse = new CharImmortalResponse();
		charImmortalResponse.CharInfo.AddRange((IEnumerable<CharDBInfo>)((IMapperBase)_mapper).Map<List<CharDBInfo>>((object)list));
		return ResultUtil.CreateResult(charImmortalResponse);
	}

	// Comer: solo comida (tipo 5) que tengas; se gasta y cura los puntos de su tabla sin pasar del máximo.
	private bool SpendFood(long uid, IEnumerable<ItemDBInfo> items)
	{
		List<ItemDBInfo> list = items.ToList();
		List<FoodTable> foods = Bd2.Server.Common.DB.DesignCache.Get("FoodTable", FoodTable.Parser);
		foreach (ItemDBInfo it in list)
		{
			int id = it.Id;
			if (id == 0 && it.InvenIndex > 0)
			{
				id = _db.Queryable<ItemInfoDao>().First(x => x.Uid == uid && x.InvenIndex == it.InvenIndex)?.Id ?? 0;
			}
			if (!foods.Any(f => f.Id == id))
			{
				return false;
			}
			it.Id = id;
			it.Type = 5;
		}
		return list.Count > 0 && InventoryOps.SpendDeclared(_db, uid, list).Ok;
	}

	private List<CharInfoDao> Revive(IEnumerable<long> ids)
	{
		long uid = long.Parse(User.FindFirst("user").Value);
		List<long> wanted = ids.ToList();
		List<CharInfoDao> list = _db.Queryable<CharInfoDao>().Where(x => x.Uid == uid && wanted.Contains(x.InvenIndex)).ToList();
		list.ForEach(ch => CharHp.Fill(_db, ch));
		return list;
	}

	private void Heal(CharInfoDao ch, IEnumerable<ItemDBInfo> foods)
	{
		long points = foods.Sum(f => CharHp.FoodPoints(_db, ch, f.Id) * f.Count);
		CharHp.Save(_db, ch.Uid, ch.InvenIndex, ch.Hp + points);
		ch.Hp = Math.Min(ch.Hp + points, CharHp.Max(_db, ch));
	}

	[HttpPut]
	public GameActionResult EatFood([FromBody] string data)
	{
		EatFoodRequest request = ProtoUtil.Deserialize<EatFoodRequest>(data);
		long uid = long.Parse(User.FindFirst("user").Value);
		CharInfoDao charInfoDao = _db.Queryable<CharInfoDao>().First(x => x.Uid == uid && x.InvenIndex == request.InvenIndex);
		if (charInfoDao == null || !SpendFood(uid, request.ItemInfo))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		Heal(charInfoDao, request.ItemInfo);
		EatFoodResponse eatFoodResponse = new EatFoodResponse();
		eatFoodResponse.CharInfo.Add(((IMapperBase)_mapper).Map<CharDBInfo>((object)charInfoDao));
		return ResultUtil.CreateResult(eatFoodResponse);
	}

	[HttpPut]
	public GameActionResult EatFoodAuto([FromBody] string data)
	{
		EatFoodAutoRequest eatFoodAutoRequest = ProtoUtil.Deserialize<EatFoodAutoRequest>(data);
		long uid = long.Parse(User.FindFirst("user").Value);
		List<EatFoodAutoResponse.Types.RecoveryCharInfo> list = new List<EatFoodAutoResponse.Types.RecoveryCharInfo>();
		foreach (EatFoodAutoRequest.Types.FoodUseInfo foodUseInfo in eatFoodAutoRequest.EatFoodInfo)
		{
			CharInfoDao charInfoDao = _db.Queryable<CharInfoDao>().First(x => x.Uid == uid && x.InvenIndex == foodUseInfo.InvenIndex);
			if (charInfoDao == null || (foodUseInfo.ItemInfo.Count > 0 && !SpendFood(uid, foodUseInfo.ItemInfo)))
			{
				return ResultUtil.CreateErrorResult(-1);
			}
			Heal(charInfoDao, foodUseInfo.ItemInfo);
			list.Add(new EatFoodAutoResponse.Types.RecoveryCharInfo
			{
				CharInvenIndex = charInfoDao.InvenIndex,
				Hp = charInfoDao.Hp
			});
		}
		EatFoodAutoResponse eatFoodAutoResponse = new EatFoodAutoResponse();
		eatFoodAutoResponse.RecoveryCharInfo.AddRange((IEnumerable<EatFoodAutoResponse.Types.RecoveryCharInfo>)list);
		return ResultUtil.CreateResult(eatFoodAutoResponse);
	}

	[HttpPut]
	public GameActionResult InnOpen()
	{
		return ResultUtil.CreateResult(new InnOpenResponse
		{
			ReputationState = 1
		});
	}

	[HttpPut]
	public GameActionResult CharAllRevival([FromBody] string data)
	{
		CharAllRevivalRequest charAllRevivalRequest = ProtoUtil.Deserialize<CharAllRevivalRequest>(data);
		List<CharInfoDao> list = Revive(charAllRevivalRequest.CharIndex);
		CharAllRevivalResponse charAllRevivalResponse = new CharAllRevivalResponse();
		charAllRevivalResponse.CharInfo.AddRange((IEnumerable<CharDBInfo>)((IMapperBase)_mapper).Map<List<CharDBInfo>>((object)list));
		return ResultUtil.CreateResult(charAllRevivalResponse);
	}

	[HttpPut]
	public async Task<GameActionResult> UseRandomBox([FromBody] string data)
	{
		UseRandomBoxRequest req = ProtoUtil.Deserialize<UseRandomBoxRequest>(data);
		return await _gameUserService.UseRandomBox(req, User.FindFirst("user").Value);
	}

	[HttpPut]
	public async Task<GameActionResult> MailOpen([FromBody] string data)
	{
		MailOpenRequest req = ProtoUtil.Deserialize<MailOpenRequest>(data);
		return await _gameUserService.MailOpen(req, User.FindFirst("user").Value);
	}
}
