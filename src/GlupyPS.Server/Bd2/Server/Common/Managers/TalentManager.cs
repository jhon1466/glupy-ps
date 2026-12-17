using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Data.SQLite;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Design.common;
using Google.Protobuf;

namespace Bd2.Server.Common.Managers;

public class TalentManager
{
	private static List<TalentTable> _talentList;

	private static List<TalentSkillTable> _talentSkillList;

	private static List<TalentGrowthTable> _talentGrowthList;

	private static readonly Lazy<List<AlchemyTable>> _alchemyTables;

	static TalentManager()
	{
		_alchemyTables = new Lazy<List<AlchemyTable>>(() => DesignDbHelper.LoadFromCommon<AlchemyTable>("AlchemyTable", AlchemyTable.Parser));
		try
		{
			_talentList = DesignDbHelper.LoadFromCommon<TalentTable>("TalentTable", TalentTable.Parser);
			_talentSkillList = DesignDbHelper.LoadFromCommon<TalentSkillTable>("TalentSkillTable", TalentSkillTable.Parser);
			_talentGrowthList = DesignDbHelper.LoadFromCommon<TalentGrowthTable>("TalentGrowthTable", TalentGrowthTable.Parser);
		}
		catch (Exception value)
		{
			Console.WriteLine(value);
			throw;
		}
	}

	public static TalentTable GetTalent(int id)
	{
		return _talentList.FirstOrDefault((TalentTable x) => x.Id == id);
	}

	public static TalentSkillTable GetTalentSkill(int groupId, int level)
	{
		return _talentSkillList.FirstOrDefault((TalentSkillTable x) => x.Id == level && x.GroupId == groupId);
	}

	public static TalentGrowthTable GetTalentGrowth(int groupId, int level)
	{
		return _talentGrowthList.FirstOrDefault((TalentGrowthTable x) => x.Id == level && x.GroupId == groupId);
	}

	public static AlchemyTable GetAlchemyTableById(int id)
	{
		return _alchemyTables.Value.FirstOrDefault((AlchemyTable x) => x.Id == id);
	}

	private static List<TalentTable> LoadTalentTables()
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Expected Obj, but got Unknown
		List<TalentTable> list = new List<TalentTable>();
		SQLiteConnection val = OpenCommonDb();
		try
		{
			SQLiteCommand val2 = new SQLiteCommand("SELECT id, talentSkillGroupId, ProtoBuf FROM TalentTable", val);
			try
			{
				SQLiteDataReader val3 = val2.ExecuteReader();
				try
				{
					while (((DbDataReader)(object)val3).Read())
					{
						TalentTable talentTable = new TalentTable
						{
							Id = Convert.ToInt32(((DbDataReader)(object)val3)["id"]),
							TalentSkillGroupId = Convert.ToInt32(((DbDataReader)(object)val3)["talentSkillGroupId"])
						};
						ReadTalentBlob((byte[])((DbDataReader)(object)val3)["ProtoBuf"], talentTable);
						list.Add(talentTable);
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

	private static List<TalentSkillTable> LoadTalentSkillTables()
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Expected Obj, but got Unknown
		List<TalentSkillTable> list = new List<TalentSkillTable>();
		SQLiteConnection val = OpenCommonDb();
		try
		{
			SQLiteCommand val2 = new SQLiteCommand("SELECT groupId, id, classType, ProtoBuf FROM TalentSkillTable", val);
			try
			{
				SQLiteDataReader val3 = val2.ExecuteReader();
				try
				{
					while (((DbDataReader)(object)val3).Read())
					{
						TalentSkillTable talentSkillTable = new TalentSkillTable
						{
							GroupId = Convert.ToInt32(((DbDataReader)(object)val3)["groupId"]),
							Id = Convert.ToInt32(((DbDataReader)(object)val3)["id"]),
							ClassType = Convert.ToInt32(((DbDataReader)(object)val3)["classType"])
						};
						ReadTalentSkillBlob((byte[])((DbDataReader)(object)val3)["ProtoBuf"], talentSkillTable);
						list.Add(talentSkillTable);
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

	private static SQLiteConnection OpenCommonDb()
	{
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_001a: Expected Obj, but got Unknown
		SQLiteConnection val = new SQLiteConnection("Data Source=" + DesignDbHelper.GetCommonDbPath() + ";Version=3;Read Only=True;");
		((DbConnection)(object)val).Open();
		return val;
	}

	private static void ReadTalentBlob(byte[] bytes, TalentTable row)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Expected Obj, but got Unknown
		CodedInputStream val = new CodedInputStream(bytes);
		try
		{
			while (!val.IsAtEnd)
			{
				uint num = val.ReadTag();
				if (num == 40)
				{
					row.GrowthGroupId = val.ReadInt32();
				}
				else
				{
					val.SkipLastField();
				}
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private static void ReadTalentSkillBlob(byte[] bytes, TalentSkillTable row)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Expected Obj, but got Unknown
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Expected Obj, but got Unknown
		CodedInputStream val = new CodedInputStream(bytes);
		try
		{
			while (!val.IsAtEnd)
			{
				switch (val.ReadTag())
				{
				case 40u:
					row.GetExp = val.ReadInt32();
					break;
				case 114u:
				{
					ByteString val2 = val.ReadBytes();
					CodedInputStream val3 = new CodedInputStream(val2.ToByteArray());
					try
					{
						while (!val3.IsAtEnd)
						{
							row.ValueList.Add(val3.ReadFloat());
						}
					}
					finally
					{
						((IDisposable)val3)?.Dispose();
					}
					break;
				}
				default:
					val.SkipLastField();
					break;
				}
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}
}
