using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Managers;
using Bd2.Server.Common.Proto.Design.common;
using Bd2.Server.DAO.Game;
using Bd2.Server.iServices.Game;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace Bd2.Server.Services.Game;

public sealed class ScheduleAdminService : IScheduleAdminService
{
	private readonly ISqlSugarClient _db;

	private readonly ILogger<ScheduleAdminService> _logger;

	public ScheduleAdminService(ISqlSugarClient db, ILogger<ScheduleAdminService> logger)
	{
		_db = db;
		_logger = logger;
	}

	public async Task<ScheduleAdminResult> ActivateMonsterHuntAsync(int monsterHuntId, int season, int durationDays)
	{
		if (monsterHuntId <= 0 || season <= 0)
		{
			return new ScheduleAdminResult(Success: false, 0, "魔物狩猎 ID 和赛季必须是正数。");
		}
		if ((durationDays < 1 || durationDays > 365) ? true : false)
		{
			return new ScheduleAdminResult(Success: false, 0, "持续天数必须在 1 到 365 天之间。");
		}
		MonsterHuntTable monsterHuntTable = DesignDbHelper.LoadFromCommon<MonsterHuntTable>("MonsterHuntTable", MonsterHuntTable.Parser).FirstOrDefault((MonsterHuntTable x) => x.Id == monsterHuntId);
		if (monsterHuntTable == null)
		{
			return new ScheduleAdminResult(Success: false, 0, $"MonsterHuntTable 中不存在 ID={monsterHuntId}，未修改数据库。");
		}
		long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		long end = now + (long)durationDays * 24L * 60 * 60 * 1000;
		MonsterHuntScheduleConfigDao monsterHuntScheduleConfigDao = await _db.Queryable<MonsterHuntScheduleConfigDao>().FirstAsync();
		if (monsterHuntScheduleConfigDao == null)
		{
			monsterHuntScheduleConfigDao = new MonsterHuntScheduleConfigDao
			{
				Season = season,
				SeasonStartTime = now,
				SeasonEndTime = end,
				MonsterHuntId = monsterHuntId,
				InfoOpenDay = 0,
				CalculateEndDate = end,
				StartRegularSeason = 1
			};
			await _db.Insertable<MonsterHuntScheduleConfigDao>(monsterHuntScheduleConfigDao).ExecuteCommandAsync();
		}
		else
		{
			monsterHuntScheduleConfigDao.Season = season;
			monsterHuntScheduleConfigDao.SeasonStartTime = now;
			monsterHuntScheduleConfigDao.SeasonEndTime = end;
			monsterHuntScheduleConfigDao.MonsterHuntId = monsterHuntId;
			monsterHuntScheduleConfigDao.InfoOpenDay = 0;
			monsterHuntScheduleConfigDao.CalculateEndDate = end;
			monsterHuntScheduleConfigDao.StartRegularSeason = 1;
			await _db.Updateable<MonsterHuntScheduleConfigDao>(monsterHuntScheduleConfigDao).ExecuteCommandAsync();
		}
		_logger.LogInformation("Monster hunt schedule activated: id={MonsterHuntId}, season={Season}, end={End}", monsterHuntId, season, end);
		return new ScheduleAdminResult(Success: true, 1, $"魔物狩猎 {monsterHuntId} 已切换到第 {season} 赛季，持续 {durationDays} 天。");
	}

	public async Task<ScheduleAdminResult> ActivateConfiguredEventsAsync(int durationDays)
	{
		if ((durationDays < 1 || durationDays > 365) ? true : false)
		{
			return new ScheduleAdminResult(Success: false, 0, "持续天数必须在 1 到 365 天之间。");
		}
		List<EventScheduleConfigDao> rows = await _db.Queryable<EventScheduleConfigDao>().ToListAsync();
		if (rows.Count == 0)
		{
			return new ScheduleAdminResult(Success: false, 0, "EventScheduleConfig 当前没有活动记录；未凭空创建活动。");
		}
		long num = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		long end = num + (long)durationDays * 24L * 60 * 60 * 1000;
		foreach (EventScheduleConfigDao item in rows)
		{
			item.StartDate = num;
			item.EndDate = end;
		}
		await _db.Updateable<EventScheduleConfigDao>(rows).ExecuteCommandAsync();
		_logger.LogInformation("Configured event schedules activated: count={Count}, end={End}", rows.Count, end);
		return new ScheduleAdminResult(Success: true, rows.Count, $"已将 {rows.Count} 条已配置活动延长为当前开放，持续 {durationDays} 天。");
	}

