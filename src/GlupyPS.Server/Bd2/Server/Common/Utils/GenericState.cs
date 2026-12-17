using System;
using System.Collections.Generic;
using Google.Protobuf;
using Google.Protobuf.Reflection;
using Newtonsoft.Json.Linq;
using SqlSugar;

namespace Bd2.Server.Common.Utils;

// Guardado genérico para peticiones que el servidor no implementa con lógica propia.
// Cada petición guarda sus campos (por nombre) para el jugador; las respuestas se rellenan
// con los campos guardados que se llamen igual. Es una aproximación: no aplica reglas del juego.
public static class GenericState
{
	private static readonly HashSet<string> Ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"seq", "id", "type", "count", "index", "idx", "slot", "slotIndex", "page", "groupId", "level",
		"result", "resultType", "errorType", "ownerIndex", "targetOwnerIndex", "uid", "season"
	};

	private static readonly JsonFormatter Formatter = new JsonFormatter(JsonFormatter.Settings.Default.WithFormatDefaultValues(false));

	private static readonly JsonParser Parser = new JsonParser(JsonParser.Settings.Default.WithIgnoreUnknownFields(true));

	private static volatile bool _tableReady;

	public static void EnsureTable(ISqlSugarClient db)
	{
		if (_tableReady)
		{
			return;
		}
		db.Ado.ExecuteCommand("CREATE TABLE IF NOT EXISTS GenericState (Uid INTEGER NOT NULL, Field TEXT NOT NULL, Json TEXT NOT NULL, Source TEXT, UpdateTime INTEGER, PRIMARY KEY (Uid, Field))");
		_tableReady = true;
	}

	public static Type RequestType(string name)
	{
		return typeof(GenericState).Assembly.GetType("Bd2.Server.Common.Proto.Net." + name + "Request");
	}

	public static string NameFromPath(string path)
	{
		string name = (path ?? "").Trim('/');
		int slash = name.LastIndexOf('/');
		return (slash >= 0) ? name.Substring(slash + 1) : name;
	}

	// Decodifica el cuerpo de la petición (base64, con o sin AES) en el tipo XRequest.
	public static IMessage ParseRequest(string name, string data)
	{
		Type type = RequestType(name);
		if (type == null || string.IsNullOrEmpty(data))
		{
			return null;
		}
		try
		{
			byte[] bytes = Convert.FromBase64String(AesUtils.AesDecryptOrRaw(data));
			MessageDescriptor descriptor = (MessageDescriptor)type.GetProperty("Descriptor").GetValue(null);
			return descriptor.Parser.ParseFrom(bytes);
		}
		catch
		{
			return null;
		}
	}

	public static void Record(ISqlSugarClient db, long uid, string name, IMessage request)
	{
		if (request == null || uid <= 0)
		{
			return;
		}
		try
		{
			EnsureTable(db);
			JObject obj = JObject.Parse(Formatter.Format(request));
			long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			foreach (JProperty prop in obj.Properties())
			{
				if (Ignored.Contains(prop.Name))
				{
					continue;
				}
				db.Ado.ExecuteCommand("INSERT INTO GenericState (Uid, Field, Json, Source, UpdateTime) VALUES (@uid, @f, @j, @s, @t) ON CONFLICT(Uid, Field) DO UPDATE SET Json = excluded.Json, Source = excluded.Source, UpdateTime = excluded.UpdateTime", new List<SugarParameter>
				{
					new SugarParameter("@uid", uid),
					new SugarParameter("@f", prop.Name),
					new SugarParameter("@j", prop.Value.ToString(Newtonsoft.Json.Formatting.None)),
					new SugarParameter("@s", name),
					new SugarParameter("@t", now)
				});
			}
		}
		catch (Exception ex)
		{
			GameRequestLog.Write("GenericState.Record " + name + " failed: " + ex.Message);
		}
	}

	// Rellena en 'message' los campos que tengan un valor guardado con el mismo nombre.
	public static IMessage Overlay(ISqlSugarClient db, long uid, IMessage message)
	{
		if (message == null || uid <= 0)
		{
			return message;
		}
		try
		{
			EnsureTable(db);
			JObject current = JObject.Parse(Formatter.Format(message));
			bool changed = false;
			foreach (FieldDescriptor field in message.Descriptor.Fields.InFieldNumberOrder())
			{
				if (Ignored.Contains(field.JsonName))
				{
					continue;
				}
				string json = db.Ado.GetString("SELECT Json FROM GenericState WHERE Uid = @uid AND Field = @f", new List<SugarParameter>
				{
					new SugarParameter("@uid", uid),
					new SugarParameter("@f", field.JsonName)
				});
				if (!string.IsNullOrEmpty(json))
				{
					current[field.JsonName] = JToken.Parse(json);
					changed = true;
				}
			}
			if (!changed)
			{
				return message;
			}
			try
			{
				return Parser.Parse(current.ToString(Newtonsoft.Json.Formatting.None), message.Descriptor);
			}
			catch
			{
				return message;
			}
		}
		catch (Exception ex)
		{
			GameRequestLog.Write("GenericState.Overlay failed: " + ex.Message);
			return message;
		}
	}
}
