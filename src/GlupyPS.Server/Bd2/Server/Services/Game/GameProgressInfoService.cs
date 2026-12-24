using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using AutoMapper;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using Google.Protobuf;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameProgressInfoService : IGameProgressInfoService, IBatchEndpointService
{
	private readonly ILogger<GameProgressInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameProgressInfoService(ILogger<GameProgressInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult QuestMaxClearInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		QuestMaxClearInfoResponse questMaxClearInfoResponse = new QuestMaxClearInfoResponse();
		List<QuestInfoDao> list = _db.Queryable<QuestInfoDao>().Where((Expression<Func<QuestInfoDao, bool>>)((QuestInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (QuestInfoDao item in list)
		{
			if (!string.IsNullOrEmpty(item.QuestClear))
			{
				List<int> list2 = JsonConvert.DeserializeObject<List<int>>(item.QuestClear);
				if (list2 != null && list2.Count > 0)
				{
					questMaxClearInfoResponse.MaxClearInfo.Add(new QuestMaxClearDBInfo
					{
						PackId = item.PackId,
						MaxClearId = list2.Max()
					});
				}
			}
		}
		return ResultUtil.CreateResult(questMaxClearInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult AchievementInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		AchievementInfoResponse achievementInfoResponse = new AchievementInfoResponse();
		Bd2.Server.Common.Managers.AchievementProgress.Repair(_db, uidLong);
		List<AchievementInfoDao> list = _db.Queryable<AchievementInfoDao>().Where((Expression<Func<AchievementInfoDao, bool>>)((AchievementInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (AchievementInfoDao item in list)
		{
			achievementInfoResponse.AchievementInfo.Add(new AchievementDBInfo
			{
				GroupId = item.GroupId,
				Value = item.Value,
				MaxClearId = item.MaxClearId,
				ContentsGroup = Bd2.Server.Common.Managers.AchievementProgress.ContentsGroup(item.GroupId)
			});
		}
		return ResultUtil.CreateResult(achievementInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult SeasonRewardInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		SeasonRewardInfoResponse seasonRewardInfoResponse = new SeasonRewardInfoResponse();
		List<SeasonRewardInfoDao> list = _db.Queryable<SeasonRewardInfoDao>().Where((Expression<Func<SeasonRewardInfoDao, bool>>)((SeasonRewardInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (SeasonRewardInfoDao item in list)
		{
			seasonRewardInfoResponse.RewardInfo.Add(new SeasonRewardDBInfo
			{
				PackId = item.PackId,
				Season = item.Season,
				IsRewardReceived = (item.IsRewardReceived == 1)
			});
		}
		return ResultUtil.CreateResult(seasonRewardInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult PassInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		PassInfoResponse passInfoResponse = new PassInfoResponse();
		List<PassInfoDao> list = _db.Queryable<PassInfoDao>().Where((Expression<Func<PassInfoDao, bool>>)((PassInfoDao x) => x.Uid == uidLong)).ToList();
		List<PassTable> source = DesignDbHelper.LoadFromCommon<PassTable>("PassTable", PassTable.Parser);
		List<PassLevelTable> source2 = DesignDbHelper.LoadFromCommon<PassLevelTable>("PassLevelTable", PassLevelTable.Parser);
		foreach (PassInfoDao dao in list)
		{
			passInfoResponse.PassInfo.Add(new PassDBInfo
			{
				Id = dao.PassId,
				Exp = dao.Exp,
				ActivePremium1 = (dao.IsPremium == 1)
			});
			PassTable pass = source.FirstOrDefault((PassTable x) => x.Id == dao.PassId);
			if (pass == null)
			{
				_logger.LogWarning("PassInfo: design pass not found, passId={PassId}", dao.PassId);
				continue;
			}
			HashSet<int> hashSet = ParseRewardIds(dao.NormalRewardReceived);
			HashSet<int> hashSet2 = ParseRewardIds(dao.PremiumRewardReceived);
			foreach (PassLevelTable item in from x in source2
				where x.GroupId == pass.PassLevelGroupId
				orderby x.Id
				select x)
			{
				if (item.BasicRewardId != 0 || item.Pass1RewardId != 0)
				{
					passInfoResponse.PassRewardInfo.Add(new PassRewardDBInfo
					{
						PassId = dao.PassId,
						Id = item.Id,
						Basic = (item.BasicRewardId != 0 && hashSet.Contains(item.Id)),
						Premium1 = hashSet2.Contains(item.Id)
					});
				}
			}
		}
		return ResultUtil.CreateResult(passInfoResponse);
	}

	private static HashSet<int> ParseRewardIds(string? value)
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

	[BatchEndpoint(null)]
	public GameActionResult MissionInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		Bd2.Server.Common.Managers.MissionTracker.Connect(_db, uidLong);
		MissionInfoResponse missionInfoResponse = new MissionInfoResponse
		{
			DailyMissionResetTime = ResetTimes.NextDaily(),
			WeeklyMissionResetTime = ResetTimes.NextWeekly()
		};
		foreach (var s in Bd2.Server.Common.Managers.MissionTracker.ClaimedSections(_db, uidLong))
		{
			missionInfoResponse.MissionSectionRewardInfo.Add(new MissionSectionRewardDBInfo { GroupType = s.groupType, Id = s.id });
		}
		// Progreso por misión (GroupType, GroupId, Id). IsComplete = recompensa ya cobrada.
		var claimed = _db.Queryable<MissionInfoDao>().Where(x => x.Uid == uidLong && x.IsReward == 1).ToList();
		foreach (MissionProgressDao p in _db.Queryable<MissionProgressDao>().Where(x => x.Uid == uidLong).ToList())
		{
			missionInfoResponse.MissionInfo.Add(new MissionDBInfo
			{
				GroupType = p.GroupType,
				GroupId = p.GroupId,
				Id = p.MissionId,
				Value = p.Value,
				IsComplete = claimed.Any(c => c.GroupId == p.GroupId && c.Value == p.MissionId)
			});
		}
		return ResultUtil.CreateResult(missionInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult NoticeInfo(string data, string uid)
	{
		List<NoticeInfoDao> list = _db.Queryable<NoticeInfoDao>().ToList();
		List<NoticeDBInfo> list2 = ((IMapperBase)_mapper).Map<List<NoticeDBInfo>>((object)list);
		NoticeInfoResponse noticeInfoResponse = new NoticeInfoResponse();
		noticeInfoResponse.NoticeInfo.AddRange((IEnumerable<NoticeDBInfo>)list2);
		string text = Convert.ToBase64String(MessageExtensions.ToByteArray((IMessage)(object)noticeInfoResponse));
		return new GameActionResult
		{
			packetCode = 0,
			length = text.Length,
			data = text
		};
	}

	[BatchEndpoint(null)]
	public GameActionResult MailInfo(string data, string uid)
	{
		MailInfoRequest mailInfoRequest = new MailInfoRequest();
		if (!string.IsNullOrWhiteSpace(data))
		{
			try
			{
				mailInfoRequest = MailInfoRequest.Parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data)));
			}
			catch
			{
			}
		}
		_logger.LogInformation("MailInfo: uid={Uid}, startInvenIndex={Start}", uid, mailInfoRequest.StartInvenIndex);
		List<MailDBInfo> list = new List<MailDBInfo>();
		foreach (MailInfoDao item in _db.Queryable<MailInfoDao>().Where((Expression<Func<MailInfoDao, bool>>)((MailInfoDao x) => x.Uid == (long)int.Parse(uid) && x.InvenIndex > mailInfoRequest.StartInvenIndex && x.IsOpen == 0)).ToList())
		{
			MailDBInfo mailDBInfo = new MailDBInfo
			{
				InvenIndex = item.InvenIndex,
				Type = item.Type,
				MailId = item.MailId,
				RewardExpireTime = item.RewardExpireTime,
				IsOpen = (item.IsOpen == 1),
				OpenTime = item.OpenTime,
				CreateTime = item.CreateTime,
				HistoryDeleteTime = item.HistoryDeleteTime,
				IsCash = (item.IsCash == 1)
			};
			if (item.SenderText != null)
			{
				mailDBInfo.SenderText = item.SenderText;
			}
			if (item.MessageText != null)
			{
				mailDBInfo.MessageText = item.MessageText;
			}
			if (item.TitleText != null)
			{
				mailDBInfo.TitleText = item.TitleText;
			}
			mailDBInfo.ItemId.Add(item.ItemId);
			mailDBInfo.ItemCount.Add(item.ItemCount);
			mailDBInfo.ItemType.Add(item.ItemType);
			list.Add(mailDBInfo);
		}
		MailInfoResponse mailInfoResponse = new MailInfoResponse();
		mailInfoResponse.MailInfo.AddRange((IEnumerable<MailDBInfo>)list);
		mailInfoResponse.TotalCount = list.Count;
		return ResultUtil.CreateResult(mailInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult CashMailInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		CashMailInfoResponse cashMailInfoResponse = new CashMailInfoResponse();
		List<CashMailInfoDao> list = _db.Queryable<CashMailInfoDao>().Where((Expression<Func<CashMailInfoDao, bool>>)((CashMailInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (CashMailInfoDao item in list)
		{
			cashMailInfoResponse.MailInfo.Add(new MailDBInfo
			{
				InvenIndex = item.InvenIndex,
				MailId = item.MailId,
				Type = item.Type,
				IsOpen = (item.IsOpen == 1),
				CreateTime = item.CreateTime
			});
		}
		cashMailInfoResponse.TotalCount = list.Count;
		if (list.Count > 0)
		{
			cashMailInfoResponse.MaxInvenIndex = list.Max((CashMailInfoDao x) => x.InvenIndex);
		}
		return ResultUtil.CreateResult(cashMailInfoResponse);
	}
}