	public async Task<ScheduleAdminResult> ConfigureEventAsync(int eventType, int eventId, int eventSubId, int durationDays)
	{
		bool flag = eventType < 0 || eventId <= 0 || eventSubId < 0;
		bool flag2 = flag;
		if (!flag2)
		{
			bool flag3 = ((durationDays < 1 || durationDays > 365) ? true : false);
			flag2 = flag3;
		}
		if (flag2)
		{
			return new ScheduleAdminResult(Success: false, 0, "活动类型、活动 ID、子活动 ID 或持续天数无效。");
		}
		EventTable eventTable = DesignDbHelper.LoadFromCommon<EventTable>("EventTable", EventTable.Parser).FirstOrDefault((EventTable x) => x.EventType == eventType && x.EventId == eventId);
		if (eventTable == null)
		{
			return new ScheduleAdminResult(Success: false, 0, $"EventTable 中不存在 EventType={eventType}, EventId={eventId} 的设计记录。");
		}
		long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		long end = now + (long)durationDays * 24L * 60 * 60 * 1000;
		EventScheduleConfigDao eventScheduleConfigDao = await _db.Queryable<EventScheduleConfigDao>().FirstAsync((Expression<Func<EventScheduleConfigDao, bool>>)((EventScheduleConfigDao x) => x.EventType == eventType && x.EventId == eventId && x.EventSubId == eventSubId));
		if (eventScheduleConfigDao == null)
		{
			EventScheduleConfigDao eventScheduleConfigDao2 = new EventScheduleConfigDao();
			EventScheduleConfigDao eventScheduleConfigDao3 = eventScheduleConfigDao2;
			eventScheduleConfigDao3.Id = (await _db.Queryable<EventScheduleConfigDao>().MaxAsync<int?>((Expression<Func<EventScheduleConfigDao, int?>>)((EventScheduleConfigDao x) => x.Id))).GetValueOrDefault() + 1;
			eventScheduleConfigDao2.EventType = eventType;
			eventScheduleConfigDao2.EventId = eventId;
			eventScheduleConfigDao2.EventSubId = eventSubId;
			eventScheduleConfigDao2.StartDate = now;
			eventScheduleConfigDao2.EndDate = end;
			await _db.Insertable<EventScheduleConfigDao>(eventScheduleConfigDao2).ExecuteCommandAsync();
			return new ScheduleAdminResult(Success: true, 1, $"已新增活动配置 EventType={eventType}, EventId={eventId}, EventSubId={eventSubId}。");
		}
		eventScheduleConfigDao.StartDate = now;
		eventScheduleConfigDao.EndDate = end;
		await _db.Updateable<EventScheduleConfigDao>(eventScheduleConfigDao).ExecuteCommandAsync();
		return new ScheduleAdminResult(Success: true, 1, $"已更新活动配置 EventType={eventType}, EventId={eventId}, EventSubId={eventSubId}。");
	}

	public async Task<ScheduleAdminResult> ActivateGachaAsync(int gachaGroupRowId, int durationDays)
	{
		bool flag = gachaGroupRowId <= 0;
		bool flag2 = flag;
		bool flag3;
		if (!flag2)
		{
			flag3 = ((durationDays < 1 || durationDays > 365) ? true : false);
			flag2 = flag3;
		}
		if (flag2)
		{
			return new ScheduleAdminResult(Success: false, 0, "卡池和开放天数无效。");
		}
		GachaDesignManager.GachaGroup gachaGroup = GachaDesignManager.LoadGroups().FirstOrDefault((GachaDesignManager.GachaGroup x) => x.RowId == gachaGroupRowId);
		if (gachaGroup == null)
		{
			return new ScheduleAdminResult(Success: false, 0, $"GachaGroupTable 中不存在行 ID={gachaGroupRowId}。");
		}
		HashSet<int> hashSet = GachaDesignManager.LoadGachaIds();
		int type = gachaGroup.Type;
		flag3 = (uint)(type - 1) <= 1u;
		if (!flag3 || gachaGroup.SortId <= 0 || string.IsNullOrWhiteSpace(gachaGroup.BannerImage) || (!hashSet.Contains(gachaGroup.OneTimeGachaId) && !hashSet.Contains(gachaGroup.TenTimeGachaId)))
		{
			return new ScheduleAdminResult(Success: false, 0, "该卡池缺少有效的普通抽卡配置，不能开放。");
		}
		long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		GachaScheduleConfigDao config = await _db.Queryable<GachaScheduleConfigDao>().FirstAsync((Expression<Func<GachaScheduleConfigDao, bool>>)((GachaScheduleConfigDao x) => x.GachaGroupRowId == gachaGroupRowId));
		if (config == null)
		{
			config = new GachaScheduleConfigDao
			{
				GachaGroupRowId = gachaGroupRowId
			};
			GachaScheduleConfigDao gachaScheduleConfigDao = config;
			gachaScheduleConfigDao.Id = await _db.Insertable<GachaScheduleConfigDao>(config).ExecuteReturnIdentityAsync();
		}
		config.Enabled = 1;
		config.StartTime = now;
		config.EndTime = now + (long)durationDays * 24L * 60 * 60 * 1000;
		config.UpdatedAt = now;
		await _db.Updateable<GachaScheduleConfigDao>(config).ExecuteCommandAsync();
		return new ScheduleAdminResult(Success: true, 1, $"卡池 {gachaGroupRowId} 已开放 {durationDays} 天。");
	}

	public async Task<ScheduleAdminResult> DisableGachaAsync(int gachaGroupRowId)
	{
		GachaScheduleConfigDao gachaScheduleConfigDao = await _db.Queryable<GachaScheduleConfigDao>().FirstAsync((Expression<Func<GachaScheduleConfigDao, bool>>)((GachaScheduleConfigDao x) => x.GachaGroupRowId == gachaGroupRowId));
		if (gachaScheduleConfigDao == null)
		{
			return new ScheduleAdminResult(Success: false, 0, "该卡池没有运行时开放配置。");
		}
		gachaScheduleConfigDao.Enabled = 0;
		gachaScheduleConfigDao.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		await _db.Updateable<GachaScheduleConfigDao>(gachaScheduleConfigDao).ExecuteCommandAsync();
		return new ScheduleAdminResult(Success: true, 1, $"卡池 {gachaGroupRowId} 已关闭。");
	}
}
