using System;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Bd2.Server.Config;

public static class JwtSetup
{
	public static void AddJwtSetup(this IServiceCollection services)
	{
		JwtBearerExtensions.AddJwtBearer(services.AddAuthentication((AuthenticationOptions options) =>
		{
			options.DefaultAuthenticateScheme = "Bearer";
			options.DefaultChallengeScheme = "Bearer";
		}), "Bearer", (Action<JwtBearerOptions>)((JwtBearerOptions options) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			//IL_000d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			//IL_001b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0022: Unknown result type (might be due to invalid IL or missing references)
			//IL_002d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0038: Unknown result type (might be due to invalid IL or missing references)
			//IL_0048: Unknown result type (might be due to invalid IL or missing references)
			//IL_0052: Expected Obj, but got Unknown
			//IL_0057: Expected Obj, but got Unknown
			//IL_0058: Unknown result type (might be due to invalid IL or missing references)
			//IL_005d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0087: Expected Obj, but got Unknown
			options.TokenValidationParameters = new TokenValidationParameters
			{
				ValidateIssuer = true,
				ValidateAudience = true,
				ValidateLifetime = true,
				ValidateIssuerSigningKey = true,
				ValidIssuer = "blue",
				ValidAudience = "blue",
				IssuerSigningKey = (SecurityKey)new SymmetricSecurityKey(Encoding.UTF8.GetBytes("1bece8b1c0cfa6ed404d0473d920f2a8"))
			};
			options.Events = new JwtBearerEvents
			{
				OnMessageReceived = (MessageReceivedContext context) =>
				{
					string text = ((BaseContext<JwtBearerOptions>)(object)context).Request.Cookies["token"];
					if (!string.IsNullOrEmpty(text))
					{
						context.Token = text;
					}
					return Task.CompletedTask;
				}
			};
		}));
	}
}
