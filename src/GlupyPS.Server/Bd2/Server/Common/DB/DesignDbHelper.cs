using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Data.SQLite;
using System.IO;
using Google.Protobuf;

namespace Bd2.Server.Common.DB;

public static class DesignDbHelper
{
	public sealed record RawTableRow(long Id, byte[] ProtoBuf);

	public static string DesignDbDirectory { get; set; } = "design_dbs";

	public static List<RawTableRow> LoadRawFromCommon(string tableName)
	{
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Expected Obj, but got Unknown
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Expected Obj, but got Unknown
		List<RawTableRow> list = new List<RawTableRow>();
		SQLiteConnection val = new SQLiteConnection("Data Source=" + GetCommonDbPath() + ";Version=3;Read Only=True;");
		try
		{
			((DbConnection)(object)val).Open();
			SQLiteCommand val2 = new SQLiteCommand("SELECT id, ProtoBuf FROM [" + tableName + "]", val);
			try
			{
				SQLiteDataReader val3 = val2.ExecuteReader();
				try
				{
					while (((DbDataReader)(object)val3).Read())
					{
						list.Add(new RawTableRow(Convert.ToInt64(((DbDataReader)(object)val3)["id"]), (byte[])((DbDataReader)(object)val3)["ProtoBuf"]));
					}
					return list;
				}
				finally
				{
					((IDisposable)val3)?.Dispose();
				}
			}
			finally
			{
				((IDisposable)val2)?.Dispose();
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	public static List<T> LoadFromCommon<T>(string tableName, MessageParser<T> parser) where T : IMessage<T>
	{
		return LoadFromDb<T>(GetCommonDbPath(), tableName, parser);
	}

	public static List<T> LoadFromPack<T>(int packId, string tableName, MessageParser<T> parser) where T : IMessage<T>
	{
		return LoadFromDb<T>(GetPackDbPath(packId), tableName, parser);
	}

	public static List<T> LoadFromDb<T>(string dbPath, string tableName, MessageParser<T> parser) where T : IMessage<T>
	{
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Expected Obj, but got Unknown
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Expected Obj, but got Unknown
		List<T> list = new List<T>();
		string text = "Data Source=" + dbPath + ";Version=3;Read Only=True;";
		SQLiteConnection val = new SQLiteConnection(text);
		try
		{
			((DbConnection)(object)val).Open();
			SQLiteCommand val2 = new SQLiteCommand("SELECT ProtoBuf FROM [" + tableName + "]", val);
			try
			{
				SQLiteDataReader val3 = val2.ExecuteReader();
				try
				{
					while (((DbDataReader)(object)val3).Read())
					{
						byte[] array = (byte[])((DbDataReader)(object)val3)["ProtoBuf"];
						list.Add(parser.ParseFrom(array));
					}
					return list;
				}
				finally
				{
					((IDisposable)val3)?.Dispose();
				}
			}
			finally
			{
				((IDisposable)val2)?.Dispose();
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	public static string GetCommonDbPath()
	{
		return Path.Combine(DesignDbDirectory, "common_v1.db");
	}

	public static string GetPackDbPath(int packId)
	{
		return Path.Combine(DesignDbDirectory, $"pack{packId}_v1.db");
	}

	public static void ValidateDesignDbDirectory()
	{
		if (!Directory.Exists(DesignDbDirectory))
		{
			throw new DirectoryNotFoundException($"Design database directory not found: '{Path.GetFullPath(DesignDbDirectory)}'. Run 'python tools/setup_design_db.py' to populate the DesignDb/ folder, then rebuild the project.");
		}
		string commonDbPath = GetCommonDbPath();
		if (!File.Exists(commonDbPath))
		{
			throw new FileNotFoundException("Common design database not found: '" + Path.GetFullPath(commonDbPath) + "'. Run 'python tools/setup_design_db.py' first.");
		}
		string[] files = Directory.GetFiles(DesignDbDirectory, "*.db");
		Console.WriteLine($"[DesignDbHelper] Loaded {files.Length} design DB files from '{Path.GetFullPath(DesignDbDirectory)}'");
	}
}
