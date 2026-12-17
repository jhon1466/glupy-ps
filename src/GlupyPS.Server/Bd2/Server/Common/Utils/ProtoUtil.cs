using System;
using Google.Protobuf;

namespace Bd2.Server.Common.Utils;

public static class ProtoUtil
{
	public static T Deserialize<T>(string data) where T : IMessage<T>, new()
	{
		if (string.IsNullOrWhiteSpace(data))
		{
			return new T();
		}
		try
		{
			string s = AesUtils.AesDecrypt(data);
			return new MessageParser<T>((Func<T>)(() => new T())).ParseFrom(Convert.FromBase64String(s));
		}
		catch
		{
		}
		try
		{
			return new MessageParser<T>((Func<T>)(() => new T())).ParseFrom(Convert.FromBase64String(data));
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[ProtoUtil] Deserialize<{typeof(T).Name}> failed: {ex.GetType().Name}: {ex.Message}");
			return new T();
		}
	}
}
