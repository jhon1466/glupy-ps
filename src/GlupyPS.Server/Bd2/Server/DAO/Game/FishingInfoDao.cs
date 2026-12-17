using SqlSugar;

namespace Bd2.Server.DAO.Game;

[SugarTable("FishingInfo")]
public class FishingInfoDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "Exp")]
	public int Exp { get; set; }

	[SugarColumn(ColumnName = "Level")]
	public int Level { get; set; }

	[SugarColumn(ColumnName = "BoatLevel")]
	public int BoatLevel { get; set; }

	[SugarColumn(ColumnName = "BoatSkinId")]
	public int BoatSkinId { get; set; }

	[SugarColumn(ColumnName = "UseRodInvenIndex")]
	public long UseRodInvenIndex { get; set; }

	[SugarColumn(ColumnName = "MultiApResetTime")]
	public long MultiApResetTime { get; set; }

	[SugarColumn(ColumnName = "MapId", IsNullable = true)]
	public string? MapId { get; set; }

	[SugarColumn(ColumnName = "BoatSkinIds", IsNullable = true)]
	public string? BoatSkinIds { get; set; }

	[SugarColumn(ColumnName = "FishInvenSlot", DefaultValue = "0")]
	public int FishInvenSlot { get; set; }

	[SugarColumn(ColumnName = "ItemInvenSlot", DefaultValue = "0")]
	public int ItemInvenSlot { get; set; }

	[SugarColumn(ColumnName = "MultiAp", DefaultValue = "0")]
	public int MultiAp { get; set; }

	// Mapa actual del viaje (fila de FishingMapTable: grupo + id).
	[SugarColumn(ColumnName = "CurMapGroup", DefaultValue = "0")]
	public int CurMapGroup { get; set; }

	[SugarColumn(ColumnName = "CurMapSub", DefaultValue = "0")]
	public int CurMapSub { get; set; }

	[SugarColumn(ColumnName = "CastingId", DefaultValue = "0")]
	public int CastingId { get; set; }

	// Pez enganchado pendiente de sacar (BiteStart -> BiteEnd).
	[SugarColumn(ColumnName = "PendingFishId", DefaultValue = "0")]
	public int PendingFishId { get; set; }

	[SugarColumn(ColumnName = "PendingFishSize", DefaultValue = "0")]
	public int PendingFishSize { get; set; }

	[SugarColumn(ColumnName = "FishHp", DefaultValue = "0")]
	public int FishHp { get; set; }

	[SugarColumn(ColumnName = "FishStamina", DefaultValue = "0")]
	public int FishStamina { get; set; }

	[SugarColumn(ColumnName = "BaitEndTime", DefaultValue = "0")]
	public long BaitEndTime { get; set; }

	// Trampa: última recogida y hasta cuándo se han generado peces.
	[SugarColumn(ColumnName = "TrapReceiptTime", DefaultValue = "0")]
	public long TrapReceiptTime { get; set; }

	[SugarColumn(ColumnName = "TrapGeneratedTime", DefaultValue = "0")]
	public long TrapGeneratedTime { get; set; }
}
