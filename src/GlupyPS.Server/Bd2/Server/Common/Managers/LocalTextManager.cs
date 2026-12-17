using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

public static class LocalTextManager
{
	private static readonly Dictionary<int, LocalTextTable> Texts = (from x in DesignDbHelper.LoadFromCommon<LocalTextTable>("LocalTextTable", LocalTextTable.Parser)
		group x by x.Id).ToDictionary((IGrouping<int, LocalTextTable> x) => x.Key, (IGrouping<int, LocalTextTable> x) => x.First());

	public static string GetText(int id, string language = "zh-CN")
	{
		if (!Texts.TryGetValue(id, out var value))
		{
			return $"#{id}";
		}
		string text = language?.ToLowerInvariant();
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
						goto IL_016a;
					case 'g':
						goto IL_017a;
					case 'j':
						goto IL_018a;
					case 't':
						goto IL_019a;
					default:
						goto IL_01ce;
					}
					if (text == "ko-kr")
					{
						goto IL_01aa;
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
					goto IL_00f5;
				case 'n':
					goto IL_010b;
				case 'a':
					goto IL_0121;
				case 'p':
					goto IL_0137;
				case 'w':
					goto IL_014a;
				default:
					goto IL_01ce;
				}
				if (text == "ko")
				{
					goto IL_01aa;
				}
			}
		}
		goto IL_01ce;
		IL_01bc:
		string text2 = value.TextJp;
		goto IL_01d5;
		IL_019a:
		if (text == "zh-tw")
		{
			goto IL_01c5;
		}
		goto IL_01ce;
		IL_01aa:
		text2 = value.Text;
		goto IL_01d5;
		IL_01d5:
		string text3 = text2;
		if (!string.IsNullOrWhiteSpace(text3))
		{
			return text3;
		}
		return value.Text;
		IL_01c5:
		text2 = value.TextTw;
		goto IL_01d5;
		IL_01b3:
		text2 = value.TextEn;
		goto IL_01d5;
		IL_0121:
		if (text == "ja")
		{
			goto IL_01bc;
		}
		goto IL_01ce;
		IL_010b:
		if (text == "en")
		{
			goto IL_01b3;
		}
		goto IL_01ce;
		IL_018a:
		if (text == "ja-jp")
		{
			goto IL_01bc;
		}
		goto IL_01ce;
		IL_0137:
		if (text == "jp")
		{
			goto IL_01bc;
		}
		goto IL_01ce;
		IL_00f5:
		if (text == "kr")
		{
			goto IL_01aa;
		}
		goto IL_01ce;
		IL_014a:
		if (text == "tw")
		{
			goto IL_01c5;
		}
		goto IL_01ce;
		IL_016a:
		if (text == "en-us")
		{
			goto IL_01b3;
		}
		goto IL_01ce;
		IL_01ce:
		text2 = value.TextCn;
		goto IL_01d5;
		IL_017a:
		if (text == "en-gb")
		{
			goto IL_01b3;
		}
		goto IL_01ce;
	}
}
