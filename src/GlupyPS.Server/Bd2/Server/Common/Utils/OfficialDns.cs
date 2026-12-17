using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace Bd2.Server.Common.Utils;

public static class OfficialDns
{
	private static readonly string[] ApiHosts = new string[3] { "mt.bd2.pmang.cloud", "global.neowizplay.com", "loki.bd2.pmang.cloud" };

	private static IPAddress[] _apiIps = new IPAddress[2]
	{
		IPAddress.Parse("13.196.130.192"),
		IPAddress.Parse("57.181.118.137")
	};

	private static IPAddress[] _cdnIps = new IPAddress[2]
	{
		IPAddress.Parse("23.205.46.173"),
		IPAddress.Parse("23.205.46.162")
	};

	private static readonly ConcurrentDictionary<string, (IPAddress ip, int fails)> _hostIp = new ConcurrentDictionary<string, (IPAddress, int)>();

	private static readonly string[] DohEndpoints = new string[2] { "https://223.5.5.5/resolve?name={0}&type=A", "https://1.1.1.1/dns-query?name={0}&type=A" };

	private static readonly HttpClient Http = MakeHandlerAsClient(MakeHandler(), TimeSpan.FromSeconds(10.0));

	private static readonly HttpClient BigHttp = MakeHandlerAsClient(MakeHandler(), TimeSpan.FromMinutes(15.0));

	public static HttpClient Client => Http;

	private static IPAddress[] PoolFor(string host)
	{
		string[] apiHosts = ApiHosts;
		foreach (string value in apiHosts)
		{
			if (host.Equals(value, StringComparison.OrdinalIgnoreCase))
			{
				return _apiIps;
			}
		}
		return _cdnIps;
	}

