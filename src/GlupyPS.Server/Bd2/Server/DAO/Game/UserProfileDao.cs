using SqlSugar;

namespace Bd2.Server.DAO.Game;

// Datos de la ficha de perfil (GluTalk / tarjeta de jugador).
[SugarTable("UserProfile")]
public class UserProfileDao
{
	[SugarColumn(ColumnName = "Uid", IsPrimaryKey = true, ColumnDataType = "INTEGER")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "Greeting", IsNullable = true)]
	public string Greeting { get; set; }

	[SugarColumn(ColumnName = "TitleId")]
	public int TitleId { get; set; }

	[SugarColumn(ColumnName = "IsAllPrivate")]
	public int IsAllPrivate { get; set; }

	// Listas de enteros separadas por comas.
	[SugarColumn(ColumnName = "Options", IsNullable = true)]
	public string Options { get; set; }

	[SugarColumn(ColumnName = "SortIds", IsNullable = true)]
	public string SortIds { get; set; }

	// IdCardInfo serializado en base64 (protobuf).
	[SugarColumn(ColumnName = "IdCard", IsNullable = true, ColumnDataType = "TEXT")]
	public string IdCard { get; set; }

	[SugarColumn(ColumnName = "TotalBattlePower")]
	public int TotalBattlePower { get; set; }

	[SugarColumn(ColumnName = "LikeCount")]
	public int LikeCount { get; set; }
}

[SugarTable("IdCardShopBuy")]
public class IdCardShopBuyDao
{
	[SugarColumn(ColumnName = "Uid", IsPrimaryKey = true, ColumnDataType = "INTEGER")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "ShopId", IsPrimaryKey = true)]
	public int ShopId { get; set; }

	[SugarColumn(ColumnName = "BuyCount")]
	public int BuyCount { get; set; }
}
