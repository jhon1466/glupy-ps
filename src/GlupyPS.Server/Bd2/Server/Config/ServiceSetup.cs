using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Bd2.Server.Config;

public static class ServiceSetup
{
	public static void RegisterApiServices(this IServiceCollection services)
	{
		Assembly executingAssembly = Assembly.GetExecutingAssembly();
		List<Type> list = (from t in executingAssembly.GetTypes()
			where t.IsClass && !t.IsAbstract && t.Namespace != null && t.Namespace.StartsWith("Bd2.Server.Services") && t.GetInterfaces().Any((Type i) => i.Name == "I" + t.Name)
			select t).ToList();
		foreach (Type serviceType in list)
		{
			Type type = serviceType.GetInterfaces().First((Type i) => i.Name == "I" + serviceType.Name);
			if (type != null)
			{
				services.AddScoped(type, serviceType);
			}
		}
	}
}