	private static SocketsHttpHandler MakeHandler()
	{
		SocketsHttpHandler socketsHttpHandler = new SocketsHttpHandler
		{
			UseProxy = false,
			ConnectTimeout = TimeSpan.FromSeconds(10.0)
		};
		socketsHttpHandler.SslOptions.RemoteCertificateValidationCallback = (object _, X509Certificate? _, X509Chain? _, SslPolicyErrors _) => true;
		socketsHttpHandler.ConnectCallback = async (SocketsHttpConnectionContext ctx, CancellationToken ct) =>
		{
			string host = ctx.DnsEndPoint.Host;
			int port = ctx.DnsEndPoint.Port;
			if (IPAddress.TryParse(host, out IPAddress address))
			{
				Socket s0 = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
				{
					NoDelay = true
				};
				await s0.ConnectAsync(address, port, ct);
				return new NetworkStream(s0, ownsSocket: true);
			}
			IPAddress iPAddress = await ResolveForConnectAsync(host);
			Socket s1 = new Socket(iPAddress.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
			{
				NoDelay = true
			};
			await s1.ConnectAsync(iPAddress, port, ct);
			return new NetworkStream(s1, ownsSocket: true);
		};
		return socketsHttpHandler;
	}

	private static HttpClient MakeHandlerAsClient(SocketsHttpHandler handler, TimeSpan timeout)
	{
		return new HttpClient(handler)
		{
			Timeout = timeout
		};
	}

	public static void Configure(string apiCsv, string cdnCsv)
	{
		_apiIps = ParseCsv(apiCsv) ?? _apiIps;
		_cdnIps = ParseCsv(cdnCsv) ?? _cdnIps;
		_hostIp.Clear();
	}

	private static IPAddress[]? ParseCsv(string? csv)
	{
		if (string.IsNullOrWhiteSpace(csv))
		{
			return null;
		}
		IPAddress[] array = (from x in csv.Split(',', StringSplitOptions.RemoveEmptyEntries)
			select x.Trim() into x
			where IPAddress.TryParse(x, out IPAddress _)
			select x).Select(IPAddress.Parse).ToArray();
		if (array.Length == 0)
		{
			return null;
		}
		return array;
	}

	private static bool IsFakeTunIp(IPAddress ip)
	{
		byte[] addressBytes = ip.GetAddressBytes();
		if (addressBytes.Length == 4 && addressBytes[0] == 198)
		{
			if (addressBytes[1] != 18)
			{
				return addressBytes[1] == 19;
			}
			return true;
		}
		return false;
	}

	private static async Task<IPAddress?> ResolveViaDohAsync(string host)
	{
		string[] dohEndpoints = DohEndpoints;
		foreach (string text in dohEndpoints)
		{
			try
			{
				string requestUri = text.Replace("{0}", host);
				using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(3.0));
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, requestUri);
				req.Headers.Accept.ParseAdd("application/dns-json");
				using HttpResponseMessage resp = await Http.SendAsync(req, cts.Token);
				string[] array = (await resp.Content.ReadAsStringAsync(cts.Token)).Split('"');
				foreach (string ipString in array)
				{
					if (IPAddress.TryParse(ipString, out IPAddress address) && !IPAddress.IsLoopback(address) && !IsFakeTunIp(address))
					{
						return address;
					}
				}
			}
			catch
			{
			}
		}
		return null;
	}

	public static async Task<IPAddress> ResolveForConnectAsync(string host)
	{
		if (_hostIp.TryGetValue(host, out (IPAddress, int) value) && value.Item2 < 2)
		{
			return value.Item1;
		}
		try
		{
			IPAddress iPAddress = (await Dns.GetHostAddressesAsync(host)).FirstOrDefault((IPAddress ip) => !IPAddress.IsLoopback(ip) && !IsFakeTunIp(ip));
			if (iPAddress != null)
			{
				_hostIp[host] = (iPAddress, 0);
				return iPAddress;
			}
		}
		catch
		{
		}
		IPAddress[] pool = PoolFor(host);
		Task<IPAddress?> probeTask = ProbeAllIpsAsync(host, pool);
		Task<IPAddress?> dohTask = ResolveViaDohAsync(host);
		IPAddress iPAddress2;
		if (await Task.WhenAny(probeTask, dohTask) == probeTask)
		{
			iPAddress2 = await probeTask;
			if (iPAddress2 == null)
			{
				iPAddress2 = await dohTask;
			}
		}
		else
		{
			iPAddress2 = await dohTask;
			if (iPAddress2 == null)
			{
				iPAddress2 = await probeTask;
			}
		}
		if (iPAddress2 == null)
		{
			iPAddress2 = pool[0];
		}
		_hostIp[host] = (iPAddress2, 0);
		return iPAddress2;
	}

	private static async Task<IPAddress?> ProbeAllIpsAsync(string host, IPAddress[] pool)
	{
		List<Task<IPAddress>> tasks = pool.Select(async (IPAddress ip) => (await ProbeAsync(ip, host)) ? ip : null).ToList();
		while (tasks.Count > 0)
		{
			Task<IPAddress> task = await Task.WhenAny(tasks);
			tasks.Remove(task);
			IPAddress iPAddress = await task;
			if (iPAddress != null)
			{
				return iPAddress;
			}
		}
		return null;
	}

	private static async Task<bool> ProbeAsync(IPAddress ip, string host)
	{
		try
		{
			using Socket tcp = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
			{
				NoDelay = true
			};
			using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(3.0));
			await tcp.ConnectAsync(ip, 443, cts.Token);
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static void ReportFailure(string host)
	{
		if (_hostIp.TryGetValue(host, out (IPAddress, int) value))
		{
			_hostIp[host] = (value.Item1, value.Item2 + 1);
		}
	}

	public static async Task<HttpResponseMessage> GetAsync(string url)
	{
		try
		{
			return await Http.GetAsync(url);
		}
		catch
		{
			ReportFailure(new Uri(url).Host);
			throw;
		}
	}

	public static async Task<HttpResponseMessage> GetBigAsync(string url)
	{
		try
		{
			return await BigHttp.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
		}
		catch
		{
			ReportFailure(new Uri(url).Host);
			throw;
		}
	}

	public static async Task<HttpResponseMessage> SendAsync(HttpRequestMessage msg)
	{
		try
		{
			return await Http.SendAsync(msg);
		}
		catch
		{
			ReportFailure(msg.RequestUri?.Host ?? "unknown");
			throw;
		}
	}
}
