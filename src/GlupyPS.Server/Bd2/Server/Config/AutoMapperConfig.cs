using System;
using AutoMapper;
using Microsoft.Extensions.DependencyInjection;

namespace Bd2.Server.Config;

public static class AutoMapperConfig
{
	public static IServiceCollection AddAutoMapperConfig(this IServiceCollection services)
	{
		ServiceCollectionExtensions.AddAutoMapper(services, (Action<IMapperConfigurationExpression>)((IMapperConfigurationExpression cfg) =>
		{
			cfg.AddProfile((Profile)(object)new CustomProfile());
		}));
		return services;
	}
}
