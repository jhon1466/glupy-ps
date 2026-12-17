using SqlSugar;

namespace Bd2.Server.DAO.Game;

[SugarTable("BattleRecord")]
public class BattleRecordDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "BattleMode")]
	public int BattleMode { get; set; }

	[SugarColumn(ColumnName = "ContentId")]
	public int ContentId { get; set; }

	[SugarColumn(ColumnName = "Code", IsNullable = true)]
	public string? Code { get; set; }

	[SugarColumn(ColumnName = "HighestDamage")]
	public long HighestDamage { get; set; }

	[SugarColumn(ColumnName = "RecordBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? RecordBase64 { get; set; }

	[SugarColumn(ColumnName = "UpdatedAt")]
	public long UpdatedAt { get; set; }
}

[SugarTable("BattleReplay")]
public class BattleReplayDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "BattleMode")]
	public int BattleMode { get; set; }

	[SugarColumn(ColumnName = "ContentId")]
	public int ContentId { get; set; }

	[SugarColumn(ColumnName = "ReplayBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? ReplayBase64 { get; set; }

	[SugarColumn(ColumnName = "UpdatedAt")]
	public long UpdatedAt { get; set; }
}

[SugarTable("BattleStatistics")]
public class BattleStatisticsDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "BattleMode")]
	public int BattleMode { get; set; }

	[SugarColumn(ColumnName = "StatsBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? StatsBase64 { get; set; }

	[SugarColumn(ColumnName = "UpdatedAt")]
	public long UpdatedAt { get; set; }
}

[SugarTable("CharAutoReviveState")]
public class CharAutoReviveStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "CanCharAutoRevive")]
	public bool CanCharAutoRevive { get; set; }

	[SugarColumn(ColumnName = "CastingCharInvenIndex")]
	public long CastingCharInvenIndex { get; set; }
}

[SugarTable("CharSpecialScoutState")]
public class CharSpecialScoutStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "AppearCharIds", IsNullable = true)]
	public string? AppearCharIds { get; set; }

	[SugarColumn(ColumnName = "NextAutoResetTime")]
	public long NextAutoResetTime { get; set; }

	[SugarColumn(ColumnName = "ResetCount")]
	public int ResetCount { get; set; }

	[SugarColumn(ColumnName = "DayKey")]
	public int DayKey { get; set; }
}

[SugarTable("CharVoteEntry")]
public class CharVoteEntryDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "EventId")]
	public int EventId { get; set; }

	[SugarColumn(ColumnName = "Round")]
	public int Round { get; set; }

	[SugarColumn(ColumnName = "CandidateId")]
	public int CandidateId { get; set; }

	[SugarColumn(ColumnName = "NormalCount")]
	public int NormalCount { get; set; }

	[SugarColumn(ColumnName = "AdditionalCount")]
	public int AdditionalCount { get; set; }

	[SugarColumn(ColumnName = "TotalCount")]
	public int TotalCount { get; set; }
}

[SugarTable("CharVoteFavorite")]
public class CharVoteFavoriteDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "CandidateId")]
	public int CandidateId { get; set; }
}

[SugarTable("TalentSlot")]
public class TalentSlotDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "CharIdsCsv", IsNullable = true)]
	public string? CharIdsCsv { get; set; }
}
