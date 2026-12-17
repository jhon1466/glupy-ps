using System;
using System.Collections.Generic;
using System.Linq;
using Bd2.Server.Common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Model;
using Google.Protobuf;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

namespace Bd2.Server.Controllers.Game;

[ApiController]
[Authorize]
[Route("Game/[Action]")]
public class MaintenanceController : ControllerBase
{
	private readonly ILogger<MaintenanceController> _logger;

	public MaintenanceController(ILogger<MaintenanceController> logger)
	{
		_logger = logger;
	}

	[HttpPut]
	[AllowAnonymous]
	public GameActionResult MaintenanceInfo([FromBody] string data)
	{
		string text = AppSettings.app("AssetVersion");
		if (string.IsNullOrWhiteSpace(text))
		{
			text = "20260904222602";
		}
		string text2 = AppSettings.app("ClientVersion");
		if (string.IsNullOrWhiteSpace(text2))
		{
			text2 = "2.34.13";
		}
		int num = (int.TryParse(AppSettings.app("MaintenanceType"), out var result) ? result : 0);
		int num2 = (int.TryParse(AppSettings.app("UseDsa"), out var result2) ? result2 : 0);
		string notice = AppSettings.app("MaintenanceNotice") ?? "";
		int userType = ((!int.TryParse(AppSettings.app("GameUserType"), out var result3)) ? 0 : result3);
		int num3 = 0;
		string text3 = "";
		try
		{
			MaintenanceInfoRequest maintenanceInfoRequest = MaintenanceInfoRequest.Parser.ParseFrom(Convert.FromBase64String(data ?? ""));
			num3 = maintenanceInfoRequest.MarketType;
			text3 = maintenanceInfoRequest.Version;
		}
		catch
		{
		}
		string text4 = string.Join(" ", from h in Request.Headers
			where h.Key.StartsWith("b2_", StringComparison.OrdinalIgnoreCase) || h.Key.Equals("market_type", StringComparison.OrdinalIgnoreCase)
			select h.Key + "=" + h.Value);
		if (!string.IsNullOrEmpty(text4))
		{
			_logger.LogInformation("  HDR {Hdr}", text4);
		}
		MaintenanceInfoResponse maintenanceInfoResponse = new MaintenanceInfoResponse
		{
			ServerConnectInfo = "https://api-cf.bd2.pmang.cloud/Game/",
			// 0 = seguir normal. Con jugador normal, 1 hace que el cliente reenvíe MaintenanceInfo en bucle.
			ConnectType = (userType == 0) ? 0 : 1,
			UserType = userType,
			MarketInfo = new MaintenanceInfo
			{
				MarketType = num3,
				Version = text2,
				BundleVersion = text,
				MaintenanceType = num,
				Date = " ",
				UseDsa = num2,
				Notice = notice,
				BundleVersionSd = text
			}
		};
		_logger.LogInformation("Game/MaintenanceInfo local: client={Client} bundle={Bundle} mt={MT} dsa={DSA} market={Market} reqVersion={RV}", text2, text, num, num2, num3, text3);
		string text5 = Convert.ToBase64String(MessageExtensions.ToByteArray((IMessage)(object)maintenanceInfoResponse));
		return new GameActionResult
		{
			notify = "",
			packetCode = 0,
			length = text5.Length,
			data = text5
		};
	}
}
