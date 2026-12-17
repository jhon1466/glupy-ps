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
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public class GameSocialInfoService : IGameSocialInfoService, IBatchEndpointService
{
	private readonly ILogger<GameSocialInfoService> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IMapper _mapper;

	public GameSocialInfoService(ILogger<GameSocialInfoService> logger, ISqlSugarClient db, IMapper mapper)
	{
		_logger = logger;
		_db = db;
		_mapper = mapper;
	}

	[BatchEndpoint(null)]
	public GameActionResult CharPartnerInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		CharPartnerInfoResponse charPartnerInfoResponse = new CharPartnerInfoResponse();
		List<CharPartnerInfoDao> list = _db.Queryable<CharPartnerInfoDao>().Where((Expression<Func<CharPartnerInfoDao, bool>>)((CharPartnerInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (CharPartnerInfoDao item in list)
		{
			charPartnerInfoResponse.CharPartnerInfo.Add(new CharPartnerDBInfo
			{
				MainUniqueId = item.MainUniqueId,
				SubUniqueId = item.SubUniqueId,
				Point = item.Point,
				Reward = item.Reward
			});
		}
		return ResultUtil.CreateResult(charPartnerInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult MyLikeInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		MyLikeInfoResponse myLikeInfoResponse = new MyLikeInfoResponse();
		MyLikeInfoDao myLikeInfoDao = _db.Queryable<MyLikeInfoDao>().First((Expression<Func<MyLikeInfoDao, bool>>)((MyLikeInfoDao x) => x.Uid == uidLong));
		if (myLikeInfoDao != null)
		{
			myLikeInfoResponse.TargetOwnerIndex = myLikeInfoDao.TargetUid;
		}
		return ResultUtil.CreateResult(myLikeInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildInitInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		GuildInitInfoResponse guildInitInfoResponse = new GuildInitInfoResponse();
		GuildUserInfoDao guildUserInfoDao = _db.Queryable<GuildUserInfoDao>().First((Expression<Func<GuildUserInfoDao, bool>>)((GuildUserInfoDao x) => x.Uid == uidLong));
		if (guildUserInfoDao != null)
		{
			guildInitInfoResponse.IsReward = guildUserInfoDao.IsReward == 1;
			guildInitInfoResponse.RaidPlayInfo = new GuildRaidPlayDBInfo
			{
				BossScore = guildUserInfoDao.RaidBossScore,
				TotalScore = guildUserInfoDao.RaidTotalScore,
				TopPercent = guildUserInfoDao.RaidTopPercent,
				IsPlayRaidToday = (guildUserInfoDao.IsPlayRaidToday == 1),
				BattleMode = (guildUserInfoDao.IsNormalBattlePlay == 1 ? Define_BattleModeType.GuildRaidBossPractice : Define_BattleModeType.GuildRaidBoss)
			};
		}
		return ResultUtil.CreateResult(guildInitInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendInfoList(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		FriendInfoListResponse friendInfoListResponse = new FriendInfoListResponse();
		List<FriendInfoListDao> list = _db.Queryable<FriendInfoListDao>().Where((Expression<Func<FriendInfoListDao, bool>>)((FriendInfoListDao x) => x.Uid == uidLong)).ToList();
		foreach (FriendInfoListDao dao in list)
		{
			FriendDBInfo friendDBInfo = new FriendDBInfo
			{
				OwnerIndex = dao.FriendUid,
				Date = dao.FriendDate
			};
			UserInfoDao userInfoDao = _db.Queryable<UserInfoDao>().First((Expression<Func<UserInfoDao, bool>>)((UserInfoDao x) => x.OwnerIndex == dao.FriendUid));
			if (userInfoDao != null)
			{
				friendDBInfo.UserId = userInfoDao.UserId ?? "";
				friendDBInfo.PortraitCostumeId = userInfoDao.PortraitCostumeId;
			}
			switch (dao.FriendType)
			{
			case 0:
				friendInfoListResponse.FriendInfo.Add(friendDBInfo);
				break;
			case 1:
				friendInfoListResponse.FriendRecv.Add(friendDBInfo);
				break;
			case 2:
				friendInfoListResponse.FriendSend.Add(friendDBInfo);
				break;
			}
		}
		return ResultUtil.CreateResult(friendInfoListResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendshipInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		FriendshipInfoResponse friendshipInfoResponse = new FriendshipInfoResponse();
		List<FriendshipInfoDao> list = (from x in _db.Queryable<FriendshipInfoDao>().Where((Expression<Func<FriendshipInfoDao, bool>>)((FriendshipInfoDao x) => x.Uid == uidLong)).OrderByDescending((Expression<Func<FriendshipInfoDao, object>>)((FriendshipInfoDao x) => x.Index))
				.ToList()
			group x by x.FriendshipCostumeId into x
			select x.First()).ToList();
		foreach (FriendshipInfoDao item in list)
		{
			friendshipInfoResponse.FriendshipInfo.Add(new FriendshipDBInfo
			{
				FriendshipCostumeId = item.FriendshipCostumeId,
				Level = item.Level,
				Exp = item.Exp,
				LastCounselingDate = item.LastCounselingDate
			});
		}
		List<CounselingInfoDao> list2 = (from x in _db.Queryable<CounselingInfoDao>().Where((Expression<Func<CounselingInfoDao, bool>>)((CounselingInfoDao x) => x.Uid == uidLong)).OrderByDescending((Expression<Func<CounselingInfoDao, object>>)((CounselingInfoDao x) => x.Index))
				.ToList()
			group x by x.FriendshipCostumeId into x
			select x.First()).ToList();
		foreach (CounselingInfoDao item2 in list2)
		{
			CounselingDBInfo counselingDBInfo = new CounselingDBInfo
			{
				FriendshipCostumeId = item2.FriendshipCostumeId
			};
			if (!string.IsNullOrEmpty(item2.CounselingSessionId))
			{
				try
				{
					int[] array = JsonConvert.DeserializeObject<int[]>(item2.CounselingSessionId);
					if (array != null)
					{
						counselingDBInfo.CounselingSessionId.AddRange(array.Distinct());
					}
				}
				catch (JsonException)
				{
				}
			}
			friendshipInfoResponse.CounselingInfo.Add(counselingDBInfo);
		}
		return ResultUtil.CreateResult(friendshipInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult GuildRaidSeasonReward(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		GuildRaidSeasonRewardResponse guildRaidSeasonRewardResponse = new GuildRaidSeasonRewardResponse();
		GuildRaidSeasonRewardDao guildRaidSeasonRewardDao = _db.Queryable<GuildRaidSeasonRewardDao>().First((Expression<Func<GuildRaidSeasonRewardDao, bool>>)((GuildRaidSeasonRewardDao x) => x.Uid == uidLong));
		if (guildRaidSeasonRewardDao != null)
		{
			guildRaidSeasonRewardResponse.IsReceivedReward = guildRaidSeasonRewardDao.IsReceivedReward == 1;
		}
		return ResultUtil.CreateResult(guildRaidSeasonRewardResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult RoomChatReportAndBlockInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		RoomChatReportAndBlockInfoResponse roomChatReportAndBlockInfoResponse = new RoomChatReportAndBlockInfoResponse();
		List<RoomChatBlockInfoDao> list = _db.Queryable<RoomChatBlockInfoDao>().Where((Expression<Func<RoomChatBlockInfoDao, bool>>)((RoomChatBlockInfoDao x) => x.Uid == uidLong)).ToList();
		foreach (RoomChatBlockInfoDao item in list)
		{
			roomChatReportAndBlockInfoResponse.ChatBlockInfo.Add(new RoomChatBlockDBInfo
			{
				TargetOwnerIndex = item.TargetOwnerIndex,
				TargetUserId = (item.TargetUserId ?? ""),
				BlockDate = item.BlockDate
			});
		}
		return ResultUtil.CreateResult(roomChatReportAndBlockInfoResponse);
	}

	[BatchEndpoint(null)]
	public GameActionResult FriendshipSpecialEpisodeInfo(string data, string uid)
	{
		long uidLong = long.Parse(uid);
		FriendshipSpecialEpisodeInfoResponse friendshipSpecialEpisodeInfoResponse = new FriendshipSpecialEpisodeInfoResponse();
		List<FriendshipSpecialEpisodeInfoDao> list = (from x in _db.Queryable<FriendshipSpecialEpisodeInfoDao>().Where((Expression<Func<FriendshipSpecialEpisodeInfoDao, bool>>)((FriendshipSpecialEpisodeInfoDao x) => x.Uid == uidLong)).OrderByDescending((Expression<Func<FriendshipSpecialEpisodeInfoDao, object>>)((FriendshipSpecialEpisodeInfoDao x) => x.Index))
				.ToList()
			group x by new { x.GroupId, x.EpisodeId } into x
			select x.First()).ToList();
		foreach (FriendshipSpecialEpisodeInfoDao item in list)
		{
			friendshipSpecialEpisodeInfoResponse.Info.Add(new FriendshipSpecialEpisodeDBInfo
			{
				GroupId = item.GroupId,
				Id = item.EpisodeId
			});
		}
		return ResultUtil.CreateResult(friendshipSpecialEpisodeInfoResponse);
	}

	public GameActionResult FriendshipGift(string data, string uid)
	{
		FriendshipGiftRequest friendshipGiftRequest = ProtoUtil.Deserialize<FriendshipGiftRequest>(data);
		long uidLong = long.Parse(uid);
		foreach (ItemDBInfo item in friendshipGiftRequest.ItemInfo)
		{
			if (item.Count > 0)
			{
				ItemInfoDao itemInfoDao = _db.Queryable<ItemInfoDao>().First((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.Uid == uidLong && x.InvenIndex == item.InvenIndex));
				if (itemInfoDao == null || itemInfoDao.Id != item.Id || itemInfoDao.Count < item.Count)
				{
					return ResultUtil.CreateResult(new FriendshipGiftResponse
					{
						RewardInfoBundle = new RewardDBInfoBundle()
					});
				}
				_db.Updateable<ItemInfoDao>().SetColumns((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.Count == x.Count - item.Count)).Where((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.Uid == uidLong && x.InvenIndex == item.InvenIndex && x.Count >= item.Count))
					.ExecuteCommand();
			}
		}
		FriendshipInfoDao orCreateFriendship = GetOrCreateFriendship(uidLong, friendshipGiftRequest.CostumeId);
		FriendshipGiftResponse data2 = new FriendshipGiftResponse
		{
			RewardInfoBundle = new RewardDBInfoBundle(),
			FriendshipInfo = ToProto(orCreateFriendship),
			GainedExp = 0
		};
		return ResultUtil.CreateResult(data2);
	}

	public GameActionResult FriendshipCounseling(string data, string uid)
	{
		FriendshipCounselingRequest req = ProtoUtil.Deserialize<FriendshipCounselingRequest>(data);
		long uidLong = long.Parse(uid);
		FriendshipInfoDao orCreateFriendship = GetOrCreateFriendship(uidLong, req.CostumeId);
		orCreateFriendship.Exp++;
		_db.Updateable<FriendshipInfoDao>(orCreateFriendship).ExecuteCommand();
		CounselingInfoDao counselingInfoDao = _db.Queryable<CounselingInfoDao>().First((Expression<Func<CounselingInfoDao, bool>>)((CounselingInfoDao x) => x.Uid == uidLong && x.FriendshipCostumeId == req.CostumeId));
		if (counselingInfoDao == null)
		{
			counselingInfoDao = new CounselingInfoDao
			{
				Uid = uidLong,
				FriendshipCostumeId = req.CostumeId,
				CounselingSessionId = "[]"
			};
			_db.Insertable<CounselingInfoDao>(counselingInfoDao).ExecuteCommand();
		}
		List<int> list = JsonConvert.DeserializeObject<List<int>>(counselingInfoDao.CounselingSessionId ?? "[]") ?? new List<int>();
		if (!req.IsQuick && !list.Contains(req.SessionId))
		{
			list.Add(req.SessionId);
			counselingInfoDao.CounselingSessionId = JsonConvert.SerializeObject((object)list);
			_db.Updateable<CounselingInfoDao>(counselingInfoDao).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new FriendshipCounselingResponse
		{
			RewardInfoBundle = new RewardDBInfoBundle(),
			FriendshipInfo = ToProto(orCreateFriendship),
			IsCorrect = true,
			GainedExp = 1
		});
	}

	public GameActionResult FriendshipSpecialEpisodeClear(string data, string uid)
	{
		FriendshipSpecialEpisodeClearRequest req = ProtoUtil.Deserialize<FriendshipSpecialEpisodeClearRequest>(data);
		long uidLong = long.Parse(uid);
		if (!_db.Queryable<FriendshipSpecialEpisodeInfoDao>().Any((Expression<Func<FriendshipSpecialEpisodeInfoDao, bool>>)((FriendshipSpecialEpisodeInfoDao x) => x.Uid == uidLong && x.GroupId == req.GroupId && x.EpisodeId == req.Id)))
		{
			_db.Insertable<FriendshipSpecialEpisodeInfoDao>(new FriendshipSpecialEpisodeInfoDao
			{
				Uid = uidLong,
				GroupId = req.GroupId,
				EpisodeId = req.Id
			}).ExecuteCommand();
		}
		return ResultUtil.CreateResult(new FriendshipSpecialEpisodeClearResponse
		{
			RewardInfoBundle = new RewardDBInfoBundle(),
			ClearInfo = new FriendshipSpecialEpisodeDBInfo
			{
				GroupId = req.GroupId,
				Id = req.Id
			}
		});
	}

	private FriendshipInfoDao GetOrCreateFriendship(long uid, int costumeId)
	{
		FriendshipInfoDao friendshipInfoDao = _db.Queryable<FriendshipInfoDao>().First((Expression<Func<FriendshipInfoDao, bool>>)((FriendshipInfoDao x) => x.Uid == uid && x.FriendshipCostumeId == costumeId));
		if (friendshipInfoDao != null)
		{
			return friendshipInfoDao;
		}
		friendshipInfoDao = new FriendshipInfoDao
		{
			Uid = uid,
			FriendshipCostumeId = costumeId,
			Level = 1,
			Exp = 0,
			LastCounselingDate = 0L
		};
		_db.Insertable<FriendshipInfoDao>(friendshipInfoDao).ExecuteCommand();
		return friendshipInfoDao;
	}

	private static FriendshipDBInfo ToProto(FriendshipInfoDao x)
	{
		return new FriendshipDBInfo
		{
			FriendshipCostumeId = x.FriendshipCostumeId,
			Level = x.Level,
			Exp = x.Exp,
			LastCounselingDate = x.LastCounselingDate
		};
	}
}
