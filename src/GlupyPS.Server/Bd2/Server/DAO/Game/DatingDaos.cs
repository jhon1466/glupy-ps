using SqlSugar;

namespace Bd2.Server.DAO.Game;

[SugarTable("DatingApState")]
public class DatingApStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "DayKey")]
	public int DayKey { get; set; }

	[SugarColumn(ColumnName = "DailyPurchaseCount")]
	public int DailyPurchaseCount { get; set; }

	[SugarColumn(ColumnName = "ApStack")]
	public int ApStack { get; set; }
}

[SugarTable("DatingEpisodeState")]
public class DatingEpisodeStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "GroupId")]
	public int GroupId { get; set; }

	[SugarColumn(ColumnName = "DatingPoint")]
	public int DatingPoint { get; set; }

	[SugarColumn(ColumnName = "LastClearId")]
	public int LastClearId { get; set; }

	[SugarColumn(ColumnName = "LastMessageGroupId")]
	public int LastMessageGroupId { get; set; }

	[SugarColumn(ColumnName = "LastMessageId")]
	public int LastMessageId { get; set; }

	[SugarColumn(ColumnName = "LastMessageUpdateTime")]
	public long LastMessageUpdateTime { get; set; }
}

[SugarTable("DatingMessageChoice")]
public class DatingMessageChoiceDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "GroupId")]
	public int GroupId { get; set; }

	[SugarColumn(ColumnName = "MessageId")]
	public int MessageId { get; set; }

	[SugarColumn(ColumnName = "SelectTextId")]
	public int SelectTextId { get; set; }

	[SugarColumn(ColumnName = "RewardClaimed")]
	public bool RewardClaimed { get; set; }
}
