using Bd2.Server.Model;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Bd2.Server.Common.Utils;
using Bd2.Server.Model.Game;
using Bd2.Server.iServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace Bd2.Server.Controllers.Game;

[Authorize]
[ApiController]
[Route("Game/[Action]")]
public class BatchController : ControllerBase
{
	private readonly ILogger<BatchController> _logger;

	private readonly IBatchService _batchService;

	private readonly SqlSugar.ISqlSugarClient _db;

	public BatchController(ILogger<BatchController> logger, IBatchService batchService, SqlSugar.ISqlSugarClient db)
	{
		_logger = logger;
		_batchService = batchService;
		_db = db;
	}

	[HttpPut]
	public List<Dictionary<string, object>> BatchRequest([FromBody] string data)
	{
		_logger.LogInformation("BatchRequest: received, data length={}", data?.Length ?? 0);
		string text = AesUtils.AesDecrypt(data);
		_logger.LogInformation("BatchRequest: decrypted, length={}", text?.Length ?? 0);
		List<BatchRequestModel> list = JsonConvert.DeserializeObject<List<BatchRequestModel>>(text);
		_logger.LogInformation("BatchRequest: parsed, count={}", list?.Count ?? 0);
		List<Dictionary<string, object>> list2 = new List<Dictionary<string, object>>();
		string value = User.FindFirst("user").Value;
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		Stopwatch stopwatch = Stopwatch.StartNew();
		foreach (BatchRequestModel item in list)
		{
			_logger.LogInformation("BatchRequest: dispatch path={Path}", item.path);
			try
			{
				GameActionResult result;
				if (!_batchService.HasEndpoint(item.path) && ControllerDispatch.TryInvoke(HttpContext, item.path, item.requestData, out result))
				{
					list2.Add(new Dictionary<string, object>
					{
						{ "path", item.path },
						{ "responseData", ResultUtil.Soften(item.path, result) }
					});
					num++;
					if (result != null && result.errorType == 0 && long.TryParse(value, out long misUid))
					{
						string misName = GenericState.NameFromPath(item.path);
						Bd2.Server.Common.Managers.MissionTracker.OnAction(_db, misUid, misName, GenericState.ParseRequest(misName, item.requestData));
					}
				}
				else if (!_batchService.TryDispatch(item.path, item.requestData, value, out result))
				{
					_logger.LogWarning("BatchRequest: NOT IMPLEMENTED: {}", item.path);
					num2++;
				}
				else
				{
					list2.Add(new Dictionary<string, object>
					{
						{ "path", item.path },
						{ "responseData", ResultUtil.Soften(item.path, result) }
					});
					num++;
					if (result != null && result.errorType == 0 && long.TryParse(value, out long misUid))
					{
						string misName = GenericState.NameFromPath(item.path);
						Bd2.Server.Common.Managers.MissionTracker.OnAction(_db, misUid, misName, GenericState.ParseRequest(misName, item.requestData));
					}
				}
			}
			catch (Exception exception)
			{
				_logger.LogError(exception, "BatchRequest: method for path {} failed", item.path);
				num3++;
				list2.Add(new Dictionary<string, object>
				{
					{ "path", item.path },
					{ "responseData", ResultUtil.Soften(item.path, ResultUtil.CreateErrorResult(-2)) }
				});
			}
		}
		stopwatch.Stop();
		_logger.LogInformation("BatchRequest: total={}, success={}, notImpl={}, failed={}, elapsed={}ms", list.Count, num, num2, num3, stopwatch.ElapsedMilliseconds);
		return list2;
	}
}
