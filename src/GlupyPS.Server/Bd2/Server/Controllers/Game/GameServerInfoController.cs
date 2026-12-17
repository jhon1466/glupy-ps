using System;
using Bd2.Server.Common;
using Bd2.Server.Common.Proto.Net;
using Google.Protobuf;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace Bd2.Server.Controllers.Game;

[ApiController]
[Authorize]
[Route("Game/[Action]")]
public class GameServerInfoController : ControllerBase
{
	private readonly ILogger<GameServerInfoController> _logger;

	public GameServerInfoController(ILogger<GameServerInfoController> logger)
	{
		_logger = logger;
	}

	[HttpPut]
	[AllowAnonymous]
	public IActionResult ServerInfo([FromBody] string data)
	{
		_logger.LogInformation("Game/ServerInfo local (GameServerInfoController)");
		string text = AppSettings.app("GameServer").TrimEnd('/') + "/Game/";
		string text2 = AppSettings.app("Cdn").TrimEnd('/');
		if (string.IsNullOrEmpty(text2))
		{
			text2 = "https://mt.bd2.pmang.cloud";
		}
		ServerInfoResponse serverInfoResponse = new ServerInfoResponse();
		ServerInfoResponse.Types.ServerInfo serverInfo = new ServerInfoResponse.Types.ServerInfo();
		serverInfo.Region = 1;
		serverInfo.GameServerInfo = text;
		serverInfo.CdnInfo = text2 + "/ServerData";
		serverInfo.OpenFlag = 0;
		serverInfo.LogServerInfo = "https://loki.bd2.pmang.cloud/loki/api/v1/push";
		serverInfo.CharServerInfo = "chat.bd2.pmang.cloud:38501";
		serverInfo.CouponWebInfo = "https://redeem.bd2.pmang.cloud/bd2/index.html";
		serverInfo.GameDataInfo = text2 + "/GameData";
		serverInfo.GameDataVersion = AppSettings.app("GameDataVersion");
		ServerInfoResponse.Types.ServerInfo serverInfo2 = serverInfo;
		if (string.IsNullOrEmpty(serverInfo2.GameDataVersion))
		{
			serverInfo2.GameDataVersion = "20260910162539";
		}
		serverInfoResponse.InfoList.Add(serverInfo2);
		byte[] array = MessageExtensions.ToByteArray((IMessage)(object)serverInfoResponse);
		var anon = new
		{
			errorType = 0,
			errorMessage = "",
			length = array.Length,
			data = Convert.ToBase64String(array)
		};
		_logger.LogInformation("Game/ServerInfo local: GameServer={GameServer} Cdn={Cdn} GameData={GameData} Ver={Ver}", text, serverInfo2.CdnInfo, serverInfo2.GameDataInfo, serverInfo2.GameDataVersion);
		return Content(JsonConvert.SerializeObject((object)anon, (Formatting)0), "application/json");
	}
}
