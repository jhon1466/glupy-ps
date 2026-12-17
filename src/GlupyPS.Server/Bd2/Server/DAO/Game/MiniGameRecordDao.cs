using SqlSugar;

namespace Bd2.Server.DAO.Game;

// Estado de cada minijuego por jugador y evento.
// Game: nombre del juego; Key: subclave (canción, fase, monstruo, mejora...); Best/Value: récord y valor actual;
// Data: estado en JSON (tablero de bingo, partida en curso, recompensas cobradas...).
[SugarTable("MiniGameRecord")]
public class MiniGameRecordDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	public long Uid { get; set; }

	public string Game { get; set; } = "";

	public int ScheduleId { get; set; }

	public int Key { get; set; }

	[SugarColumn(DefaultValue = "0")]
	public long Best { get; set; }

	[SugarColumn(DefaultValue = "0")]
	public long Value { get; set; }

	[SugarColumn(IsNullable = true, ColumnDataType = "TEXT")]
	public string? Data { get; set; }

	[SugarColumn(DefaultValue = "0")]
	public long UpdateTime { get; set; }
}
