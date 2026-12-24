using Bd2.Server.Common.Utils;
using Bd2.Server.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Bd2.Server.Filter;

// Convierte los rechazos de las peticiones del juego en respuestas vacías (ver ResultUtil.Soften).
public class SoftRejectFilter : IResultFilter
{
	public void OnResultExecuting(ResultExecutingContext context)
	{
		string path = context.HttpContext.Request.Path.Value ?? "";
		if (!path.StartsWith("/Game/") || path.EndsWith("/BatchRequest")) return;
		if (context.Result is ObjectResult o && o.Value is GameActionResult r && r.errorType != 0)
		{
			context.HttpContext.Items[ResultUtil.FailedItem] = true;
			o.Value = ResultUtil.Soften(path, r);
		}
	}

	public void OnResultExecuted(ResultExecutedContext context)
	{
	}
}
