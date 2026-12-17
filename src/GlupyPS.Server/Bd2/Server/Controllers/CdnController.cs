using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bd2.Server.Common;
using Bd2.Server.Common.Utils;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Bd2.Server.Controllers;

[ApiController]
public class CdnController : ControllerBase
{
	private const long MinFreeBytes = 5368709120L;

	private const long MaxCacheBytes = 42949672960L;

	private readonly ILogger<CdnController> _logger;

	private readonly string _cacheRoot;

	private static long _seq;

	private static string PinnedVersion => AppSettings.app("AssetVersionLock");

	public CdnController(ILogger<CdnController> logger, IWebHostEnvironment env)
	{
		_logger = logger;
		_cacheRoot = ResolveCacheRoot(env);
		try
		{
			Directory.CreateDirectory(_cacheRoot);
		}
		catch
		{
		}
		logger.LogInformation("CDN cache dir: {Dir}", _cacheRoot);
	}

	private static string ResolveCacheRoot(IWebHostEnvironment env)
	{
		string text = AppSettings.app("CdnCache");
		if (string.IsNullOrWhiteSpace(text))
		{
			text = "cache";
		}
		if (!Path.IsPathRooted(text))
		{
			return Path.GetFullPath(Path.Combine(env.ContentRootPath, text));
		}
		return Path.GetFullPath(text);
	}

