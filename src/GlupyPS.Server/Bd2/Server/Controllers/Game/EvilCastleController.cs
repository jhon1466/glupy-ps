using Bd2.Server.Model;
using Bd2.Server.iServices.Game;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bd2.Server.Controllers.Game;

[Authorize]
[ApiController]
[Route("Game/[Action]")]
public class EvilCastleController : ControllerBase
{
	private readonly IGameEvilCastleInfoService _service;

	public EvilCastleController(IGameEvilCastleInfoService service)
	{
		_service = service;
	}

	[HttpPut]
	public GameActionResult EvilCastleTowerInfo([FromBody] string data)
	{
		return _service.EvilCastleTowerInfo(data, User.FindFirst("user").Value);
	}

	[HttpPut]
	public GameActionResult EvilCastleEnter([FromBody] string data)
	{
		return _service.EvilCastleEnter(data, User.FindFirst("user").Value);
	}

	[HttpPut]
	public GameActionResult EvilCastleRewardInfo([FromBody] string data)
	{
		return _service.EvilCastleRewardInfo(data, User.FindFirst("user").Value);
	}

}
