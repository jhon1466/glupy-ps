using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Bd2.Server.Common;
using Bd2.Server.Common.DB;
using Bd2.Server.DAO.Account;
using Bd2.Server.DAO.Game;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using SqlSugar.Extensions;

namespace Bd2.Server.Config;

public static class SqlsugarSetup
{
	public static void AddSqlsugarSetup(this IServiceCollection services)
	{
		if (services == null)
		{
			throw new ArgumentNullException("services");
		}
		if (!string.IsNullOrEmpty(AppSettings.app("MainDB")))
		{
			MainDb.CurrentDbConnId = AppSettings.app("MainDB");
		}
		BaseDBConfig.MutiConnectionString.allDbs.ForEach((MutiDBOperate m) =>
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			//IL_001b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0027: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			//IL_003a: Unknown result type (might be due to invalid IL or missing references)
			//IL_003c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0041: Unknown result type (might be due to invalid IL or missing references)
			//IL_0042: Unknown result type (might be due to invalid IL or missing references)
			//IL_0047: Unknown result type (might be due to invalid IL or missing references)
			//IL_004e: Unknown result type (might be due to invalid IL or missing references)
			//IL_005a: Expected Obj, but got Unknown
			//IL_005b: Expected Obj, but got Unknown
			ConnectionConfig val = new ConnectionConfig
			{
				ConfigId = UtilExtensions.ObjToString((object)m.ConnId).ToLower(),
				ConnectionString = m.Connection,
				DbType = (DbType)m.DbType,
				IsAutoCloseConnection = true,
				InitKeyType = (InitKeyType)1,
				MoreSettings = new ConnMoreSettings
				{
					IsAutoRemoveDataCache = true,
					SqlServerCodeFirstNvarchar = true
				}
			};
			if ("log".Equals(m.ConnId.ToLower()))
			{
				BaseDBConfig.LogConfig = val;
			}
			else
			{
				BaseDBConfig.ValidConfig.Add(val);
			}
			BaseDBConfig.AllConfigs.Add(val);
		});
		if (BaseDBConfig.LogConfig == null)
		{
			throw new ApplicationException("未配置Log库连接");
		}
		services.AddSingleton((IServiceProvider provider) =>
		{
			//IL_0024: Unknown result type (might be due to invalid IL or missing references)
			//IL_002a: Expected Obj, but got Unknown
			SqlSugarScope val = new SqlSugarScope(BaseDBConfig.AllConfigs, (Action<SqlSugarClient>)((SqlSugarClient db) =>
			{
				BaseDBConfig.ValidConfig.ForEach((ConnectionConfig config) =>
				{
					db.GetConnectionScope(config.ConfigId);
				});
			}));
			InitAllDaoTables(val);
			SeedScheduleInfoData(val);
			SeedAdminAccount(val);
			return (ISqlSugarClient)(object)val;
		});
	}

	private static void InitAllDaoTables(SqlSugarScope sqlSugar)
	{
		Type[] array = (from t in AppDomain.CurrentDomain.GetAssemblies().SelectMany((Assembly a) =>
			{
				try
				{
					return a.GetTypes();
				}
				catch (ReflectionTypeLoadException ex2)
				{
					return ex2.Types.Where((Type t) => t != null);
				}
			})
			where t != null && t.IsClass && !t.IsAbstract && ((MemberInfo)t).GetCustomAttribute<SugarTable>() != null && t.Namespace != null && (t.Namespace == "Bd2.Server.DAO" || t.Namespace.StartsWith("Bd2.Server.DAO."))
			select t).ToArray();
		Console.WriteLine($"[CodeFirst] 扫描到实体类数量: {array.Length}");
		try
		{
			SqlSugarScopeProvider connectionScope = sqlSugar.GetConnectionScope((object)"main");
			if (connectionScope != null && array.Length != 0)
			{
				connectionScope.CodeFirst.InitTables(array);
				Console.WriteLine("[CodeFirst] Main 库表结构初始化成功！");
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[CodeFirst Error] Main 库初始化表失败: " + ex.Message + "\n" + ex.StackTrace);
		}
	}

	private static void SeedScheduleInfoData(SqlSugarScope sqlSugar)
	{
		try
		{
			SqlSugarScopeProvider connectionScope = sqlSugar.GetConnectionScope((object)"main");
			if (connectionScope == null)
			{
				return;
			}
			List<int> existingIds = connectionScope.Queryable<ScheduleInfoDao>().Select<int>((Expression<Func<ScheduleInfoDao, int>>)((ScheduleInfoDao x) => x.Id)).ToList();
			long num = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			long currentStartTime = num;
			long num2 = num + 7776000000L;
			List<ScheduleInfoDao> source = new List<ScheduleInfoDao>
			{
				new ScheduleInfoDao
				{
					Id = 1,
					CurrentSeason = 1,
					CurrentStartTime = currentStartTime,
					CurrentEndTime = num2,
					NextSeason = 2,
					NextStartTime = num2,
					NextEndTime = num2 + 7776000000L
				},
				new ScheduleInfoDao
				{
					Id = 2,
					CurrentSeason = 1,
					CurrentStartTime = currentStartTime,
					CurrentEndTime = num2,
					NextSeason = 2,
					NextStartTime = num2,
					NextEndTime = num2 + 7776000000L
				},
				new ScheduleInfoDao
				{
					Id = 3,
					CurrentSeason = 1,
					CurrentStartTime = currentStartTime,
					CurrentEndTime = num2,
					NextSeason = 0,
					NextStartTime = 0L,
					NextEndTime = 0L
				},
				new ScheduleInfoDao
				{
					Id = 4,
					CurrentSeason = 1,
					CurrentStartTime = currentStartTime,
					CurrentEndTime = num2,
					NextSeason = 0,
					NextStartTime = 0L,
					NextEndTime = 0L
				},
				new ScheduleInfoDao
				{
					Id = 5,
					CurrentSeason = 1,
					CurrentStartTime = currentStartTime,
					CurrentEndTime = num2,
					NextSeason = 2,
					NextStartTime = num2,
					NextEndTime = num2 + 7776000000L
				},
				new ScheduleInfoDao
				{
					Id = 6,
					CurrentSeason = 1,
					CurrentStartTime = currentStartTime,
					CurrentEndTime = num2,
					NextSeason = 2,
					NextStartTime = num2,
					NextEndTime = num2 + 7776000000L
				},
				new ScheduleInfoDao
				{
					Id = 7,
					CurrentSeason = 1,
					CurrentStartTime = currentStartTime,
					CurrentEndTime = num2,
					NextSeason = 0,
					NextStartTime = 0L,
					NextEndTime = 0L
				},
				new ScheduleInfoDao
				{
					Id = 8,
					CurrentSeason = 1,
					CurrentStartTime = currentStartTime,
					CurrentEndTime = num2,
					NextSeason = 2,
					NextStartTime = num2,
					NextEndTime = num2 + 7776000000L
				},
				new ScheduleInfoDao
				{
					Id = 9,
					CurrentSeason = 1,
					CurrentStartTime = currentStartTime,
					CurrentEndTime = num2,
					NextSeason = 2,
					NextStartTime = num2,
					NextEndTime = num2 + 7776000000L
				}
			};
			List<ScheduleInfoDao> list = source.Where((ScheduleInfoDao s) => !existingIds.Contains(s.Id)).ToList();
			if (list.Count > 0)
			{
				connectionScope.Insertable<ScheduleInfoDao>(list).ExecuteCommand();
				Console.WriteLine($"[SeedData] ScheduleInfo 表插入 {list.Count} 条记录 (Id: {string.Join(", ", list.Select((ScheduleInfoDao x) => x.Id))})");
			}
			else
			{
				Console.WriteLine("[SeedData] ScheduleInfo 表已有所有必要记录，跳过初始化");
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[SeedData Error] ScheduleInfo 种子数据初始化失败: " + ex.Message);
		}
	}

	private static void SeedAdminAccount(SqlSugarScope sqlSugar)
	{
		try
		{
			SqlSugarScopeProvider connectionScope = sqlSugar.GetConnectionScope((object)"main");
			if (connectionScope == null)
			{
				return;
			}
			bool hasAdmin = connectionScope.Queryable<AccountDao>().Any((Expression<Func<AccountDao, bool>>)((AccountDao x) => x.Role >= 1));
			if (!hasAdmin)
			{
				connectionScope.Insertable(new AccountDao
				{
					UserName = "admin",
					Password = "admin1234",
					Role = 1
				}).ExecuteCommand();
				Console.WriteLine("[SeedData] Cuenta de administrador inicial creada: admin");
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[SeedData Error] No se pudo crear la cuenta de administrador inicial: " + ex.Message);
		}
	}
}
