using SqlSugar;

namespace Bd2.Server.DAO.Game;

// Estado completo de Life de un jugador. State = LifeInfoResponse y Action = LifeActionInfoResponse,
// ambos serializados en protobuf (base64). Los objetos de inventario van en ItemInfo.
[SugarTable("LifeState")]
public class LifeStateDao
{
	[SugarColumn(ColumnName = "Uid", IsPrimaryKey = true, ColumnDataType = "INTEGER")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "State", IsNullable = true, ColumnDataType = "TEXT")]
	public string State { get; set; }

	[SugarColumn(ColumnName = "Action", IsNullable = true, ColumnDataType = "TEXT")]
	public string Action { get; set; }

	[SugarColumn(ColumnName = "NextIndex")]
	public int NextIndex { get; set; }

	[SugarColumn(ColumnName = "NextBattleId")]
	public long NextBattleId { get; set; }

	[SugarColumn(ColumnName = "NextArtifactId")]
	public long NextArtifactId { get; set; }

	// Gacha de ayudantes pendiente por hueco: LifeHelperGachaDBInfo en base64, separados por ';'.
	[SugarColumn(ColumnName = "Pending", IsNullable = true, ColumnDataType = "TEXT")]
	public string Pending { get; set; }
}

[SugarTable("LifeShopBuy")]
public class LifeShopBuyDao
{
	[SugarColumn(ColumnName = "Uid", IsPrimaryKey = true, ColumnDataType = "INTEGER")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "GroupId", IsPrimaryKey = true)]
	public int GroupId { get; set; }

	[SugarColumn(ColumnName = "ShopId", IsPrimaryKey = true)]
	public int ShopId { get; set; }

	[SugarColumn(ColumnName = "BuyCount")]
	public int BuyCount { get; set; }

	[SugarColumn(ColumnName = "ResetTime")]
	public long ResetTime { get; set; }
}
