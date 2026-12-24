using SqlSugar;

namespace Bd2.Server.DAO.Game;

// Estado de cada banner por jugador: puntos de canje, tiradas y ofertas diarias usadas.
[SugarTable("GachaUserState")]
public class GachaUserDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "GroupId")]
	public int GroupId { get; set; }

	[SugarColumn(ColumnName = "Point")]
	public int Point { get; set; }

	[SugarColumn(ColumnName = "TotalBuyCount")]
	public int TotalBuyCount { get; set; }

	[SugarColumn(ColumnName = "DayKey")]
	public int DayKey { get; set; }

	[SugarColumn(ColumnName = "OneFree")]
	public int OneFree { get; set; }

	[SugarColumn(ColumnName = "OneCash")]
	public int OneCash { get; set; }

	[SugarColumn(ColumnName = "TenFree")]
	public int TenFree { get; set; }

	[SugarColumn(ColumnName = "TenCash")]
	public int TenCash { get; set; }
}
