using SqlSugar;

namespace Bd2.Server.DAO.Game;

[SugarTable("HuntDispatchRun")]
public class HuntDispatchRunDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "GroupId")]
	public int GroupId { get; set; }

	[SugarColumn(ColumnName = "DispatchId")]
	public int DispatchId { get; set; }

	[SugarColumn(ColumnName = "Count")]
	public int Count { get; set; }

	[SugarColumn(ColumnName = "StartTime")]
	public long StartTime { get; set; }

	[SugarColumn(ColumnName = "EndTime")]
	public long EndTime { get; set; }

	[SugarColumn(ColumnName = "DecreaseFreeAp")]
	public int DecreaseFreeAp { get; set; }

	[SugarColumn(ColumnName = "DecreaseCashAp")]
	public int DecreaseCashAp { get; set; }
}

[SugarTable("MonsterHuntTeamDeck")]
public class MonsterHuntTeamDeckDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "Team")]
	public int Team { get; set; }

	[SugarColumn(ColumnName = "DataBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? DataBase64 { get; set; }
}

[SugarTable("MonsterHuntPreset")]
public class MonsterHuntPresetDao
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

[SugarTable("MonsterHuntProgress")]
public class MonsterHuntProgressDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "Season")]
	public int Season { get; set; } = 1;

	[SugarColumn(ColumnName = "MonsterHuntId")]
	public int MonsterHuntId { get; set; } = 1;

	[SugarColumn(ColumnName = "Level")]
	public int Level { get; set; } = 1;

	[SugarColumn(ColumnName = "StartHp")]
	public long StartHp { get; set; } = 100000;

	[SugarColumn(ColumnName = "HighestFirstTurnDamage")]
	public long HighestFirstTurnDamage { get; set; }

	[SugarColumn(ColumnName = "HighestHp")]
	public long HighestHp { get; set; }

	[SugarColumn(ColumnName = "HighestHpDate")]
	public long HighestHpDate { get; set; }

	[SugarColumn(ColumnName = "CurrentLevelHighestDamage")]
	public long CurrentLevelHighestDamage { get; set; }

	[SugarColumn(ColumnName = "DailyHighestDamage")]
	public long DailyHighestDamage { get; set; }

	[SugarColumn(ColumnName = "SeasonRewardClaimed")]
	public bool SeasonRewardClaimed { get; set; }

	[SugarColumn(ColumnName = "DailyRewardLevel")]
	public int DailyRewardLevel { get; set; }

	[SugarColumn(ColumnName = "DailyRewardDayKey")]
	public int DailyRewardDayKey { get; set; }

	[SugarColumn(ColumnName = "DailyRewardDate")]
	public long DailyRewardDate { get; set; }

	[SugarColumn(ColumnName = "PresetSlotCount")]
	public int PresetSlotCount { get; set; } = 10;
}
