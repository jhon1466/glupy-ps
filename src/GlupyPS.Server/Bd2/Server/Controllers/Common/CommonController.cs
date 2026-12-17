using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Text;
using System.Threading.Tasks;
using Bd2.Server.Common;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Account;
using Bd2.Server.Model.Game;
using Google.Protobuf;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SqlSugar;

namespace Bd2.Server.Controllers.Common;

[ApiController]
[Route("[controller]")]
public class CommonController : ControllerBase
{
	private readonly ILogger<CommonController> _logger;

	private readonly ISqlSugarClient _db;

	public CommonController(ILogger<CommonController> logger, ISqlSugarClient db)
	{
		_logger = logger;
		_db = db;
	}

	[HttpPost("~/StateCheckInfoJson")]
	[HttpPost("StateCheckInfoJson")]
	public Dictionary<string, object> StateCheckInfoJson()
	{
		_logger.LogInformation("StateCheckInfoJson called");
		return new Dictionary<string, object>
		{
			{ "country", "CN" },
			{ "errorType", 0 },
			{ "errorMessage", "" }
		};
	}

	[HttpPost("~/api/accounts/v3/weblogin/login/webtoken")]
	public Dictionary<string, object> GetWebToken([FromForm] string neon_web_token)
	{
		if (string.IsNullOrWhiteSpace(neon_web_token))
		{
			return new Dictionary<string, object>
			{
				{ "result_code", "999" },
				{ "result_msg", "INVALID_TOKEN" }
			};
		}
		string text;
		string[] array;
		try
		{
			text = Encoding.UTF8.GetString(Convert.FromBase64String(neon_web_token));
			array = text.Split("|");
		}
		catch (FormatException)
		{
			return new Dictionary<string, object>
			{
				{ "result_code", "999" },
				{ "result_msg", "INVALID_TOKEN" }
			};
		}
		if (array.Length != 6 || !int.TryParse(array[0], out var result) || AesUtils.Sha1Hash(array[0] + array[5]) != array[4])
		{
			return new Dictionary<string, object>
			{
				{ "result_code", "999" },
				{ "result_msg", "INVALID_TOKEN" }
			};
		}
		_logger.LogInformation("GetWebToken: member_id={MemberId}", result);
		WebToken webToken = new WebToken();
		Member member = new Member
		{
			member_id = result
		};
		webToken.access_token = text;
		webToken.member = member;
		return new Dictionary<string, object>
		{
			{ "result_code", "000" },
			{ "result_msg", "API_OK" },
			{ "value", webToken }
		};
	}

	[HttpPost("~/api/gpg/check/user")]
	public Dictionary<string, object> CheckUser()
	{
		_logger.LogInformation("CheckUser called");
		return new Dictionary<string, object>
		{
			{ "result_code", "000" },
			{ "result_msg", "API_OK" },
			{ "value", false }
		};
	}

