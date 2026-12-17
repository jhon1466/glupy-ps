using SqlSugar;

namespace Bd2.Server.DAO.Game;

[SugarTable("IbState")]
public class IbStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "DungeonId")]
	public int DungeonId { get; set; }

	[SugarColumn(ColumnName = "StageId")]
	public int StageId { get; set; }

	[SugarColumn(ColumnName = "Life")]
	public int Life { get; set; }

	[SugarColumn(ColumnName = "Coin")]
	public int Coin { get; set; }

	[SugarColumn(ColumnName = "Season")]
	public int Season { get; set; } = 1;

	[SugarColumn(ColumnName = "ShopReloadCount")]
	public int ShopReloadCount { get; set; }

	[SugarColumn(ColumnName = "IsStageEnter")]
	public bool IsStageEnter { get; set; }

	[SugarColumn(ColumnName = "ClearedDungeonsCsv", IsNullable = true)]
	public string? ClearedDungeonsCsv { get; set; }

	[SugarColumn(ColumnName = "ItemsJson", ColumnDataType = "TEXT", IsNullable = true)]
	public string? ItemsJson { get; set; }

	[SugarColumn(ColumnName = "DeckJson", ColumnDataType = "TEXT", IsNullable = true)]
	public string? DeckJson { get; set; }

	[SugarColumn(ColumnName = "ShopJson", ColumnDataType = "TEXT", IsNullable = true)]
	public string? ShopJson { get; set; }

	[SugarColumn(ColumnName = "NextItemIndex")]
	public long NextItemIndex { get; set; } = 1;
}
