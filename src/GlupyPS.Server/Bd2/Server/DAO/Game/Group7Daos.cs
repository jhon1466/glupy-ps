using SqlSugar;

namespace Bd2.Server.DAO.Game;

[SugarTable("ShopPurchaseRecord")]
public class ShopPurchaseRecordDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "GroupId")]
	public int GroupId { get; set; }

	[SugarColumn(ColumnName = "ProductId")]
	public int ProductId { get; set; }

	[SugarColumn(ColumnName = "SaleGroup")]
	public int SaleGroup { get; set; }

	[SugarColumn(ColumnName = "BuyCount")]
	public int BuyCount { get; set; }
}

[SugarTable("ShopFavorite")]
public class ShopFavoriteDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "ShopId")]
	public int ShopId { get; set; }

	[SugarColumn(ColumnName = "ProductId")]
	public int ProductId { get; set; }
}

[SugarTable("CustomPackageSelection")]
public class CustomPackageSelectionDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "GroupId")]
	public int GroupId { get; set; }

	[SugarColumn(ColumnName = "ProductId")]
	public int ProductId { get; set; }

	[SugarColumn(ColumnName = "SaleGroup")]
	public int SaleGroup { get; set; }

	[SugarColumn(ColumnName = "DataBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? DataBase64 { get; set; }
}

[SugarTable("GachaSelectionState")]
public class GachaSelectionStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "DataBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? DataBase64 { get; set; }
}

[SugarTable("ItemStorage")]
public class ItemStorageDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "Type")]
	public int Type { get; set; }

	[SugarColumn(ColumnName = "Id")]
	public int Id { get; set; }

	[SugarColumn(ColumnName = "Count")]
	public int Count { get; set; }
}

[SugarTable("UserMiscState")]
public class UserMiscStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "ChatAutoTranslate")]
	public int ChatAutoTranslate { get; set; }

	[SugarColumn(ColumnName = "ChatGlobalFlag")]
	public int ChatGlobalFlag { get; set; }

	[SugarColumn(ColumnName = "ChatVisualFlag")]
	public int ChatVisualFlag { get; set; }

	[SugarColumn(ColumnName = "JpBirthDate")]
	public int JpBirthDate { get; set; }

	[SugarColumn(ColumnName = "SquareRewardDayKey")]
	public int SquareRewardDayKey { get; set; }

	[SugarColumn(ColumnName = "QuestRetrySkipPacksCsv", IsNullable = true)]
	public string? QuestRetrySkipPacksCsv { get; set; }

	[SugarColumn(ColumnName = "RecommendDeckOptionJson", IsNullable = true)]
	public string? RecommendDeckOptionJson { get; set; }

	[SugarColumn(ColumnName = "ClaimedKeysJson", ColumnDataType = "TEXT", IsNullable = true)]
	public string? ClaimedKeysJson { get; set; }
}

[SugarTable("RoomChatBlock")]
public class RoomChatBlockDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "TargetUid")]
	public long TargetUid { get; set; }
}

[SugarTable("MissionProgress")]
public class MissionProgressDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "GroupType")]
	public int GroupType { get; set; }

	[SugarColumn(ColumnName = "GroupId")]
	public int GroupId { get; set; }

	[SugarColumn(ColumnName = "MissionId")]
	public int MissionId { get; set; }

	[SugarColumn(ColumnName = "Value")]
	public int Value { get; set; }

	[SugarColumn(ColumnName = "IsComplete")]
	public bool IsComplete { get; set; }
}

[SugarTable("MiniPuzzleState")]
public class MiniPuzzleStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "EventScheduleId")]
	public int EventScheduleId { get; set; }

	[SugarColumn(ColumnName = "ClearCount")]
	public int ClearCount { get; set; }

	[SugarColumn(ColumnName = "OpenedCsv", IsNullable = true)]
	public string? OpenedCsv { get; set; }
}

[SugarTable("SpineRecord")]
public class SpineRecordDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "SpineId")]
	public int SpineId { get; set; }

	[SugarColumn(ColumnName = "Name", IsNullable = true)]
	public string? Name { get; set; }

	[SugarColumn(ColumnName = "DataBase64", ColumnDataType = "TEXT", IsNullable = true)]
	public string? DataBase64 { get; set; }
}

[SugarTable("StatueHitState")]
public class StatueHitStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "StatueId")]
	public int StatueId { get; set; }

	[SugarColumn(ColumnName = "Count")]
	public long Count { get; set; }

	[SugarColumn(ColumnName = "RewardClaimed")]
	public bool RewardClaimed { get; set; }
}

[SugarTable("BackgroundBattleState")]
public class BackgroundBattleStateDao
{
	[SugarColumn(ColumnName = "Index", IsPrimaryKey = true, IsIdentity = true, ColumnDataType = "INTEGER")]
	public long Index { get; set; }

	[SugarColumn(ColumnName = "Uid")]
	public long Uid { get; set; }

	[SugarColumn(ColumnName = "BattleMode")]
	public int BattleMode { get; set; }

	[SugarColumn(ColumnName = "TotalBattleCount")]
	public int TotalBattleCount { get; set; }

	[SugarColumn(ColumnName = "CompletedBattleCount")]
	public int CompletedBattleCount { get; set; }

	[SugarColumn(ColumnName = "WinCount")]
	public int WinCount { get; set; }

	[SugarColumn(ColumnName = "LoseCount")]
	public int LoseCount { get; set; }

	[SugarColumn(ColumnName = "StateType")]
	public int StateType { get; set; }
}
