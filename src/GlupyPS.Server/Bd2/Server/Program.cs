using System;
using System.Data.Common;
using System.Data.SQLite;
using System.IO;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using Autofac;
using Autofac.Extensions.DependencyInjection;
using Bd2.Server.Common;
using Bd2.Server.Common.Utils;
using Bd2.Server.Config;
using Bd2.Server.Filter;
using Bd2.Server.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Swashbuckle.AspNetCore.Swagger;
using Swashbuckle.AspNetCore.SwaggerGen;
using Swashbuckle.AspNetCore.SwaggerUI;

namespace Bd2.Server;

public class Program
{
	public static void Main(string[] args)
	{
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Expected Obj, but got Unknown
		//IL_01de: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e5: Expected Obj, but got Unknown
		//IL_01f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fa: Expected Obj, but got Unknown
		//IL_023f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0246: Expected Obj, but got Unknown
		WebApplicationBuilder webApplicationBuilder = WebApplication.CreateBuilder(args);
		string pfxPath = Path.Combine(webApplicationBuilder.Environment.ContentRootPath, "site.pfx");
		if (!File.Exists(pfxPath))
		{
			try
			{
				using var rsa = System.Security.Cryptography.RSA.Create(2048);
				var req = new CertificateRequest("CN=GlupyPS Local CA", rsa, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
				req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
				var san = new SubjectAlternativeNameBuilder();
				foreach (var d in new[] { "*.bd2.pmang.cloud", "mt.bd2.pmang.cloud", "api-cf.bd2.pmang.cloud", "loki.bd2.pmang.cloud", "chat.bd2.pmang.cloud", "redeem.bd2.pmang.cloud", "*.neonapi.com", "acf.neonapi.com", "global.neonapi.com", "*.neowizplay.com", "global.neowizplay.com", "localhost" })
					san.AddDnsName(d);
				san.AddIpAddress(IPAddress.Loopback);
				req.CertificateExtensions.Add(san.Build());
				using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
				File.WriteAllBytes(pfxPath, cert.Export(X509ContentType.Pfx, "bd2"));
				Console.WriteLine("[GlupyPS] Certificado site.pfx generado automáticamente en " + pfxPath);
			}
			catch (Exception ex)
			{
				Console.WriteLine("[GlupyPS] No se pudo generar site.pfx automáticamente: " + ex.Message);
			}
		}
		// Puertos por defecto del juego; se pueden cambiar (--HttpsPort/--HttpPort) para probar sin tocar el servidor en uso.
		int httpsPort = int.TryParse(webApplicationBuilder.Configuration["HttpsPort"], out int httpsportcfg) ? httpsportcfg : 443;
		int httpPort = int.TryParse(webApplicationBuilder.Configuration["HttpPort"], out int httpportcfg) ? httpportcfg : 5000;
		if (File.Exists(pfxPath))
		{
			webApplicationBuilder.WebHost.ConfigureKestrel((KestrelServerOptions serverOptions) =>
			{
				serverOptions.Listen(IPAddress.Any, httpsPort, (ListenOptions listenOptions) =>
				{
					listenOptions.Protocols = HttpProtocols.Http1AndHttp2;
					listenOptions.UseHttps(pfxPath, "bd2");
				});
				serverOptions.Listen(IPAddress.Any, httpPort, (ListenOptions listenOptions) =>
				{
					listenOptions.Protocols = HttpProtocols.Http1;
				});
			});
		}
		webApplicationBuilder.Logging.ClearProviders();
		webApplicationBuilder.Logging.AddConsole();
		webApplicationBuilder.Host.UseServiceProviderFactory((IServiceProviderFactory<ContainerBuilder>)new AutofacServiceProviderFactory((Action<ContainerBuilder>)null));
		webApplicationBuilder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(webApplicationBuilder.Environment.ContentRootPath, "keys")));
		ResultUtil.RejectLog = GameRequestLog.Write;
		webApplicationBuilder.Services.AddControllers((MvcOptions options) =>
		{
			options.InputFormatters.Add(new TextInputFormatter());
			options.Filters.Add<CustomerExceptionFilter>();
			options.Filters.Add<Bd2.Server.Filter.SoftRejectFilter>();
		});
		webApplicationBuilder.Services.AddEndpointsApiExplorer();
		webApplicationBuilder.Services.AddCors(options =>
		{
			options.AddPolicy("GlupyGM", policy =>
			{
				policy.WithOrigins(
						"http://127.0.0.1:4321",
						"http://localhost:4321",
						"http://tauri.localhost",
						"https://tauri.localhost")
					.AllowAnyHeader()
					.AllowAnyMethod()
					.AllowCredentials();
			});
		});
		SwaggerGenServiceCollectionExtensions.AddSwaggerGen(webApplicationBuilder.Services, (Action<SwaggerGenOptions>)null);
		webApplicationBuilder.Services.AddAutoMapperConfig();
		webApplicationBuilder.Services.AddSingleton(new AppSettings(webApplicationBuilder.Configuration));
		webApplicationBuilder.Services.AddJwtSetup();
		webApplicationBuilder.Services.AddSqlsugarSetup();
		webApplicationBuilder.Services.RegisterApiServices();
		webApplicationBuilder.Services.AddHostedService<EquipmentOptionService>();
		WebApplication webApplication = webApplicationBuilder.Build();
		OfficialDns.Configure(AppSettings.app("OfficialIps"), AppSettings.app("CdnIps"));
		try
		{
			string text = Path.Combine(webApplication.Environment.ContentRootPath, "game.db");
			if (File.Exists(text))
			{
				SQLiteConnection val = new SQLiteConnection("Data Source=" + text + ";Version=3;");
				try
				{
					((DbConnection)(object)val).Open();
					SQLiteCommand val2 = new SQLiteCommand("PRAGMA journal_mode=WAL;", val);
					try
					{
						Console.WriteLine($"[DB] journal_mode = {((DbCommand)(object)val2).ExecuteScalar()}");
					}
					finally
					{
						((IDisposable)val2)?.Dispose();
					}
					SQLiteCommand val3 = new SQLiteCommand("PRAGMA synchronous=NORMAL;", val);
					try
					{
						((DbCommand)(object)val3).ExecuteNonQuery();
					}
					finally
					{
						((IDisposable)val3)?.Dispose();
					}
				}
				finally
				{
					((IDisposable)val)?.Dispose();
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[DB] 启用 WAL 失败（不影响启动）: " + ex.Message);
		}
		if (webApplication.Environment.IsDevelopment())
		{
			SwaggerBuilderExtensions.UseSwagger((IApplicationBuilder)webApplication, (Action<SwaggerOptions>)null);
			SwaggerUIBuilderExtensions.UseSwaggerUI((IApplicationBuilder)webApplication, (Action<SwaggerUIOptions>)null);
		}
		webApplication.Use(async (HttpContext context, Func<Task> next) =>
		{
			ILogger<Program> logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
			logger.LogInformation("=> {Method} {Path}", context.Request.Method, context.Request.Path);
			bool isGame = context.Request.Path.StartsWithSegments("/Game");
			string gameBody = null;
			if (isGame)
			{
				context.Request.EnableBuffering();
				using (System.IO.StreamReader reader = new System.IO.StreamReader(context.Request.Body, System.Text.Encoding.UTF8, false, 4096, leaveOpen: true))
				{
					gameBody = await reader.ReadToEndAsync();
				}
				context.Request.Body.Position = 0;
				try
				{
					gameBody = JsonConvert.DeserializeObject<string>(gameBody);
				}
				catch
				{
				}
			}
			try
			{
				await next();
			}
			catch (Exception ex) when (isGame)
			{
				GameRequestLog.Write($"EXCEPTION {context.Request.Method} {context.Request.Path}: {ex}");
				throw;
			}
			if (isGame)
			{
				GameRequestLog.Write($"{context.Response.StatusCode} {context.Request.Method} {context.Request.Path}");
				if (context.Response.StatusCode == 200 && long.TryParse(context.User?.FindFirst("user")?.Value, out long recUid))
				{
					string recName = GenericState.NameFromPath(context.Request.Path.Value);
					if (recName != "BatchRequest")
					{
						GenericState.Record(context.RequestServices.GetService<SqlSugar.ISqlSugarClient>(), recUid, recName, GenericState.ParseRequest(recName, gameBody));
					}
				}
			}
			if (context.Response.StatusCode == 404 && context.Request.Path.StartsWithSegments("/Game"))
			{
				context.Response.StatusCode = 200;
				context.Response.ContentType = "application/json;charset=utf-8";
				GameActionResult gameActionResult;
				long.TryParse(context.User?.FindFirst("user")?.Value, out long gameUid);
				Bd2.Server.iServices.IBatchService batchService = context.RequestServices.GetService<Bd2.Server.iServices.IBatchService>();
				if (gameUid > 0 && batchService != null && DispatchSafe(batchService, context.Request.Path.Value, gameBody, gameUid, out gameActionResult))
				{
					GameRequestLog.Write("DISPATCH " + context.Request.Path);
				}
				else if (ResultUtil.TryCreateGeneric(context.Request.Path.Value, gameBody, gameUid, context.RequestServices.GetService<SqlSugar.ISqlSugarClient>(), out gameActionResult))
				{
					logger.LogWarning("GENERIC FALLBACK: {Method} {Path}", context.Request.Method, context.Request.Path);
					GameRequestLog.Write("DEFAULT " + context.Request.Path);
				}
				else
				{
					logger.LogWarning("NOT IMPLEMENTED: {Method} {Path}", context.Request.Method, context.Request.Path);
					GameRequestLog.Write("MISSING " + context.Request.Path);
					gameActionResult = ResultUtil.CreateErrorResult(-3);
					gameActionResult.errorMessage = "接口未实现";
				}
				// Un rechazo por esta vía también se suaviza: con cualquier error el juego vuelve a la pantalla de título.
				if (gameActionResult != null && gameActionResult.errorType != 0) context.Items[ResultUtil.FailedItem] = true;
				string text2 = JsonConvert.SerializeObject((object)ResultUtil.Soften(context.Request.Path.Value, gameActionResult));
				await context.Response.WriteAsync(text2);
			}
			if (isGame && context.Response.StatusCode == 200 && !context.Items.ContainsKey(ResultUtil.FailedItem) && long.TryParse(context.User?.FindFirst("user")?.Value, out long misUid))
			{
				string misName = GenericState.NameFromPath(context.Request.Path.Value);
				if (misName != "BatchRequest")
					Bd2.Server.Common.Managers.MissionTracker.OnAction(context.RequestServices.GetService<SqlSugar.ISqlSugarClient>(), misUid, misName, GenericState.ParseRequest(misName, gameBody));
			}
		});
		webApplication.UseCors("GlupyGM");
		webApplication.UseAuthentication();
		webApplication.UseAuthorization();
		webApplication.MapControllers();
		webApplication.Run();
	}

	// Si la función falla, se anota y cuenta como rechazo en vez de cortar la conexión del jugador.
	private static bool DispatchSafe(Bd2.Server.iServices.IBatchService service, string path, string body, long uid, out GameActionResult result)
	{
		try
		{
			return service.TryDispatch(GenericState.NameFromPath(path), body, uid.ToString(), out result);
		}
		catch (Exception ex)
		{
			GameRequestLog.Write($"EXCEPTION DISPATCH {path}: {ex}");
			result = ResultUtil.CreateErrorResult(-2);
			return true;
		}
	}
}

internal static class GameRequestLog
{
	private static readonly object Gate = new object();

	public static void Write(string line)
	{
		try
		{
			string dir = System.IO.Path.Combine(System.AppContext.BaseDirectory, "logs");
			string cwdDir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "logs");
			System.IO.Directory.CreateDirectory(cwdDir);
			lock (Gate)
			{
				System.IO.File.AppendAllText(System.IO.Path.Combine(cwdDir, "game-requests.log"), System.DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + System.Environment.NewLine);
			}
		}
		catch
		{
		}
	}
}
