using SqlSugar;

namespace Bd2.Server.DAO.Game;

[SugarTable("MonsterHuntScheduleHistory")]
public class MonsterHuntScheduleHistoryDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Season")]
	public int Season { get; set; }

	[SugarColumn(ColumnName = "MonsterHuntId")]
	public int MonsterHuntId { get; set; }
}
