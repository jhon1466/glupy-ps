using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq.Expressions;
using System.Runtime.InteropServices;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Bd2.Server.Common.Proto.Net;
using Bd2.Server.Common.Utils;
using Bd2.Server.DAO.Account;
using Bd2.Server.Model;
using Bd2.Server.iServices.Game;
using EasyTool;
using Google.Protobuf;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using SqlSugar;

namespace Bd2.Server.Controllers.Game;

[ApiController]
[Authorize]
[Route("Game/[Action]")]
public class UserAuthController : ControllerBase
{
	private readonly ILogger<UserAuthController> _logger;

	private readonly ISqlSugarClient _db;

	private readonly IGameUserService _gameUserService;

	public UserAuthController(ILogger<UserAuthController> logger, ISqlSugarClient db, IGameUserService gameUserService)
	{
		_logger = logger;
		_db = db;
		_gameUserService = gameUserService;
	}

	private static string BuildToken(string uid)
	{
		//IL_0056: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Expected Obj, but got Unknown
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Expected Obj, but got Unknown
		//IL_0088: Unknown result type (might be due to invalid IL or missing references)
		//IL_008f: Expected Obj, but got Unknown
		//IL_008f: Unknown result type (might be due to invalid IL or missing references)
		int num = 1;
		List<Claim> list = new List<Claim>(num);
		CollectionsMarshal.SetCount(list, num);
		CollectionsMarshal.AsSpan(list)[0] = new Claim("user", uid);
		DateTime value = DateTime.Now.AddSeconds(86400.0);
		byte[] bytes = Encoding.UTF8.GetBytes("1bece8b1c0cfa6ed404d0473d920f2a8");
		SymmetricSecurityKey val = new SymmetricSecurityKey(bytes);
		SigningCredentials val2 = new SigningCredentials((SecurityKey)(object)val, "HS256");
		JwtSecurityToken val3 = new JwtSecurityToken("blue", "blue", (IEnumerable<Claim>)list, (DateTime?)null, (DateTime?)value, val2);
		return ((SecurityTokenHandler)new JwtSecurityTokenHandler()).WriteToken((SecurityToken)(object)val3);
	}

	private async Task<string> CheckAccessTokenAsync(string accessToken)
	{
		if (string.IsNullOrWhiteSpace(accessToken))
		{
			return "";
		}
		string[] array = accessToken.Split("|");
		if (array.Length != 6 || !long.TryParse(array[0], out var memberId))
		{
			return "";
		}
		if (array[4] != AesUtils.Sha1Hash(array[0] + array[5]))
		{
			return "";
		}
		SqlSugarScopeProvider connectionScope = ((SqlSugarScope)_db).GetConnectionScope((object)"main");
		return (await connectionScope.Queryable<NeonAccountDao>().Where((Expression<Func<NeonAccountDao, bool>>)((NeonAccountDao x) => x.MemberId == memberId && x.AccessToken == accessToken)).AnyAsync()) ? array[0] : "";
	}

	[HttpPut]
	[AllowAnonymous]
	public async Task<GameActionResult> JoinUser([FromBody] string data)
	{
		_logger.LogInformation("JoinUser called, data length: {Length}", data?.Length ?? 0);
		JoinUserRequest joinUserRequest;
		try
		{
			joinUserRequest = ProtoUtil.Deserialize<JoinUserRequest>(data);
			_logger.LogInformation("JoinUser request: AccessToken={Token}", joinUserRequest.AccessToken);
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "JoinUser deserialize failed");
			return ResultUtil.CreateErrorResult();
		}
		string text = await CheckAccessTokenAsync(joinUserRequest.AccessToken);
		_logger.LogInformation("JoinUser token check: uid={Uid}", text);
		if (text == "")
		{
			return ResultUtil.CreateErrorResult();
		}
		Response.Cookies.Append("token", BuildToken(text));
		GameActionResult gameActionResult = await _gameUserService.JoinUser(text);
		_logger.LogInformation("JoinUser result: errorType={ErrorType}", gameActionResult.errorType);
		return gameActionResult;
	}

	[HttpPut]
	[AllowAnonymous]
	public async Task<GameActionResult> LoginUser([FromBody] string data)
	{
		LoginUserRequest loginUserRequest = ProtoUtil.Deserialize<LoginUserRequest>(data);
		_logger.LogInformation("LoginUser {}", loginUserRequest);
		string text = await CheckAccessTokenAsync(loginUserRequest.AccessToken);
		if (text == "")
		{
			return ResultUtil.CreateErrorResult();
		}
		Response.Cookies.Append("token", BuildToken(text));
		return await _gameUserService.LoginUser(text);
	}

	[HttpPut]
	[AllowAnonymous]
	public GameActionResult RefreshToken([FromBody] string data)
	{
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		RefreshTokenRequest request = ProtoUtil.Deserialize<RefreshTokenRequest>(data);
		string[] array = request.AccessToken.Split("|");
		if (array.Length != 6 || !long.TryParse(array[0], out var memberId) || array[4] != AesUtils.Sha1Hash(array[0] + array[5]))
		{
			return ResultUtil.CreateErrorResult();
		}
		array[5] = TimestampUtil.GetCurrentTimestamp().ToString();
		array[4] = AesUtils.Sha1Hash(array[0] + array[5]);
		string refreshedAccessToken = string.Join("|", array);
		SqlSugarScopeProvider connectionScope = ((SqlSugarScope)_db).GetConnectionScope((object)"main");
		connectionScope.Updateable<NeonAccountDao>().SetColumns((Expression<Func<NeonAccountDao, bool>>)((NeonAccountDao x) => x.AccessToken == refreshedAccessToken)).Where((Expression<Func<NeonAccountDao, bool>>)((NeonAccountDao x) => x.MemberId == memberId && x.AccessToken == request.AccessToken))
			.ExecuteCommand();
		return ResultUtil.CreateResult(MessageExtensions.ToByteArray((IMessage)(object)new RefreshTokenResponse
		{
			AccessToken = refreshedAccessToken
		}), 186);
	}
}
