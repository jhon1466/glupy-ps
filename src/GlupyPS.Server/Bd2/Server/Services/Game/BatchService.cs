using Bd2.Server.Common.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Bd2.Server.Model;
using Bd2.Server.iServices;

namespace Bd2.Server.Services.Game;

public class BatchService : IBatchService
{
	private readonly Dictionary<string, (object Service, MethodInfo Method)> _domainEndpoints;

	private readonly IServiceProvider _serviceProvider;

	public BatchService(IServiceProvider serviceProvider)
	{
		_serviceProvider = serviceProvider;
		_domainEndpoints = DiscoverDomainEndpoints(serviceProvider);
	}

	public bool HasEndpoint(string path)
	{
		return _domainEndpoints.ContainsKey(path.Trim('/'));
	}

	public bool TryDispatch(string path, string data, string uid, out GameActionResult result)
	{
		string key = path.Trim('/');
		if (!_domainEndpoints.TryGetValue(key, out (object, MethodInfo) value))
		{
			long.TryParse(uid, out long uidLong);
			SqlSugar.ISqlSugarClient db = null;
			try
			{
				db = (SqlSugar.ISqlSugarClient)_serviceProvider.GetService(typeof(SqlSugar.ISqlSugarClient));
			}
			catch
			{
			}
			if (ResultUtil.TryCreateGeneric(key, data, uidLong, db, out result))
			{
				GameRequestLog.Write("DEFAULT batch " + key);
				return true;
			}
			result = null;
			GameRequestLog.Write("MISSING batch " + key);
			return false;
		}
		result = (GameActionResult)value.Item2.Invoke(value.Item1, new object[2] { data, uid });
		return true;
	}

	private static Dictionary<string, (object Service, MethodInfo Method)> DiscoverDomainEndpoints(IServiceProvider serviceProvider)
	{
		Dictionary<string, (object, MethodInfo)> dictionary = new Dictionary<string, (object, MethodInfo)>(StringComparer.Ordinal);
		IEnumerable<Type> enumerable = from type2 in Assembly.GetExecutingAssembly().GetTypes()
			where type2.IsClass && !type2.IsAbstract && typeof(IBatchEndpointService).IsAssignableFrom(type2)
			select type2;
		foreach (Type serviceType in enumerable)
		{
			Type type = serviceType.GetInterfaces().FirstOrDefault((Type type2) => type2.Name == "I" + serviceType.Name);
			object obj = ((type == null) ? null : serviceProvider.GetService(type));
			if (obj == null)
			{
				continue;
			}
			MethodInfo[] methods = serviceType.GetMethods(BindingFlags.Instance | BindingFlags.Public);
			foreach (MethodInfo methodInfo in methods)
			{
				BatchEndpointAttribute customAttribute = methodInfo.GetCustomAttribute<BatchEndpointAttribute>();
				if (customAttribute != null)
				{
					if (methodInfo.ReturnType != typeof(GameActionResult) || methodInfo.GetParameters().Length != 2)
					{
						throw new InvalidOperationException($"Batch endpoint {serviceType.Name}.{methodInfo.Name} must return GameActionResult and accept (string data, string uid).");
					}
					string text = (string.IsNullOrWhiteSpace(customAttribute.Path) ? methodInfo.Name : customAttribute.Path.Trim('/'));
					if (!dictionary.TryAdd(text, (obj, methodInfo)))
					{
						throw new InvalidOperationException("Duplicate batch endpoint: " + text);
					}
				}
			}
		}
		return dictionary;
	}
}
