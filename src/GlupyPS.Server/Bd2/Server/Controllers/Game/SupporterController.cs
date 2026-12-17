using System;
using Bd2.Server.Common.Utils;
using Bd2.Server.Model;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Bd2.Server.Controllers.Game;

[ApiController]
[Authorize]
[Route("Game/[Action]")]
public class SupporterController : ControllerBase
{
	private readonly ILogger<SupporterController> _logger;

	public SupporterController(ILogger<SupporterController> logger)
	{
		_logger = logger;
	}

	[HttpPut]
	[AllowAnonymous]
	public GameActionResult SupporterBattleInfo([FromBody] string data)
	{
		_logger.LogInformation("Game/SupporterBattleInfo -> empty success (offline: no supporters)");
		return Empty();
	}

	[HttpPut]
	[AllowAnonymous]
	public GameActionResult SupporterInfo([FromBody] string data)
	{
		_logger.LogInformation("Game/SupporterInfo -> empty success");
		return Empty();
	}

	[HttpPut]
	[AllowAnonymous]
	public GameActionResult SupporterBorrow([FromBody] string data)
	{
		_logger.LogInformation("Game/SupporterBorrow -> empty success");
		return Empty();
	}

	[HttpPut]
	[AllowAnonymous]
	public GameActionResult SupporterRegister([FromBody] string data)
	{
		_logger.LogInformation("Game/SupporterRegister -> empty success");
		return Empty();
	}

	private new static GameActionResult Empty()
	{
		byte[] inArray = new byte[3] { 192, 62, 1 };
		string text = Convert.ToBase64String(inArray);
		return new GameActionResult
		{
			notify = "",
			packetCode = 0,
			length = text.Length,
			data = AesUtils.AesEncrypt(text)
		};
	}
}