	[HttpPost("~/api/accounts/v3/weblogin/sendAuthEmail")]
	public async Task<IActionResult> SendAuthEmail([FromForm] string email, [FromForm] string lang, [FromForm] int app_id)
	{
		email = email.Trim().ToLowerInvariant();
		_logger.LogInformation("SendAuthEmail: email={Email}, lang={Lang}, app_id={AppId}", email, lang, app_id);
		try
		{
			SqlSugarScopeProvider dbMain = ((SqlSugarScope)_db).GetConnectionScope((object)"main");
			_logger.LogInformation("Got Main connection scope");
			if (await dbMain.Queryable<NeonAccountDao>().SingleAsync((Expression<Func<NeonAccountDao, bool>>)((NeonAccountDao x) => x.Email == email)) == null)
			{
				await dbMain.Insertable<NeonAccountDao>(new NeonAccountDao
				{
					Email = email,
					CreateTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
				}).ExecuteCommandAsync();
			}
			return Content(JsonConvert.SerializeObject((object)new
			{
				result_code = "000",
				result_msg = "API_OK",
				value = "SUCCESS"
			}), "application/json", Encoding.UTF8);
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "SendAuthEmail failed");
			return Content(JsonConvert.SerializeObject((object)new
			{
				result_code = "999",
				result_msg = ex.Message
			}), "application/json", Encoding.UTF8);
		}
	}

	[HttpPost("~/api/accounts/v3/weblogin/login/emailpincode")]
	public async Task<IActionResult> EmailPinCodeLogin([FromForm] string email, [FromForm] string pin_number, [FromForm] int app_id)
	{
		_logger.LogInformation("EmailPinCodeLogin: email={Email}, pin={Pin}, app_id={AppId}", email, pin_number, app_id);
		try
		{
			SqlSugarScopeProvider dbMain = ((SqlSugarScope)_db).GetConnectionScope((object)"main");
			email = email.Trim().ToLowerInvariant();
			NeonAccountDao neonAccountDao = await dbMain.Queryable<NeonAccountDao>().SingleAsync((Expression<Func<NeonAccountDao, bool>>)((NeonAccountDao x) => x.Email == email));
			if (neonAccountDao == null)
			{
				neonAccountDao = new NeonAccountDao
				{
					Email = email,
					CreateTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
				};
				await dbMain.Insertable<NeonAccountDao>(neonAccountDao).ExecuteCommandAsync();
				neonAccountDao = await dbMain.Queryable<NeonAccountDao>().SingleAsync((Expression<Func<NeonAccountDao, bool>>)((NeonAccountDao x) => x.Email == email));
			}
			long memberId = neonAccountDao.Uid;
			string text = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
			string value = AesUtils.Sha1Hash(memberId + text);
			string accessToken = (neonAccountDao.AccessToken = $"{memberId}|0|0|0|{value}|{text}");
			neonAccountDao.MemberId = memberId;
			await dbMain.Updateable<NeonAccountDao>(neonAccountDao).ExecuteCommandAsync();
			_logger.LogInformation("Login success: member_id={MemberId}, email={Email}", memberId, email);
			return Content(JsonConvert.SerializeObject((object)new
			{
				result_code = "000",
				result_msg = "API_OK",
				value = new
				{
					member_id = memberId,
					access_token = accessToken,
					member = new
					{
						member_id = memberId,
						reg_path = "EMAIL",
						is_guest_login = false
					}
				}
			}), "application/json", Encoding.UTF8);
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "EmailPinCodeLogin failed");
			return Content(JsonConvert.SerializeObject((object)new
			{
				result_code = "999",
				result_msg = ex.Message
			}), "application/json", Encoding.UTF8);
		}
	}

	[HttpPost("~/api/accounts/v3/weblogin/autologin/email")]
	public IActionResult AutoLoginEmail([FromForm] string provider, [FromForm(Name = "access_token")] string accessToken)
	{
		accessToken = GetRequestAccessToken(accessToken);
		_logger.LogInformation("AutoLoginEmail: provider={Provider}, hasAccessToken={HasAccessToken}", provider, !string.IsNullOrWhiteSpace(accessToken));
		return AutoLoginByAccessToken(accessToken, "AutoLoginEmail");
	}

	[HttpPost("~/api/accounts/v3/weblogin/autologin/gpg")]
	public IActionResult AutoLoginGpg([FromForm] string provider, [FromForm(Name = "access_token")] string accessToken)
	{
		accessToken = GetRequestAccessToken(accessToken);
		_logger.LogInformation("AutoLoginGpg: provider={Provider}, hasAccessToken={HasAccessToken}", provider, !string.IsNullOrWhiteSpace(accessToken));
		return AutoLoginByAccessToken(accessToken, "AutoLoginGpg");
	}

	[HttpPost("~/api/accounts/neo/autologin")]
	public IActionResult AutoLogin([FromForm(Name = "access_token")] string accessToken)
	{
		accessToken = GetRequestAccessToken(accessToken);
		_logger.LogInformation("AutoLogin: hasAccessToken={HasAccessToken}", !string.IsNullOrWhiteSpace(accessToken));
		return AutoLoginByAccessToken(accessToken, "AutoLogin");
	}

	private IActionResult AutoLoginByAccessToken(string accessToken, string source)
	{
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		SqlSugarScopeProvider connectionScope = ((SqlSugarScope)_db).GetConnectionScope((object)"main");
		NeonAccountDao neonAccountDao = (string.IsNullOrWhiteSpace(accessToken) ? null : connectionScope.Queryable<NeonAccountDao>().Single((Expression<Func<NeonAccountDao, bool>>)((NeonAccountDao x) => x.AccessToken == accessToken)));
		if (neonAccountDao == null)
		{
			_logger.LogWarning("{Source}: persisted token does not match a local account", source);
			return Content(JsonConvert.SerializeObject((object)new
			{
				result_code = "999",
				result_msg = "NO_SAVED_LOGIN"
			}), "application/json", Encoding.UTF8);
		}
		if (neonAccountDao.MemberId != neonAccountDao.Uid)
		{
			neonAccountDao.MemberId = neonAccountDao.Uid;
			neonAccountDao.AccessToken = CreateAccessToken(neonAccountDao.MemberId);
			connectionScope.Updateable<NeonAccountDao>(neonAccountDao).ExecuteCommand();
			_logger.LogInformation("{Source}: migrated legacy account {Email} to member_id={MemberId}", source, neonAccountDao.Email, neonAccountDao.MemberId);
		}
		_logger.LogInformation("{Source}: restored member_id={MemberId} for email={Email}", source, neonAccountDao.MemberId, neonAccountDao.Email);
		return Content(JsonConvert.SerializeObject((object)new
		{
			result_code = "000",
			result_msg = "API_OK",
			value = new
			{
				member_id = neonAccountDao.MemberId,
				access_token = neonAccountDao.AccessToken,
				unreg_status = "N",
				member = new
				{
					member_id = neonAccountDao.MemberId,
					crt_dt = neonAccountDao.CreateTime,
					reg_path = "EMAIL",
					reg_nation = "CN",
					is_guest_login = false
				}
			}
		}), "application/json", Encoding.UTF8);
	}

	private static string CreateAccessToken(long memberId)
	{
		string text = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
		return $"{memberId}|0|0|0|{AesUtils.Sha1Hash(memberId + text)}|{text}";
	}

	private string GetRequestAccessToken(string formAccessToken)
	{
		if (string.IsNullOrWhiteSpace(formAccessToken))
		{
			return Request.Headers["access_token"].ToString();
		}
		return formAccessToken;
	}

	[HttpPost("~/api/members/analytics")]
	public IActionResult Analytics()
	{
		return Content("{}", "application/json", Encoding.UTF8);
	}

	[HttpPost("~/api/eula/{id}/agree")]
	public IActionResult EulaAgree(int id)
	{
		_logger.LogInformation("EulaAgree: id={Id}", id);
		return Content(JsonConvert.SerializeObject((object)new
		{
			result_code = "000",
			result_msg = "API_OK"
		}), "application/json", Encoding.UTF8);
	}

	[HttpPut("~/MaintenanceInfo")]
	[HttpPut("MaintenanceInfo")]
	public IActionResult MaintenanceInfo()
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
		MaintenanceInfoResponse maintenanceInfoResponse = new MaintenanceInfoResponse
		{
			ServerConnectInfo = "https://api-cf.bd2.pmang.cloud/Game/",
			ConnectType = 1,
			UserType = 0,
			MarketInfo = new MaintenanceInfo
			{
				Version = text2,
				BundleVersion = text,
				MaintenanceType = 1,
				Date = " ",
				UseDsa = 1,
				Notice = "Server maintenance.",
				BundleVersionSd = text
			}
		};
		string text3 = Convert.ToBase64String(MessageExtensions.ToByteArray((IMessage)(object)maintenanceInfoResponse));
		_logger.LogInformation("MaintenanceInfo local: client={Client} bundle={Bundle}", text2, text);
		return Content(JsonConvert.SerializeObject((object)new
		{
			errorType = 0,
			errorMessage = "",
			length = text3.Length,
			data = text3
		}, (Formatting)0), "application/json", Encoding.UTF8);
	}

	[HttpPut("~/ServerInfo")]
	[HttpPut("ServerInfo")]
	public async Task<IActionResult> ServerInfo()
	{
		_logger.LogInformation("ServerInfo called (local construct)");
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
		_logger.LogInformation("ServerInfo local: GameServer={GameServer} Cdn={Cdn} GameData={GameData} Ver={Ver}", text, serverInfo2.CdnInfo, serverInfo2.GameDataInfo, serverInfo2.GameDataVersion);
		return Content(JsonConvert.SerializeObject((object)anon, (Formatting)0), "application/json", Encoding.UTF8);
	}

	[HttpPost("~/api/gpg/price/localization")]
	public Dictionary<string, object> GetPriceLocalization()
	{
		_logger.LogInformation("GetPriceLocalization called");
		return new Dictionary<string, object>
		{
			{ "result_code", "000" },
			{ "result_msg", "API_OK" },
			{
				"value",
				new
				{
					skus = new object()
				}
			}
		};
	}

	[HttpPost("~/api/billing/v2/xsolla/auth")]
	public IActionResult XsollaAuth()
	{
		_logger.LogInformation("XsollaAuth called");
		string token = Guid.NewGuid().ToString("N");
		return Content(JsonConvert.SerializeObject((object)new
		{
			result_code = "000",
			result_msg = "API_OK",
			value = new
			{
				token = token,
				expires_in = 3600
			}
		}), "application/json", Encoding.UTF8);
	}

	[HttpPost("~/api/billing/mycard/check/mycard/nation")]
	public IActionResult MyCardNation()
	{
		_logger.LogInformation("MyCardNation called");
		return Content(JsonConvert.SerializeObject((object)new
		{
			result_code = "000",
			result_msg = "API_OK",
			value = new
			{
				paymentNation = "US"
			}
		}), "application/json", Encoding.UTF8);
	}
}
