using SqlSugar;

namespace Bd2.Server.DAO.Game;

[SugarTable("FriendRequest")]
public class FriendRequestDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "FromUid")]
	public long FromUid { get; set; }

	[SugarColumn(ColumnName = "ToUid")]
	public long ToUid { get; set; }

	[SugarColumn(ColumnName = "CreatedAt")]
	public long CreatedAt { get; set; }
}

[SugarTable("GuildEntity")]
public class GuildEntityDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Name", IsNullable = true)]
	public string? Name { get; set; }

	[SugarColumn(ColumnName = "Icon")]
	public int Icon { get; set; }

	[SugarColumn(ColumnName = "IconColor", IsNullable = true)]
	public string? IconColor { get; set; }

	[SugarColumn(ColumnName = "Message", IsNullable = true)]
	public string? Message { get; set; }

	[SugarColumn(ColumnName = "Notice", IsNullable = true)]
	public string? Notice { get; set; }

	[SugarColumn(ColumnName = "NoticeUpdateDate")]
	public long NoticeUpdateDate { get; set; }

	[SugarColumn(ColumnName = "JoinType")]
	public int JoinType { get; set; }

	[SugarColumn(ColumnName = "Grade")]
	public int Grade { get; set; } = 1;

	[SugarColumn(ColumnName = "CreatedAt")]
	public long CreatedAt { get; set; }

	[SugarColumn(ColumnName = "UpdatedAt")]
	public long UpdatedAt { get; set; }

	[SugarColumn(ColumnName = "DeleteRemainingTime")]
	public long DeleteRemainingTime { get; set; }

	[SugarColumn(ColumnName = "TotalScore")]
	public long TotalScore { get; set; }
}

[SugarTable("GuildJoinRequest")]
public class GuildJoinRequestDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "GuildId")]
	public long GuildId { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "CreatedAt")]
	public long CreatedAt { get; set; }
}

[SugarTable("GuildSupporterSlot")]
public class GuildSupporterSlotDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "GuildId")]
	public long GuildId { get; set; }

	[SugarColumn(ColumnName = "SlotIndex")]
	public int SlotIndex { get; set; }

	[SugarColumn(ColumnName = "CharInvenIndex")]
	public long CharInvenIndex { get; set; }

	[SugarColumn(ColumnName = "CostumeInvenIndex")]
	public long CostumeInvenIndex { get; set; }

	[SugarColumn(ColumnName = "BattleUseCount")]
	public int BattleUseCount { get; set; }
}

[SugarTable("GuildRaidState")]
public class GuildRaidStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "Season")]
	public int Season { get; set; } = 1;

	[SugarColumn(ColumnName = "UserScore")]
	public long UserScore { get; set; }

	[SugarColumn(ColumnName = "TodayHighestLevel")]
	public int TodayHighestLevel { get; set; }

	[SugarColumn(ColumnName = "TodayHighestScore")]
	public long TodayHighestScore { get; set; }

	[SugarColumn(ColumnName = "QuickBattleDayKey")]
	public int QuickBattleDayKey { get; set; }

	[SugarColumn(ColumnName = "PresetSlotCount")]
	public int PresetSlotCount { get; set; } = 10;

	[SugarColumn(ColumnName = "DeckBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? DeckBase64 { get; set; }
}

[SugarTable("GuildRaidPreset")]
public class GuildRaidPresetDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "Slot")]
	public int Slot { get; set; }

	[SugarColumn(ColumnName = "Name", IsNullable = true)]
	public string? Name { get; set; }

	[SugarColumn(ColumnName = "ResourceId")]
	public int ResourceId { get; set; }

	[SugarColumn(ColumnName = "ResourceColor")]
	public int ResourceColor { get; set; }

	[SugarColumn(ColumnName = "DataBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? DataBase64 { get; set; }
}

[SugarTable("PvpState")]
public class PvpStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "Season")]
	public int Season { get; set; } = 1;

	[SugarColumn(ColumnName = "Vp")]
	public int Vp { get; set; } = 1000;

	[SugarColumn(ColumnName = "WinCount")]
	public int WinCount { get; set; }

	[SugarColumn(ColumnName = "LoseCount")]
	public int LoseCount { get; set; }

	[SugarColumn(ColumnName = "AttackWin")]
	public int AttackWin { get; set; }

	[SugarColumn(ColumnName = "AttackLose")]
	public int AttackLose { get; set; }

	[SugarColumn(ColumnName = "DefenseWin")]
	public int DefenseWin { get; set; }

	[SugarColumn(ColumnName = "DefenseLose")]
	public int DefenseLose { get; set; }

	[SugarColumn(ColumnName = "ContinueWin")]
	public int ContinueWin { get; set; }

	[SugarColumn(ColumnName = "SeasonRewardClaimed")]
	public bool SeasonRewardClaimed { get; set; }

	[SugarColumn(ColumnName = "DailyRewardDayKey")]
	public int DailyRewardDayKey { get; set; }

	[SugarColumn(ColumnName = "AttackPresetSlot")]
	public int AttackPresetSlot { get; set; } = 10;

	[SugarColumn(ColumnName = "DefensePresetSlot")]
	public int DefensePresetSlot { get; set; } = 10;

	[SugarColumn(ColumnName = "AttackDeckBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? AttackDeckBase64 { get; set; }

	[SugarColumn(ColumnName = "DefenseDeckBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? DefenseDeckBase64 { get; set; }

	[SugarColumn(ColumnName = "AttackResetDate")]
	public long AttackResetDate { get; set; }

	[SugarColumn(ColumnName = "DefenseResetDate")]
	public long DefenseResetDate { get; set; }

	[SugarColumn(ColumnName = "OnceRewardsCsv", IsNullable = true)]
	public string? OnceRewardsCsv { get; set; }
}

[SugarTable("PvpPreset")]
public class PvpPresetDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "DeckType")]
	public int DeckType { get; set; }

	[SugarColumn(ColumnName = "Slot")]
	public int Slot { get; set; }

	[SugarColumn(ColumnName = "Name", IsNullable = true)]
	public string? Name { get; set; }

	[SugarColumn(ColumnName = "ResourceId")]
	public int ResourceId { get; set; }

	[SugarColumn(ColumnName = "ResourceColor")]
	public int ResourceColor { get; set; }

	[SugarColumn(ColumnName = "DataBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? DataBase64 { get; set; }
}

[SugarTable("PvpHistory")]
public class PvpHistoryDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "EnemyUid")]
	public long EnemyUid { get; set; }

	[SugarColumn(ColumnName = "EnemyUserId", IsNullable = true)]
	public string? EnemyUserId { get; set; }

	[SugarColumn(ColumnName = "BattleResult")]
	public int BattleResult { get; set; }

	[SugarColumn(ColumnName = "ChangeVp")]
	public int ChangeVp { get; set; }

	[SugarColumn(ColumnName = "ContinueWinVp")]
	public int ContinueWinVp { get; set; }

	[SugarColumn(ColumnName = "TimeValue")]
	public long TimeValue { get; set; }
}

