using System;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Model;
using Google.Protobuf;

namespace Bd2.Server.Common.Utils;

public static class ResultUtil
{
	private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Type> DefaultTypes = new System.Collections.Concurrent.ConcurrentDictionary<string, Type>();


	// Rellena los submensajes (no repetidos) con instancias vacías, para que el cliente no reciba null.
	public static void FillEmpty(IMessage message, int depth = 4)
	{
		if (message == null || depth <= 0)
		{
			return;
		}
		foreach (Google.Protobuf.Reflection.FieldDescriptor field in message.Descriptor.Fields.InFieldNumberOrder())
		{
			if (field.IsRepeated || field.IsMap || field.FieldType != Google.Protobuf.Reflection.FieldType.Message || field.ContainingOneof != null)
			{
				continue;
			}
			IMessage child = field.Accessor.GetValue(message) as IMessage;
			if (child == null)
			{
				child = (IMessage)Activator.CreateInstance(field.MessageType.ClrType);
				field.Accessor.SetValue(message, child);
			}
			FillEmpty(child, depth - 1);
		}
	}

	// Guarda la petición y responde con los datos guardados del jugador (campos con el mismo nombre).
	public static bool TryCreateGeneric(string path, string data, long uid, SqlSugar.ISqlSugarClient db, out GameActionResult result)
	{
		result = null;
		string name = GenericState.NameFromPath(path);
		Type type = DefaultTypes.GetOrAdd(name, n => typeof(ResultUtil).Assembly.GetType("Bd2.Server.Common.Proto.Net." + n + "Response"));
		if (type == null || !typeof(IMessage).IsAssignableFrom(type))
		{
			return false;
		}
		if (db != null)
		{
			GenericState.Record(db, uid, name, GenericState.ParseRequest(name, data));
		}
		IMessage message = (IMessage)Activator.CreateInstance(type);
		if (db != null)
		{
			message = GenericState.Overlay(db, uid, message);
		}
		FillEmpty(message);
		string text = Convert.ToBase64String(MessageExtensions.ToByteArray(message));
		result = new GameActionResult
		{
			notify = "",
			packetCode = 0,
			length = text.Length,
			data = AesUtils.AesEncrypt(text)
		};
		return true;
	}

	// El juego trata cualquier error del servidor como "conexión caducada" y se reinicia. Un rechazo (faltan
	// materiales, ya cobrado...) se responde con la respuesta vacía de esa petición: no se aplica nada, pero el
	// juego sigue. Cada rechazo queda en logs/game-requests.log como "REJECT ruta (código)" para corregir la causa.
	public static Action<string> RejectLog;

	public static GameActionResult Soften(string path, GameActionResult result)
	{
		if (result == null || result.errorType == 0) return result;
		string p = path ?? "";
		if (p.IndexOf("Login", StringComparison.OrdinalIgnoreCase) >= 0 || p.IndexOf("Maintenance", StringComparison.OrdinalIgnoreCase) >= 0)
			return result;
		RejectLog?.Invoke($"REJECT {p} ({result.errorType})");
		return TryCreateDefault(p, out GameActionResult soft) ? soft : result;
	}

	// Respuesta vacía y sin error para peticiones que el servidor aún no implementa.
	public static bool TryCreateDefault(string path, out GameActionResult result)
	{
		result = null;
		string name = path.Trim('/');
		int slash = name.LastIndexOf('/');
		if (slash >= 0)
		{
			name = name.Substring(slash + 1);
		}
		if (name.Length == 0)
		{
			return false;
		}
		Type type = DefaultTypes.GetOrAdd(name, n => typeof(ResultUtil).Assembly.GetType("Bd2.Server.Common.Proto.Net." + n + "Response"));
		if (type == null || !typeof(IMessage).IsAssignableFrom(type))
		{
			return false;
		}
		IMessage message = (IMessage)Activator.CreateInstance(type);
		FillEmpty(message);
		string text = Convert.ToBase64String(MessageExtensions.ToByteArray(message));
		result = new GameActionResult
		{
			notify = "",
			packetCode = 0,
			length = text.Length,
			data = AesUtils.AesEncrypt(text)
		};
		return true;
	}

	public static GameActionResult CreateResult(byte[] data, int packetCode)
	{
		string text = Convert.ToBase64String(data);
		return new GameActionResult
		{
			packetCode = packetCode,
			length = text.Length,
			data = AesUtils.AesEncrypt(text)
		};
	}

	public static GameActionResult CreateResult(byte[] data, int packetCode, string notify)
	{
		string text = Convert.ToBase64String(data);
		return new GameActionResult
		{
			notify = notify,
			packetCode = packetCode,
			length = text.Length,
			data = AesUtils.AesEncrypt(text)
		};
	}

	public static GameActionResult CreateResult<T>(T data) where T : IMessage<T>, new()
	{
		string text = Convert.ToBase64String(MessageExtensions.ToByteArray((IMessage)(object)data));
		return new GameActionResult
		{
			notify = "",
			packetCode = 0,
			length = text.Length,
			data = AesUtils.AesEncrypt(text)
		};
	}

	public static GameActionResult CreateResult<T>(T data, Notify notify) where T : IMessage<T>, new()
	{
		string text = Convert.ToBase64String(MessageExtensions.ToByteArray((IMessage)(object)data));
		return new GameActionResult
		{
			notify = Convert.ToBase64String(MessageExtensions.ToByteArray((IMessage)(object)notify)),
			packetCode = 0,
			length = text.Length,
			data = AesUtils.AesEncrypt(text)
		};
	}

	// Se marca cuando una petición termina en error, para no contar misiones de acciones rechazadas.
	public static readonly System.Threading.AsyncLocal<bool> Failed = new System.Threading.AsyncLocal<bool>();

	public static GameActionResult CreateErrorResult()
	{
		Failed.Value = true;
		return new GameActionResult
		{
			errorType = -15
		};
	}

	public static GameActionResult CreateErrorResult(int errorType)
	{
		Failed.Value = true;
		return new GameActionResult
		{
			errorType = errorType
		};
	}
}
