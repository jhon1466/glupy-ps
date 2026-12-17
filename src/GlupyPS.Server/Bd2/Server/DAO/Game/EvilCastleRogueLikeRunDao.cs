using SqlSugar;

namespace Bd2.Server.DAO.Game;

// Partida en curso del roguelike de Evil Castle. State = EvilCastleRogueLikeInfoResponse (protobuf base64);
// Meta = contadores de la partida (JSON) para calcular la puntuación final.
[SugarTable("EvilCastleRogueLikeRun")]
public class EvilCastleRogueLikeRunDao
{
	[SugarColumn(ColumnName = "Uid", IsPrimaryKey = true, ColumnDataType = "INTEGER")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "State", IsNullable = true, ColumnDataType = "TEXT")]
	public string State { get; set; }

	[SugarColumn(ColumnName = "Meta", IsNullable = true, ColumnDataType = "TEXT")]
	public string Meta { get; set; }
}
