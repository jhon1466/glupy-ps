using SqlSugar;

namespace Bd2.Server.DAO.Game;

[SugarTable("MyRoomState")]
public class MyRoomStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "PrimaryRoomId")]
	public int PrimaryRoomId { get; set; } = 1;

	[SugarColumn(ColumnName = "AllowScopeType")]
	public int AllowScopeType { get; set; }

	[SugarColumn(ColumnName = "TotalLikeCount")]
	public int TotalLikeCount { get; set; }

	[SugarColumn(ColumnName = "MonthlyLikeCount")]
	public int MonthlyLikeCount { get; set; }

	[SugarColumn(ColumnName = "LikeMonthKey")]
	public int LikeMonthKey { get; set; }

	[SugarColumn(ColumnName = "LastLikeDate")]
	public long LastLikeDate { get; set; }
}

[SugarTable("MyRoomRoom")]
public class MyRoomRoomDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "RoomId")]
	public int RoomId { get; set; }

	[SugarColumn(ColumnName = "Name", IsNullable = true)]
	public string Name { get; set; } = "";

	[SugarColumn(ColumnName = "IsHidden")]
	public bool IsHidden { get; set; }

	[SugarColumn(ColumnName = "DataBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string DataBase64 { get; set; } = "";
}

[SugarTable("MyRoomPreset")]
public class MyRoomPresetDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "PresetType")]
	public int PresetType { get; set; }

	[SugarColumn(ColumnName = "Slot")]
	public int Slot { get; set; }

	[SugarColumn(ColumnName = "Name", IsNullable = true)]
	public string Name { get; set; } = "";

	[SugarColumn(ColumnName = "DataBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string DataBase64 { get; set; } = "";
}

[SugarTable("MyRoomShopBuy")]
public class MyRoomShopBuyDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "ShopId")]
	public int ShopId { get; set; }

	[SugarColumn(ColumnName = "BuyCount")]
	public int BuyCount { get; set; }
}

[SugarTable("MyRoomLikeLog")]
public class MyRoomLikeLogDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "TargetUid")]
	public long TargetUid { get; set; }

	[SugarColumn(ColumnName = "DayKey")]
	public int DayKey { get; set; }

	[SugarColumn(ColumnName = "LikeDate")]
	public long LikeDate { get; set; }
}
