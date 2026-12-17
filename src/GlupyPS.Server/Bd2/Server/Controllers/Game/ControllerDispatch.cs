using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Bd2.Server.Common.Utils;
using Bd2.Server.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Bd2.Server.Controllers.Game;

// Dentro de un BatchRequest, las peticiones que solo existen como acción de controlador
// (subir de nivel, equipar, mejorar equipo, etc.) se ejecutan con el mismo código que cuando llegan sueltas.
public static class ControllerDispatch
{
	private static readonly Lazy<Dictionary<string, (Type Controller, MethodInfo Method)>> _actions = new Lazy<Dictionary<string, (Type, MethodInfo)>>(Discover);

	private static Dictionary<string, (Type, MethodInfo)> Discover()
	{
		Dictionary<string, (Type, MethodInfo)> map = new Dictionary<string, (Type, MethodInfo)>(StringComparer.Ordinal);
		Type[] types;
		try
		{
			types = Assembly.GetExecutingAssembly().GetTypes();
		}
		catch (ReflectionTypeLoadException ex)
		{
			types = ex.Types.Where(t => t != null).ToArray();
		}
		foreach (Type t in types.Where(t => t != null && t.IsClass && !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t) && t.Namespace == "Bd2.Server.Controllers.Game"))
		{
			RouteAttribute route = t.GetCustomAttribute<RouteAttribute>();
			if (route == null || !route.Template.StartsWith("Game/", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			foreach (MethodInfo m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
			{
				if (m.GetCustomAttribute<HttpPutAttribute>() == null || m.Name == "BatchRequest")
				{
					continue;
				}
				ParameterInfo[] ps = m.GetParameters();
				bool okParams = ps.Length == 0 || (ps.Length == 1 && ps[0].ParameterType == typeof(string));
				bool okReturn = m.ReturnType == typeof(GameActionResult) || m.ReturnType == typeof(Task<GameActionResult>);
				if (okParams && okReturn)
				{
					map.TryAdd(m.Name, (t, m));
				}
			}
		}
		return map;
	}

	public static bool TryInvoke(HttpContext http, string path, string data, out GameActionResult result)
	{
		result = null;
		string key = path.Trim('/');
		if (key.StartsWith("Game/", StringComparison.OrdinalIgnoreCase))
		{
			key = key.Substring(5);
		}
		if (!_actions.Value.TryGetValue(key, out (Type Controller, MethodInfo Method) a))
		{
			return false;
		}
		ControllerBase ctrl = (ControllerBase)ActivatorUtilities.CreateInstance(http.RequestServices, a.Controller);
		ctrl.ControllerContext = new ControllerContext { HttpContext = http };
		object[] args = a.Method.GetParameters().Length == 0 ? Array.Empty<object>() : new object[] { data };
		object r;
		try
		{
			r = a.Method.Invoke(ctrl, args);
		}
		catch (TargetInvocationException ex) when (ex.InnerException != null)
		{
			throw ex.InnerException;
		}
		result = r is Task<GameActionResult> task ? task.GetAwaiter().GetResult() : (GameActionResult)r;
		GameRequestLog.Write("CONTROLLER batch " + key);
		return result != null;
	}
}
