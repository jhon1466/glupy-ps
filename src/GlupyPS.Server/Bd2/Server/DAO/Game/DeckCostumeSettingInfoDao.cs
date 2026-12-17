using SqlSugar;

namespace Bd2.Server.DAO.Game;

[SugarTable("DeckCostumeSettingInfo")]
public class DeckCostumeSettingInfoDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "CharInvenIndex")]
	public long CharInvenIndex { get; set; }

	[SugarColumn(ColumnName = "CostumeInvenIndex")]
	public long CostumeInvenIndex { get; set; }

	[SugarColumn(ColumnName = "BurstLevel")]
	public int BurstLevel { get; set; }

	[SugarColumn(ColumnName = "BattleMode", IsNullable = true)]
	public int? BattleMode { get; set; }

	[SugarColumn(ColumnName = "MonsterId", IsNullable = true)]
	public int? MonsterId { get; set; }

	[SugarColumn(ColumnName = "SeqIndex", IsNullable = true)]
	public int? SeqIndex { get; set; }
}