	[HttpGet("/ServerData/{*path}")]
	[HttpGet("/GameData/{*path}")]
	[HttpGet("/StandaloneWindows64/{*path}")]
	[HttpGet("/PC/{*path}")]
	[HttpGet("/media/{*path}")]
	public async Task Proxy()
	{
		string requestPath = Request.Path.Value;
		if (IsBlockedCatalogVersion(requestPath, out var requestedVersion))
		{
			_logger.LogWarning("CDN 版本锁已拦截 catalog 请求：请求版本 {Requested}，当前服务端适配 {Pinned}。客户端将回退到已缓存的 catalog（这是期望行为）。如需跟随客户端升级，请先重新生成 design_dbs，再修改 appsettings.json 的 AssetVersionLock。", requestedVersion, PinnedVersion);
			Response.StatusCode = 404;
			byte[] bytes = Encoding.UTF8.GetBytes("catalog version locked by local server");
			Response.ContentType = "text/plain; charset=utf-8";
			Response.ContentLength = bytes.Length;
			await Response.Body.WriteAsync(bytes, 0, bytes.Length);
			return;
		}
		string path = requestPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
		string cachePath = Path.GetFullPath(Path.Combine(_cacheRoot, path));
		if (!cachePath.StartsWith(_cacheRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
		{
			Response.StatusCode = 400;
			return;
		}
		if (System.IO.File.Exists(cachePath))
		{
			Response.StatusCode = 200;
			Response.ContentType = ContentTypeFor(cachePath);
			await using FileStream fs0 = System.IO.File.OpenRead(cachePath);
			Response.ContentLength = fs0.Length;
			await fs0.CopyToAsync(Response.Body);
			return;
		}
		if (requestPath.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
		{
			string text = AppSettings.app("CdnUpstream").TrimEnd('/');
			if (string.IsNullOrEmpty(text))
			{
				text = "https://dl.bd2.pmang.cloud";
			}
			_logger.LogInformation("CDN redirect: {Path}", requestPath);
			Response.Redirect(text + requestPath, permanent: false);
			return;
		}
		string text2 = AppSettings.app("CdnUpstream").TrimEnd('/');
		if (string.IsNullOrEmpty(text2))
		{
			text2 = "https://dl.bd2.pmang.cloud";
		}
		string text3 = ((requestPath.StartsWith("/ServerData") || requestPath.StartsWith("/GameData")) ? text2 : "https://mt.bd2.pmang.cloud");
		string url = text3 + requestPath;
		_logger.LogInformation("CDN miss: {Path} -> {Upstream}", requestPath, text3);
		HttpResponseMessage resp = await OfficialDns.GetBigAsync(url);
		if (resp.StatusCode == HttpStatusCode.OK && !Request.Headers.ContainsKey("Range") && (resp.Content.Headers.ContentLength ?? 1) > 0 && HasCacheRoom(resp.Content.Headers.ContentLength.GetValueOrDefault()))
		{
			Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
			string tmp = cachePath + ".tmp" + Interlocked.Increment(ref _seq);
			try
			{
				await using (FileStream fs0 = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1048576, useAsync: true))
				{
					await resp.Content.CopyToAsync(fs0);
				}
				try
				{
					System.IO.File.Move(tmp, cachePath);
				}
				catch (IOException)
				{
					try
					{
						System.IO.File.Delete(tmp);
					}
					catch
					{
					}
				}
				_logger.LogInformation("CDN cached: {Path}", requestPath);
			}
			catch
			{
				try
				{
					System.IO.File.Delete(tmp);
				}
				catch
				{
				}
			}
			if (System.IO.File.Exists(cachePath))
			{
				Response.StatusCode = 200;
				Response.ContentType = ContentTypeFor(cachePath);
				await using FileStream fs0 = System.IO.File.OpenRead(cachePath);
				Response.ContentLength = fs0.Length;
				await fs0.CopyToAsync(Response.Body);
				return;
			}
		}
		Response.StatusCode = (int)resp.StatusCode;
		foreach (KeyValuePair<string, IEnumerable<string>> header in resp.Headers)
		{
			if (header.Key != "Transfer-Encoding")
			{
				Response.Headers[header.Key] = header.Value.ToArray();
			}
		}
		foreach (KeyValuePair<string, IEnumerable<string>> header2 in resp.Content.Headers)
		{
			Response.Headers[header2.Key] = header2.Value.ToArray();
		}
		await resp.Content.CopyToAsync(Response.Body);
	}

	private static bool IsBlockedCatalogVersion(string path, out string requestedVersion)
	{
		requestedVersion = "";
		string pinnedVersion = PinnedVersion;
		if (string.IsNullOrWhiteSpace(pinnedVersion))
		{
			return false;
		}
		if (!path.Contains("catalog_", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string[] array = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i + 1 < array.Length; i++)
		{
			if (array[i + 1].StartsWith("catalog_", StringComparison.OrdinalIgnoreCase))
			{
				requestedVersion = array[i];
				return !string.Equals(requestedVersion, pinnedVersion, StringComparison.OrdinalIgnoreCase);
			}
		}
		return false;
	}

	private bool HasCacheRoom(long incoming)
	{
		try
		{
			string pathRoot = Path.GetPathRoot(_cacheRoot);
			if (!string.IsNullOrEmpty(pathRoot))
			{
				DriveInfo driveInfo = new DriveInfo(pathRoot);
				if (driveInfo.AvailableFreeSpace < 5368709120L + incoming)
				{
					_logger.LogWarning("缓存盘 {Drive} 剩余 {Free:F1}GB，低于阈值，本次仅透传不缓存。可在 appsettings.json 用 CdnCache 换到空间更大的盘。", pathRoot, (double)driveInfo.AvailableFreeSpace / 1024.0 / 1024.0 / 1024.0);
					return false;
				}
			}
			if (CurrentCacheBytes() + incoming > 42949672960L)
			{
				_logger.LogWarning("缓存已达上限 {Max}GB，本次仅透传不缓存。", 40L);
				return false;
			}
			return true;
		}
		catch
		{
			return true;
		}
	}

	private long CurrentCacheBytes()
	{
		try
		{
			if (!Directory.Exists(_cacheRoot))
			{
				return 0L;
			}
			return new DirectoryInfo(_cacheRoot).EnumerateFiles("*", SearchOption.AllDirectories).Sum((FileInfo f) =>
			{
				try
				{
					return f.Length;
				}
				catch
				{
					return 0L;
				}
			});
		}
		catch
		{
			return 0L;
		}
	}

	private static string ContentTypeFor(string path)
	{
		return Path.GetExtension(path).ToLowerInvariant() switch
		{
			".json" => "application/json", 
			".hash" => "text/plain", 
			".txt" => "text/plain", 
			".xml" => "text/xml", 
			_ => "binary/octet-stream", 
		};
	}
}
