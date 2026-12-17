using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Google.Protobuf;

namespace Bd2.Server.Common.DB;

// Tablas de diseño en memoria: se leen de common_v1.db una sola vez.
public static class DesignCache
{
	private static readonly ConcurrentDictionary<string, object> _tables = new ConcurrentDictionary<string, object>();

	public static List<T> Get<T>(string tableName, MessageParser<T> parser) where T : IMessage<T>
	{
		return (List<T>)_tables.GetOrAdd(tableName + "|" + typeof(T).FullName, (string _) => DesignDbHelper.LoadFromCommon(tableName, parser));
	}

	public static void Clear()
	{
		_tables.Clear();
	}
}

// Tiempos de reinicio diarios/semanales/mensuales (hora del servidor, UTC).
public static class ResetTimes
{
	public static long NowMs()
	{
		return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
	}

	public static long NextDaily()
	{
		DateTime now = DateTime.UtcNow;
		return new DateTimeOffset(now.Date.AddDays(1)).ToUnixTimeMilliseconds();
	}

	public static long NextWeekly()
	{
		DateTime now = DateTime.UtcNow;
		int days = ((int)DayOfWeek.Monday - (int)now.DayOfWeek + 7) % 7;
		if (days == 0)
		{
			days = 7;
		}
		return new DateTimeOffset(now.Date.AddDays(days)).ToUnixTimeMilliseconds();
	}

	public static long NextMonthly()
	{
		DateTime now = DateTime.UtcNow;
		return new DateTimeOffset(new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1)).ToUnixTimeMilliseconds();
	}

	// Fin del periodo según Define_PurchaseLimitType (1 diario, 2 semanal, 3 mensual; 0/4 sin reinicio).
	public static long ForLimitType(int limitType)
	{
		switch (limitType)
		{
		case 1:
			return NextDaily();
		case 2:
			return NextWeekly();
		case 3:
			return NextMonthly();
		default:
			return 0L;
		}
	}
}
