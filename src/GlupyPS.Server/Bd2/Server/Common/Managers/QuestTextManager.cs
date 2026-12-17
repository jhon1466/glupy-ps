using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common.DB;
using Bd2.Server.Common.Proto.Design.common;

namespace Bd2.Server.Common.Managers;

public static class QuestTextManager
{
	private static readonly Dictionary<int, Dictionary<int, QuestTextTable>> TextsByPack = new Dictionary<int, Dictionary<int, QuestTextTable>>();

	public static string GetText(int packId, int textId, string language = "zh-CN")
	{
		if (!TextsByPack.TryGetValue(packId, out var value))
		{
			try
			{
				value = (from x in DesignDbHelper.LoadFromPack<QuestTextTable>(packId, "QuestTextTable", QuestTextTable.Parser)
					group x by x.Id).ToDictionary((IGrouping<int, QuestTextTable> x) => x.Key, (IGrouping<int, QuestTextTable> x) => x.First());
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[QuestTextManager] pack {packId}: {ex.Message}");
				value = new Dictionary<int, QuestTextTable>();
			}
			TextsByPack[packId] = value;
		}
		value.TryGetValue(textId, out var value2);
		if (value2 == null)
		{
			if (textId != 0)
			{
				return $"#{textId}";
			}
			return "未命名任务";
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
						goto IL_0255;
					case 'g':
						goto IL_0265;
					case 'j':
						goto IL_0275;
					case 't':
						goto IL_0285;
					default:
						goto IL_02bd;
					}
					if (text == "ko-kr")
					{
						goto IL_0295;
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
					goto IL_01e0;
				case 'n':
					goto IL_01f6;
				case 'a':
					goto IL_020c;
				case 'p':
					goto IL_0222;
				case 'w':
					goto IL_0235;
				default:
					goto IL_02bd;
				}
				if (text == "ko")
				{
					goto IL_0295;
				}
			}
		}
		goto IL_02bd;
		IL_0295:
		string text2 = value2.Text;
		goto IL_02c5;
		IL_0265:
		if (text == "en-gb")
		{
			goto IL_029f;
		}
		goto IL_02bd;
		IL_02bd:
		text2 = value2.TextCn;
		goto IL_02c5;
		IL_02a9:
		text2 = value2.TextJp;
		goto IL_02c5;
		IL_0255:
		if (text == "en-us")
		{
			goto IL_029f;
		}
		goto IL_02bd;
		IL_02b3:
		text2 = value2.TextTw;
		goto IL_02c5;
		IL_0285:
		if (text == "zh-tw")
		{
			goto IL_02b3;
		}
		goto IL_02bd;
		IL_029f:
		text2 = value2.TextEn;
		goto IL_02c5;
		IL_02c5:
		string text3 = text2;
		if (!string.IsNullOrWhiteSpace(text3))
		{
			return text3;
		}
		return value2.Text;
		IL_020c:
		if (text == "ja")
		{
			goto IL_02a9;
		}
		goto IL_02bd;
		IL_01f6:
		if (text == "en")
		{
			goto IL_029f;
		}
		goto IL_02bd;
		IL_0275:
		if (text == "ja-jp")
		{
			goto IL_02a9;
		}
		goto IL_02bd;
		IL_0222:
		if (text == "jp")
		{
			goto IL_02a9;
		}
		goto IL_02bd;
		IL_01e0:
		if (text == "kr")
		{
			goto IL_0295;
		}
		goto IL_02bd;
		IL_0235:
		if (text == "tw")
		{
			goto IL_02b3;
		}
		goto IL_02bd;
	}

	public static string GetQuestName(int packId, QuestTable1 quest, string language = "zh-CN")
	{
		return GetText(packId, quest.QuestNameQuestTextId, language);
	}
}
