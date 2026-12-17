using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.DAO.Game;
using Bd2.Server.iServices.Game;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public sealed class ContentUnlockService : IContentUnlockService
{
	private readonly ISqlSugarClient _db;

	private readonly ILogger<ContentUnlockService> _logger;

	private static readonly HashSet<Define_ContentOpenType> IndependentContent = new HashSet<Define_ContentOpenType>
	{
		Define_ContentOpenType.ContentUnlockHunting,
		Define_ContentOpenType.ContentUnlockNoneUse,
		Define_ContentOpenType.ContentUnlockGacha,
		Define_ContentOpenType.ContentUnlockUiEvent,
		Define_ContentOpenType.ContentUnlockUiShop,
		Define_ContentOpenType.ContentUnlockUiPass,
		Define_ContentOpenType.ContentUnlockUiMission,
		Define_ContentOpenType.ContentUnlockUiMail,
		Define_ContentOpenType.ContentUnlockUiPictorialBook,
		Define_ContentOpenType.ContentUnlockMonsterHunt,
		Define_ContentOpenType.ContentUnlockAchievement,
		Define_ContentOpenType.ContentUnlockHuntDispatch,
		Define_ContentOpenType.ContentUnlockFriend,
		Define_ContentOpenType.ContentUnlockMyRoom,
		Define_ContentOpenType.ContentUnlockGuild,
		Define_ContentOpenType.ContentUnlockEvilCastleRogueLike
	};

	public ContentUnlockService(ISqlSugarClient db, ILogger<ContentUnlockService> logger)
	{
		_db = db;
		_logger = logger;
	}

	public async Task<ContentUnlockResult> UnlockIndependentContentAsync(long uid)
	{
		List<ContentOpenTable> allRows = DesignDbHelper.LoadFromCommon<ContentOpenTable>("ContentOpenTable", ContentOpenTable.Parser);
		List<ContentOpenTable> list = (from x in allRows
			where x.TicketId > 0 && IndependentContent.Contains((Define_ContentOpenType)x.GroupId)
			group x by x.TicketId into x
			select x.First()).ToList();
		int added = 0;
		int existing = 0;
		int invalid = 0;
		foreach (ContentOpenTable open in list)
		{
			if (open.TicketId <= 0)
			{
				invalid++;
				continue;
			}
			if (await _db.Queryable<ItemSpecialInfoDao>().AnyAsync((Expression<Func<ItemSpecialInfoDao, bool>>)((ItemSpecialInfoDao x) => x.Uid == uid && x.Id == open.TicketId && x.Type == 19)) | await _db.Queryable<ItemInfoDao>().AnyAsync((Expression<Func<ItemInfoDao, bool>>)((ItemInfoDao x) => x.Uid == uid && x.Id == open.TicketId && x.Type == 19)))
			{
				existing++;
				continue;
			}
			await _db.Insertable<ItemSpecialInfoDao>(new ItemSpecialInfoDao
			{
				Uid = uid,
				Id = open.TicketId,
				Type = 19,
				Count = 1,
				ExpiryTime = 0L
			}).ExecuteCommandAsync();
			added++;
		}
		int num = Enumerable.Count(allRows, (ContentOpenTable x) => x.TicketId > 0 && !IndependentContent.Contains((Define_ContentOpenType)x.GroupId));
		_logger.LogInformation("Content unlock: uid={Uid}, added={Added}, existing={Existing}, skipped={Skipped}, invalid={Invalid}", uid, added, existing, num, invalid);
		return new ContentUnlockResult(added, existing, num, invalid);
	}
}
