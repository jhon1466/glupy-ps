using System;
using Google.Protobuf;
using Google.Protobuf.Reflection;

namespace Bd2.Server.Common.Proto.Design.pack;

public static class FieldMonsterTableReflection
{
	private static FileDescriptor descriptor = FileDescriptor.FromGeneratedCode(Convert.FromBase64String("CjxwYWNrMS5kYi9GaWVsZFRhYmxlX19fX1/tlYTrk5zsmpTshowvRmllbGRNb25zdGVyVGFibGUucHJvdG8SElByb3RvLkRlc2lnbi5wYWNrMSKxBQoRRmllbGRNb25zdGVyVGFibGUSFAoMYW5pbWF0b3JUeXBlGAEgASgFEhQKDGJhdHRsZURlY2tJZBgCIAMoBRISCgpidW5kbGVUeXBlGAMgASgFEhUKDWRhbWFnZWRFZmZlY3QYBCABKAkSFQoNZGlyZWN0aW9uVHlwZRgFIAEoBRITCgtmaWVsZEJ1ZmZJZBgGIAEoBRIYChBmaWVsZE1vbnN0ZXJBSUlkGAcgASgFEhcKD2ZpZWxkUG9pbnRQb3NJZBgIIAEoBRIKCgJocBgJIAEoBRIKCgJpZBgKIAEoBRISCgppZGxlRWZmZWN0GAsgASgJEh4KFmludGVyYWN0aW9uTG9jYWxUZXh0SWQYDCABKAUSHQoVaW50ZXJhY3Rpb25TcHJpdGVOYW1lGA0gASgJEhkKEWlzQXV0b0ludGVyYWN0aW9uGA4gASgFEhgKEG1vbnN0ZXJDcmFzaFR5cGUYDyABKAUSGQoRbW9uc3RlcklsbHVzdE5hbWUYECABKAkSGQoRbW9uc3Rlck5hbWVUZXh0SWQYESABKAUSEwoLbW9uc3RlclNpemUYEiABKAUSHgoWbW9uc3RlclRhbGtTdG9yeVRleHRJZBgTIAEoBRIXCg9tb25zdGVyVGltZUxpbmUYFCABKAkSEgoKcXVlc3RSYW5nZRgVIAMoBRIRCglyYW5nZVR5cGUYFiABKAUSDwoHcmVnZW5JZBgXIAEoBRIUCgxyZXNvdXJjZU5hbWUYGCABKAkSFAoMcmVzb3VyY2VUeXBlGBkgASgFEhMKC3Jld2FyZENvdW50GBogASgFEhAKCHJld2FyZElkGBsgASgFEhIKCnJld2FyZFR5cGUYHCABKAUSDAoEdHlwZRgdIAEoBRIVCg11c2VCYXR0bGVTa2lwGB4gASgFQkFCElByb3RvLkRlc2lnbi5wYWNrMVABWhQuL1Byb3RvLkRlc2lnbi5wYWNrMaoCElByb3RvLkRlc2lnbi5wYWNrMWIGcHJvdG8z"), new FileDescriptor[0], new GeneratedClrTypeInfo((Type[])null, (Extension[])null, new GeneratedClrTypeInfo[1]
	{
		new GeneratedClrTypeInfo(typeof(FieldMonsterTable), (MessageParser)(object)FieldMonsterTable.Parser, new string[30]
		{
			"AnimatorType", "BattleDeckId", "BundleType", "DamagedEffect", "DirectionType", "FieldBuffId", "FieldMonsterAIId", "FieldPointPosId", "Hp", "Id",
			"IdleEffect", "InteractionLocalTextId", "InteractionSpriteName", "IsAutoInteraction", "MonsterCrashType", "MonsterIllustName", "MonsterNameTextId", "MonsterSize", "MonsterTalkStoryTextId", "MonsterTimeLine",
			"QuestRange", "RangeType", "RegenId", "ResourceName", "ResourceType", "RewardCount", "RewardId", "RewardType", "Type", "UseBattleSkip"
		}, (string[])null, (Type[])null, (Extension[])null, (GeneratedClrTypeInfo[])null)
	}));

	public static FileDescriptor Descriptor => descriptor;

	static FieldMonsterTableReflection()
	{
		//IL_0139: Unknown result type (might be due to invalid IL or missing references)
		//IL_013f: Expected Obj, but got Unknown
		//IL_013f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0149: Expected Obj, but got Unknown
	}
}
