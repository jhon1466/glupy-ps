using System;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Bd2.Server.iServices;
using Bd2.Server.iServices.Game;
using Google.Protobuf;
using Microsoft.Extensions.Logging;
using SqlSugar;
using D = Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Services.Game;

// Citas y amistad (2.40.16): compra de AP, episodios, mensajes y recompensas de conversación.
public class GameDatingService : IGameDatingService, IBatchEndpointService
{
	private readonly ISqlSugarClient _db;
	private readonly ILogger<GameDatingService> _logger;

	public GameDatingService(ISqlSugarClient db, ILogger<GameDatingService> logger)
	{
		_db = db;
		_logger = logger;
	}

	private static T Parse<T>(string data, MessageParser<T> parser) where T : IMessage<T>
	{
		return parser.ParseFrom(Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data ?? "")));
	}

	private static int TodayKey()
	{
		DateTime n = DateTime.UtcNow;
		return n.Year * 10000 + n.Month * 100 + n.Day;
	}

	private DatingEpisodeStateDao EnsureEpisode(long uid, int groupId)
	{
		DatingEpisodeStateDao ep = _db.Queryable<DatingEpisodeStateDao>().First(x => x.Uid == uid && x.GroupId == groupId);
		if (ep == null)
		{
			ep = new DatingEpisodeStateDao { Uid = uid, GroupId = groupId };
			ep.Index = _db.Insertable(ep).ExecuteReturnIdentity();
		}
		return ep;
	}

	private static DatingEpisodeDBInfo ToProto(DatingEpisodeStateDao ep)
	{
		return new DatingEpisodeDBInfo
		{
			GroupId = ep.GroupId,
			DatingPoint = ep.DatingPoint,
			LastClearId = ep.LastClearId,
			LastMessageGroupId = ep.LastMessageGroupId,
			LastMessageId = ep.LastMessageId,
			LastMessageUpdateTime = ep.LastMessageUpdateTime
		};
	}

	[BatchEndpoint(null)]
	public GameActionResult DatingApBuy(string data, string uid)
	{
		long self = long.Parse(uid);
		DatingApBuyRequest req = Parse(data, DatingApBuyRequest.Parser);
		int count = req.BuyCount;
		if (count <= 0) return ResultUtil.CreateErrorResult(-1);

		D.DatingDefaultTable? cfg = DesignCache.Get("DatingDefaultTable", D.DatingDefaultTable.Parser).FirstOrDefault();
		int limit = Math.Max(1, cfg?.DailyPurchaseLimit ?? 3);

		int today = TodayKey();
		DatingApStateDao state = _db.Queryable<DatingApStateDao>().First(x => x.Uid == self);
		if (state == null)
		{
			state = new DatingApStateDao { Uid = self, DayKey = today, DailyPurchaseCount = 0, ApStack = 0 };
			state.Index = _db.Insertable(state).ExecuteReturnIdentity();
		}
		else if (state.DayKey != today)
		{
			state.DayKey = today;
			state.DailyPurchaseCount = 0;
		}

		if (state.DailyPurchaseCount + count > limit)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		int pType = InventoryOps.FreeJewelry;
		int pId = 0;
		long unitPrice = 100;
		if (cfg != null && cfg.PurchasePriceType.Count > 0)
		{
			int idx = 0;
			if (req.UseItemInfo != null && req.UseItemInfo.Type > 0)
			{
				int match = -1;
				for (int i = 0; i < cfg.PurchasePriceType.Count; i++)
				{
					if (cfg.PurchasePriceType[i] == req.UseItemInfo.Type) { match = i; break; }
				}
				if (match < 0) return ResultUtil.CreateErrorResult(-1);
				idx = match;
			}
			pType = cfg.PurchasePriceType[idx];
			pId = (idx < cfg.PurchasePriceId.Count) ? cfg.PurchasePriceId[idx] : 0;
			unitPrice = (idx < cfg.PurchasePriceCount.Count) ? cfg.PurchasePriceCount[idx] : 100;
		}

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		InventoryOps.SpendResult sr = InventoryOps.Spend(_db, self, pType, pId, unitPrice * count);
		if (!sr.Ok) return ResultUtil.CreateErrorResult(-1);
		bundle.ItemInfo.AddRange(sr.Changed);

		state.DailyPurchaseCount += count;
		state.ApStack += count;
		_db.Updateable(state).ExecuteCommand();

		return ResultUtil.CreateResult(new DatingApBuyResponse
		{
			RewardInfoBundle = bundle,
			DailyPurchaseCount = state.DailyPurchaseCount
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult DatingEpisodeClear(string data, string uid)
	{
		long self = long.Parse(uid);
		DatingEpisodeClearRequest req = Parse(data, DatingEpisodeClearRequest.Parser);
		D.DatingEpisodeTable? row = DesignCache.Get("DatingEpisodeTable", D.DatingEpisodeTable.Parser)
			.FirstOrDefault(x => x.GroupId == req.GroupId && x.Id == req.Id);
		if (row == null) return ResultUtil.CreateErrorResult(-1);

		DatingEpisodeStateDao ep = EnsureEpisode(self, req.GroupId);
		if (ep.LastClearId >= req.Id)
		{
			return ResultUtil.CreateErrorResult(-1);
		}

		ep.LastClearId = req.Id;
		ep.DatingPoint += Math.Max(1, row.RewardDatingPoint);
		_db.Updateable(ep).ExecuteCommand();

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		if (row.RewardType > 0 && row.RewardCount > 0)
		{
			InventoryOps.GrantReward(_db, self, row.RewardType, row.RewardId, row.RewardCount, bundle);
		}

		return ResultUtil.CreateResult(new DatingEpisodeClearResponse
		{
			RewardInfoBundle = bundle,
			EpisodeInfo = ToProto(ep)
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult DatingMessageUpdate(string data, string uid)
	{
		long self = long.Parse(uid);
		DatingMessageUpdateRequest req = Parse(data, DatingMessageUpdateRequest.Parser);
		DatingEpisodeStateDao ep = EnsureEpisode(self, req.GroupId);
		long now = ResetTimes.NowMs();
		ep.LastMessageGroupId = req.GroupId;
		ep.LastMessageId = req.Id;
		ep.LastMessageUpdateTime = now;
		_db.Updateable(ep).ExecuteCommand();

		DatingMessageChoiceDao choice = _db.Queryable<DatingMessageChoiceDao>()
			.First(x => x.Uid == self && x.GroupId == req.GroupId && x.MessageId == req.Id);
		if (choice == null)
		{
			_db.Insertable(new DatingMessageChoiceDao
			{
				Uid = self,
				GroupId = req.GroupId,
				MessageId = req.Id,
				SelectTextId = req.SelectTextId,
				RewardClaimed = false
			}).ExecuteCommand();
		}
		else
		{
			choice.SelectTextId = req.SelectTextId;
			_db.Updateable(choice).UpdateColumns(x => new { x.SelectTextId }).ExecuteCommand();
		}

		return ResultUtil.CreateResult(new DatingMessageUpdateResponse
		{
			EpisodeInfo = ToProto(ep),
			MessageChoiceInfo = new DatingMessageChoiceDBInfo
			{
				GroupId = req.GroupId,
				Id = req.Id,
				SelectTextId = req.SelectTextId
			}
		});
	}

	[BatchEndpoint(null)]
	public GameActionResult DatingMessageReward(string data, string uid)
	{
		long self = long.Parse(uid);
		DatingMessageRewardRequest req = Parse(data, DatingMessageRewardRequest.Parser);
		D.DatingMessageTable? msg = DesignCache.Get("DatingMessageTable", D.DatingMessageTable.Parser)
			.FirstOrDefault(x => x.GroupId == req.GroupId && x.Id == req.Id);
		if (msg == null) return ResultUtil.CreateErrorResult(-1);

		DatingMessageChoiceDao choice = _db.Queryable<DatingMessageChoiceDao>()
			.First(x => x.Uid == self && x.GroupId == req.GroupId && x.MessageId == req.Id);
		if (choice != null && choice.RewardClaimed)
		{
			return ResultUtil.CreateErrorResult(-1);
		}
		if (choice == null)
		{
			_db.Insertable(new DatingMessageChoiceDao
			{
				Uid = self,
				GroupId = req.GroupId,
				MessageId = req.Id,
				SelectTextId = 0,
				RewardClaimed = true
			}).ExecuteCommand();
		}
		else
		{
			choice.RewardClaimed = true;
			_db.Updateable(choice).UpdateColumns(x => new { x.RewardClaimed }).ExecuteCommand();
		}

		RewardDBInfoBundle bundle = new RewardDBInfoBundle();
		for (int i = 0; i < Math.Min(msg.RewardType.Count, msg.RewardCount.Count); i++)
		{
			int t = msg.RewardType[i];
			int id = (i < msg.RewardId.Count) ? msg.RewardId[i] : 0;
			int cnt = msg.RewardCount[i];
			if (t > 0 && cnt > 0) InventoryOps.GrantReward(_db, self, t, id, cnt, bundle);
		}
		return ResultUtil.CreateResult(new DatingMessageRewardResponse { RewardInfoBundle = bundle });
	}
}