[SugarTable("ColosseumState")]
public class ColosseumStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "Season")]
	public int Season { get; set; } = 1;

	[SugarColumn(ColumnName = "Vp")]
	public int Vp { get; set; } = 1000;

	[SugarColumn(ColumnName = "WinCount")]
	public int WinCount { get; set; }

	[SugarColumn(ColumnName = "LoseCount")]
	public int LoseCount { get; set; }

	[SugarColumn(ColumnName = "AttackWin")]
	public int AttackWin { get; set; }

	[SugarColumn(ColumnName = "AttackLose")]
	public int AttackLose { get; set; }

	[SugarColumn(ColumnName = "DefenseWin")]
	public int DefenseWin { get; set; }

	[SugarColumn(ColumnName = "DefenseLose")]
	public int DefenseLose { get; set; }

	[SugarColumn(ColumnName = "ApFree")]
	public int ApFree { get; set; } = 10;

	[SugarColumn(ColumnName = "ApBuyCount")]
	public int ApBuyCount { get; set; }

	[SugarColumn(ColumnName = "ApBuyDayKey")]
	public int ApBuyDayKey { get; set; }

	[SugarColumn(ColumnName = "MatchReloadCount")]
	public int MatchReloadCount { get; set; }

	[SugarColumn(ColumnName = "SeasonRewardClaimed")]
	public bool SeasonRewardClaimed { get; set; }

	[SugarColumn(ColumnName = "PresetSlotCount")]
	public int PresetSlotCount { get; set; } = 10;

	[SugarColumn(ColumnName = "DeckBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? DeckBase64 { get; set; }

	[SugarColumn(ColumnName = "AttackBlessCsv", IsNullable = true)]
	public string? AttackBlessCsv { get; set; }

	[SugarColumn(ColumnName = "DefenseBlessCsv", IsNullable = true)]
	public string? DefenseBlessCsv { get; set; }

	[SugarColumn(ColumnName = "PromotionRewardsCsv", IsNullable = true)]
	public string? PromotionRewardsCsv { get; set; }

	[SugarColumn(ColumnName = "AttackResetDate")]
	public long AttackResetDate { get; set; }

	[SugarColumn(ColumnName = "DefenseResetDate")]
	public long DefenseResetDate { get; set; }
}

[SugarTable("ColosseumPreset")]
public class ColosseumPresetDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "Slot")]
	public int Slot { get; set; }

	[SugarColumn(ColumnName = "Name", IsNullable = true)]
	public string? Name { get; set; }

	[SugarColumn(ColumnName = "ResourceId")]
	public int ResourceId { get; set; }

	[SugarColumn(ColumnName = "ResourceColor")]
	public int ResourceColor { get; set; }

	[SugarColumn(ColumnName = "DataBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? DataBase64 { get; set; }
}

[SugarTable("ColosseumHistory")]
public class ColosseumHistoryDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "EnemyUid")]
	public long EnemyUid { get; set; }

	[SugarColumn(ColumnName = "EnemyUserId", IsNullable = true)]
	public string? EnemyUserId { get; set; }

	[SugarColumn(ColumnName = "BattleResult")]
	public int BattleResult { get; set; }

	[SugarColumn(ColumnName = "ChangeVp")]
	public int ChangeVp { get; set; }

	[SugarColumn(ColumnName = "TimeValue")]
	public long TimeValue { get; set; }
}

[SugarTable("TotalWarExtraState")]
public class TotalWarExtraStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "DailyRewardDayKey")]
	public int DailyRewardDayKey { get; set; }

	[SugarColumn(ColumnName = "EquipBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? EquipBase64 { get; set; }
}
