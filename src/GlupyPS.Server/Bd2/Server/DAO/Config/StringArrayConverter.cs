using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Bd2.Server.DAO.Config;

public class StringArrayConverter : JsonConverter
{
	public override bool CanConvert(Type objectType)
	{
		return objectType == typeof(string);
	}

	public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
	{
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Invalid comparison between Unknown and I4
		JToken val = JToken.Load(reader);
		if ((int)val.Type == 2)
		{
			return val.ToString((Formatting)0, Array.Empty<JsonConverter>());
		}
		return null;
	}

	public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
	{
	}
}
