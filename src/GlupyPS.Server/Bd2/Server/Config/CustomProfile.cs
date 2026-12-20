using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using AutoMapper;
using AutoMapper.Internal;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.DAO.Game;
using Bd2.Server.Model;
using Google.Protobuf.Collections;

namespace Bd2.Server.Config;

public class CustomProfile : Profile
{
	public CustomProfile()
	{
		((Profile)this).CreateMap<NoticeInfoDao, NoticeDBInfo>();
		((Profile)this).CreateMap<CostumeInfoDao, CostumeDBInfo>().ForMember<RepeatedField<int>>((Expression<Func<CostumeDBInfo, RepeatedField<int>>>)((CostumeDBInfo x) => x.PotentialId), (Action<IMemberConfigurationExpression<CostumeInfoDao, CostumeDBInfo, RepeatedField<int>>>)((IMemberConfigurationExpression<CostumeInfoDao, CostumeDBInfo, RepeatedField<int>> opt) =>
		{
			((IProjectionMemberConfiguration<CostumeInfoDao, CostumeDBInfo, RepeatedField<int>>)(object)opt).MapFrom<int[]>((Expression<Func<CostumeInfoDao, int[]>>)((CostumeInfoDao src) => ConvertStringToIntArray(src.PotentialId)));
		}));
		((Profile)this).CreateMap<EquipmentOption, EquipOptionInfo>();
		((Profile)this).CreateMap<CharInfoDao, CharDBInfo>();
		((Profile)this).CreateMap<ItemInfoDao, ItemDBInfo>();
		((Profile)this).CreateMap<ItemSpecialInfoDao, ItemDBInfo>().ForMember((ItemDBInfo d) => d.InvenIndex, opt => opt.MapFrom((ItemSpecialInfoDao src) => src.Index + ItemSpecialInfoDao.InvenIndexOffset));
		((Profile)this).CreateMap<UserInfoDao, UserDBInfo>();
		((Profile)this).CreateMap<DeckInfoDao, DeckDBInfo>();
		((Profile)this).CreateMap<FieldDeckInfoDao, FieldDeckDBInfo>();
		InternalApi.Internal((IProfileExpression)(object)this).ForAllMaps((Action<TypeMap, IMappingExpression>)((TypeMap a, IMappingExpression b) =>
		{
			b.ForAllMembers((Action<IMemberConfigurationExpression>)((IMemberConfigurationExpression opt) =>
			{
				((IMemberConfigurationExpression<object, object, object>)(object)opt).Condition((Func<object, object, object, bool>)((object src, object dest, object sourceMember) => sourceMember != null));
			}));
		}));
	}

	private int[] ConvertStringToIntArray(string input)
	{
		if (string.IsNullOrEmpty(input))
		{
			return Array.Empty<int>();
		}
		input = input.Trim('[', ']', ' ', '\t', '\r', '\n');
		if (string.IsNullOrWhiteSpace(input))
		{
			return Array.Empty<int>();
		}
		string[] array = input.Split(',');
		List<int> list = new List<int>();
		string[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			string text = array2[i].Trim();
			if (!string.IsNullOrWhiteSpace(text))
			{
				if (!int.TryParse(text, out var result))
				{
					throw new ArgumentException("字符串包含非整数值", "input");
				}
				list.Add(result);
			}
		}
		return list.ToArray();
	}
}
