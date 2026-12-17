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
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using EasyTool;
using Google.Protobuf.Collections;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameTalentServer : IGameTalentServer
{
	private readonly ILogger<GameTalentServer> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	private readonly IActionService _actionService;

	public GameTalentServer(ISqlSugarClient db, ILogger<GameTalentServer> logger, IMapper mapper, IActionService actionService)
	{
		_mapper = mapper;
		_db = db;
		_logger = logger;
		_actionService = actionService;
	}

	public async Task<GameActionResult> TalentSkillUse(TalentSkillUseRequest req, string uid)
	{
		try
		{
			CharInfoDao charInfoDao = OwnChar(uid, req.InvenIndex);
			await Task.CompletedTask;
			if (charInfoDao == null)
			{
				_logger.LogWarning("TalentSkillUse: char InvenIndex={Idx} not found (uid={Uid}), no-op", req.InvenIndex, uid);
				return ResultUtil.CreateResult(new TalentSkillUseResponse
				{
					IsSuccess = true
				});
			}
			CharTable charData = CharManager.GetCharData(charInfoDao.Id);
			TalentTable talentTable = ((charData == null) ? null : TalentManager.GetTalent(charData.TalentId));
			TalentGrowthTable talentGrowthTable = ((talentTable == null) ? null : TalentManager.GetTalentGrowth(talentTable.GrowthGroupId, charInfoDao.TalentLevel));
			TalentSkillTable talentSkillTable = ((talentTable == null) ? null : TalentManager.GetTalentSkill(talentTable.TalentSkillGroupId, charInfoDao.TalentLevel));
			if (talentGrowthTable == null || talentSkillTable == null || talentSkillTable.ValueList == null || talentSkillTable.ValueList.Count < 2)
			{
				_logger.LogWarning("TalentSkillUse: design data missing for char {CharId} (uid={Uid}), no-op", charInfoDao.Id, uid);
				return ResultUtil.CreateResult(new TalentSkillUseResponse
				{
					IsSuccess = true
				});
			}
			float num = talentSkillTable.ValueList[1];
			TalentSkillDBInfo talentSkillInfo = new TalentSkillDBInfo
			{
				GroupId = talentSkillTable.GroupId,
				EndTime = TimestampUtil.ConvertToTimestamp(DateTime.Now.AddSeconds(num))
			};
			TalentSkillUseResponse talentSkillUseResponse = new TalentSkillUseResponse
			{
				TalentSkillInfo = talentSkillInfo,
				IsSuccess = true
			};
			int num2 = charInfoDao.TalentExp + talentSkillTable.GetExp;
			if (num2 >= talentGrowthTable.NeedExp)
			{
				talentSkillUseResponse.AddTalentExp = talentGrowthTable.NeedExp - charInfoDao.TalentExp;
				charInfoDao.TalentExp = talentGrowthTable.NeedExp;
			}
			else
			{
				charInfoDao.TalentExp = num2;
				talentSkillUseResponse.AddTalentExp = talentSkillTable.GetExp;
			}
			await _db.Updateable<CharInfoDao>(charInfoDao).ExecuteCommandAsync();
			return ResultUtil.CreateResult(talentSkillUseResponse);
		}
		catch (Exception exception)
		{
			_logger.LogWarning(exception, "TalentSkillUse failed (uid={Uid}), returning no-op success", uid);
			return ResultUtil.CreateResult(new TalentSkillUseResponse
			{
				IsSuccess = true
			});
		}
	}

	private CharInfoDao OwnChar(string uid, long invenIndex)
	{
		long u = long.Parse(uid);
		return _db.Queryable<CharInfoDao>().First(x => x.Uid == u && x.InvenIndex == invenIndex);
	}

	private static int ExpCap(TalentTable talent, int level)
	{
		int sum = 0;
		for (int i = 1; i <= level; i++)
		{
			sum += TalentManager.GetTalentGrowth(talent.GrowthGroupId, i)?.NeedExp ?? 0;
		}
		return sum;
	}

	// Subir talento: hay que tener la experiencia del nivel actual llena, no pasar del máximo y pagar growthItem*.
	public async Task<GameActionResult> TalentSkillUpgrade(TalentSkillUpgradeRequest req, string uid)
	{
		await Task.CompletedTask;
		CharInfoDao ch = OwnChar(uid, req.InvenIndex);
		CharTable data = ch == null ? null : CharManager.GetCharData(ch.Id);
		TalentTable talent = data == null ? null : TalentManager.GetTalent(data.TalentId);
		TalentGrowthTable row = talent == null ? null : TalentManager.GetTalentGrowth(talent.GrowthGroupId, ch.TalentLevel);
		if (row == null || ch.TalentLevel >= talent.MaxLevel || ch.TalentExp < ExpCap(talent, ch.TalentLevel))
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		InventoryOps.SpendResult paid = InventoryOps.SpendAll(_db, long.Parse(uid), InventoryOps.Costs(row.GrowthItemType, row.GrowthItemId, row.GrowthItemCount));
		if (!paid.Ok)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		ch.TalentLevel++;
		_db.Updateable(ch).ExecuteCommand();
		TalentSkillUpgradeResponse r = new TalentSkillUpgradeResponse();
		r.ItemInfo.AddRange(paid.Changed);
		return ResultUtil.CreateResult(r);
	}

	public async Task<GameActionResult> EquipMaking(EquipMakingRequest req, string uid)
	{
		CharInfoDao charInfoDao = OwnChar(uid, req.InvenIndex);
		EquipmentMakingTable making = EquipmentManager.GetEquipmentMakingTableById(req.MakingId);
		TalentTable talent = charInfoDao == null ? null : TalentManager.GetTalent(CharManager.GetCharData(charInfoDao.Id)?.TalentId ?? 0);
		if (talent == null || making == null || req.MakingCount <= 0 || charInfoDao.TalentLevel < making.TalentLevel
			|| !InventoryOps.SpendAll(_db, long.Parse(uid), InventoryOps.Costs(making.MaterialItemType, making.MaterialItemId, making.MaterialItemCount, req.MakingCount)).Ok)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		int needExp = ExpCap(talent, charInfoDao.TalentLevel);
		TalentSkillTable talentSkillTable = TalentManager.GetTalentSkill(talent.TalentSkillGroupId, charInfoDao.TalentLevel);
		List<EquipmentTable> randomEquipmentList = Bd2.Server.Common.Utils.RandomUtil.GetRandomEquipmentList(RewardManager.GetRewardGroupTableByRandomBoxId(EquipmentManager.GetEquipmentMakingTableById(req.MakingId).ResultItemId), req.MakingCount);
		List<EquipDBInfo> equipDbInfos = new List<EquipDBInfo>();
		foreach (EquipmentTable item in randomEquipmentList)
		{
			EquipBaseInfo equipBaseInfo = new EquipBaseInfo();
			EquipInfoDao equipInfoDao = new EquipInfoDao
			{
				Uid = long.Parse(uid),
				Id = item.Id,
				Rank = "[0, 0, 0]",
				SlotType = item.SlotType
			};
			equipBaseInfo.Id = equipInfoDao.Id;
			equipBaseInfo.Rank.AddRange((IEnumerable<int>)new int[3]);
			RepeatedField<EquipOptionInfo> val = new RepeatedField<EquipOptionInfo>();
			foreach (int item2 in item.MainOptionGroupId)
			{
				EquipmentOptionTable randomEquipmentOptions = EquipmentManager.GetRandomEquipmentOptions(item2);
				EquipOptionInfo equipOptionInfo = new EquipOptionInfo
				{
					GroupId = randomEquipmentOptions.GroupId,
					Id = randomEquipmentOptions.Id
				};
				val.Add(equipOptionInfo);
			}
			equipBaseInfo.MainOption.AddRange((IEnumerable<EquipOptionInfo>)val);
			equipInfoDao.MainOption = JsonConvert.SerializeObject((object)val);
			foreach (int item3 in item.PrivateUniqueOptionGroupId)
			{
				EquipmentOptionTable randomEquipmentOptions2 = EquipmentManager.GetRandomEquipmentOptions(item3);
				EquipOptionInfo privateOption = new EquipOptionInfo
				{
					GroupId = randomEquipmentOptions2.GroupId,
					Id = randomEquipmentOptions2.Id
				};
				equipBaseInfo.PrivateOption = privateOption;
			}
			string text = JsonConvert.SerializeObject((object)equipBaseInfo.PrivateOption);
			if (text != "null")
			{
				equipInfoDao.PrivateOption = text;
			}
			int num2 = await _db.Insertable<EquipInfoDao>(equipInfoDao).ExecuteReturnIdentityAsync();
			equipDbInfos.Add(new EquipDBInfo
			{
				InvenIndex = num2,
				BaseInfo = equipBaseInfo
			});
		}
		EquipMakingResponse equipMakingResponse = new EquipMakingResponse();
		int num3 = charInfoDao.TalentExp + talentSkillTable.GetExp * req.MakingCount;
		if (num3 >= needExp)
		{
			equipMakingResponse.AddTalentExp = needExp - charInfoDao.TalentExp;
			charInfoDao.TalentExp = needExp;
		}
		else
		{
			charInfoDao.TalentExp = num3;
			equipMakingResponse.AddTalentExp = talentSkillTable.GetExp * req.MakingCount;
		}
		equipMakingResponse.EquipInfo.AddRange((IEnumerable<EquipDBInfo>)equipDbInfos);
		await _db.Updateable<CharInfoDao>(charInfoDao).ExecuteCommandAsync();
		return ResultUtil.CreateResult(equipMakingResponse);
	}

	public async Task<GameActionResult> Alchemy(AlchemyRequest req, string uid)
	{
		CharInfoDao charInfoDao = OwnChar(uid, req.InvenIndex);
		AlchemyTable alchemyTableById = TalentManager.GetAlchemyTableById(req.AlchemyId);
		TalentTable talent = charInfoDao == null ? null : TalentManager.GetTalent(CharManager.GetCharData(charInfoDao.Id)?.TalentId ?? 0);
		if (talent == null || alchemyTableById == null || req.AlchemyCount <= 0 || charInfoDao.TalentLevel < alchemyTableById.TalentLevel
			|| !InventoryOps.SpendAll(_db, long.Parse(uid), InventoryOps.Costs(alchemyTableById.MaterialItemType, alchemyTableById.MaterialItemId, alchemyTableById.MaterialItemCount, req.AlchemyCount)).Ok)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		int num2 = ExpCap(talent, charInfoDao.TalentLevel);
		TalentSkillTable talentSkill = TalentManager.GetTalentSkill(talent.TalentSkillGroupId, charInfoDao.TalentLevel);
		ItemDBInfo itemDBInfo = _actionService.SendItemToBag(alchemyTableById.ResultItemId, alchemyTableById.ResultItemType, alchemyTableById.ResultItemCount * req.AlchemyCount, uid);
		AlchemyResponse alchemyResponse = new AlchemyResponse();
		int num3 = charInfoDao.TalentExp + talentSkill.GetExp * req.AlchemyCount;
		if (num3 >= num2)
		{
			alchemyResponse.AddTalentExp = num2 - charInfoDao.TalentExp;
			charInfoDao.TalentExp = num2;
		}
		else
		{
			charInfoDao.TalentExp = num3;
			alchemyResponse.AddTalentExp = talentSkill.GetExp * req.AlchemyCount;
		}
		alchemyResponse.ItemInfo.Add(itemDBInfo);
		await _db.Updateable<CharInfoDao>(charInfoDao).ExecuteCommandAsync();
		return ResultUtil.CreateResult(alchemyResponse);
	}

	public async Task<GameActionResult> AlchemyBatch(AlchemyBatchRequest req, string uid)
	{
		CharInfoDao charInfoDao = OwnChar(uid, req.InvenIndex);
		AlchemyTable alchemyTableById = TalentManager.GetAlchemyTableById(req.AlchemyId);
		TalentTable talent = charInfoDao == null ? null : TalentManager.GetTalent(CharManager.GetCharData(charInfoDao.Id)?.TalentId ?? 0);
		if (talent == null || alchemyTableById == null || req.AlchemyCount <= 0 || charInfoDao.TalentLevel < alchemyTableById.TalentLevel
			|| !InventoryOps.SpendAll(_db, long.Parse(uid), InventoryOps.Costs(alchemyTableById.MaterialItemType, alchemyTableById.MaterialItemId, alchemyTableById.MaterialItemCount, req.AlchemyCount)).Ok)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		int num2 = ExpCap(talent, charInfoDao.TalentLevel);
		TalentSkillTable talentSkill = TalentManager.GetTalentSkill(talent.TalentSkillGroupId, charInfoDao.TalentLevel);
		ItemDBInfo itemDBInfo = _actionService.SendItemToBag(alchemyTableById.ResultItemId, alchemyTableById.ResultItemType, alchemyTableById.ResultItemCount * req.AlchemyCount, uid);
		AlchemyBatchResponse alchemyBatchResponse = new AlchemyBatchResponse();
		int num3 = charInfoDao.TalentExp + talentSkill.GetExp * req.AlchemyCount;
		if (num3 >= num2)
		{
			alchemyBatchResponse.AddTalentExp = num2 - charInfoDao.TalentExp;
			charInfoDao.TalentExp = num2;
		}
		else
		{
			charInfoDao.TalentExp = num3;
			alchemyBatchResponse.AddTalentExp = talentSkill.GetExp * req.AlchemyCount;
		}
		alchemyBatchResponse.ItemInfo.Add(itemDBInfo);
		await _db.Updateable<CharInfoDao>(charInfoDao).ExecuteCommandAsync();
		return ResultUtil.CreateResult(alchemyBatchResponse);
	}

	private void BuyItem(List<ItemDBInfo> items)
	{
		foreach (ItemDBInfo item in items)
		{
			_db.Updateable<ItemInfoDao>().SetColumns((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.Count == x.Count - item.Count)).Where((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.InvenIndex == item.InvenIndex))
				.ExecuteCommand();
		}
	}
}
