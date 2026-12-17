using SqlSugar;

namespace Bd2.Server.DAO.Game;

// Cada pez capturado que está en el inventario de pesca.
[SugarTable("FishingFish")]
public class FishingFishDao
{
	[SugarColumn(ColumnName = "InvenIndex", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long InvenIndex { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "FishId")]
	public int FishId { get; set; }

	[SugarColumn(ColumnName = "Size")]
	public int Size { get; set; }

	[SugarColumn(ColumnName = "TimeValue")]
	public long TimeValue { get; set; }

	[SugarColumn(ColumnName = "IsLock")]
	public int IsLock { get; set; }
}

// Compras en la tienda de pesca, con su periodo de reinicio.
[SugarTable("FishingShopBuy")]
public class FishingShopBuyDao
{
	[SugarColumn(ColumnName = "Uid", IsPrimaryKey = true, ColumnDataType = "INTEGER")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "GroupId", IsPrimaryKey = true)]
	public int GroupId { get; set; }

	[SugarColumn(ColumnName = "ShopId", IsPrimaryKey = true)]
	public int ShopId { get; set; }

	[SugarColumn(ColumnName = "BuyCount")]
	public int BuyCount { get; set; }

	// Momento a partir del cual el contador deja de valer (0 = nunca).
	[SugarColumn(ColumnName = "ResetTime")]
	public long ResetTime { get; set; }
}
