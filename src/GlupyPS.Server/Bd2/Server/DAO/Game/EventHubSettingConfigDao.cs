using SqlSugar;

namespace Bd2.Server.DAO.Game;

[SugarTable("EventHubSettingConfig")]
public class EventHubSettingConfigDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "HubUid")]
	public int HubUid { get; set; }

	[SugarColumn(ColumnName = "Slot")]
	public int Slot { get; set; }

	[SugarColumn(ColumnName = "HubContentType")]
	public int HubContentType { get; set; }

	[SugarColumn(ColumnName = "EventUids", IsNullable = true)]
	public string? EventUids { get; set; }
}
