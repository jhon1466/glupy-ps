using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

public class NameTextManager
{
	private static Dictionary<int, NameTextTable> _dictionary;

	static NameTextManager()
	{
		try
		{
			List<NameTextTable> source = DesignDbHelper.LoadFromCommon<NameTextTable>("NameTextTable", NameTextTable.Parser);
			_dictionary = source.ToDictionary((NameTextTable x) => x.Id, (NameTextTable x) => x);
		}
		catch (Exception value)
		{
			Console.WriteLine(value);
			_dictionary = new Dictionary<int, NameTextTable>();
		}
	}

	public static string GetText(int textId)
	{
		return GetText(textId, "zh-CN");
	}

	public static string GetText(int textId, string language)
	{
		string text;
		if (_dictionary.TryGetValue(textId, out var value))
		{
			text = language?.ToLowerInvariant();
			if (text != null)
			{
				int length = text.Length;
				if (length != 2)
				{
					if (length == 5)
					{
						switch (text[3])
						{
						case 'k':
							break;
						case 'u':
							goto IL_0139;
						case 'g':
							goto IL_0148;
						case 'j':
							goto IL_0157;
						case 't':
							goto IL_0166;
						default:
							goto IL_0199;
						}
						if (text == "ko-kr")
						{
							goto IL_0175;
						}
					}
				}
				else
				{
					switch (text[1])
					{
					case 'o':
						break;
					case 'r':
						goto IL_00cd;
					case 'n':
						goto IL_00e2;
					case 'a':
						goto IL_00f7;
					case 'p':
						goto IL_010c;
					case 'w':
						goto IL_011b;
					default:
						goto IL_0199;
					}
					if (text == "ko")
					{
						goto IL_0175;
					}
				}
			}
			goto IL_0199;
		}
		goto IL_01e8;
		IL_0187:
		string text2 = value.TextJp;
		goto IL_01a0;
		IL_0166:
		if (text == "zh-tw")
		{
			goto IL_0190;
		}
		goto IL_0199;
		IL_0175:
		text2 = value.Text;
		goto IL_01a0;
		IL_01a0:
		string text3 = text2;
		if (!string.IsNullOrEmpty(text3))
		{
			return text3;
		}
		if (!string.IsNullOrEmpty(value.TextCn))
		{
			return value.TextCn;
		}
		if (!string.IsNullOrEmpty(value.TextEn))
		{
			return value.TextEn;
		}
		if (!string.IsNullOrEmpty(value.Text))
		{
			return value.Text;
		}
		goto IL_01e8;
		IL_0190:
		text2 = value.TextTw;
		goto IL_01a0;
		IL_017e:
		text2 = value.TextEn;
		goto IL_01a0;
		IL_00f7:
		if (text == "ja")
		{
			goto IL_0187;
		}
		goto IL_0199;
		IL_00e2:
		if (text == "en")
		{
			goto IL_017e;
		}
		goto IL_0199;
		IL_01e8:
		return $"#{textId}";
		IL_010c:
		if (text == "jp")
		{
			goto IL_0187;
		}
		goto IL_0199;
		IL_00cd:
		if (text == "kr")
		{
			goto IL_0175;
		}
		goto IL_0199;
		IL_011b:
		if (text == "tw")
		{
			goto IL_0190;
		}
		goto IL_0199;
		IL_0139:
		if (text == "en-us")
		{
			goto IL_017e;
		}
		goto IL_0199;
		IL_0199:
		text2 = value.TextCn;
		goto IL_01a0;
		IL_0148:
		if (text == "en-gb")
		{
			goto IL_017e;
		}
		goto IL_0199;
		IL_0157:
		if (text == "ja-jp")
		{
			goto IL_0187;
		}
		goto IL_0199;
	}

	public static IEnumerable<(int Id, string Name)> Search(string query, int limit, string language = "zh-CN")
	{
		return (from x in _dictionary.Values
			select (Id: x.Id, Name: GetText(x.Id, language)) into x
			where !string.IsNullOrEmpty(x.Name) && x.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
			select x).Take(Math.Max(0, limit));
	}
}
