using System.Net;
using System.Net.Sockets;
using Shiny.Net.HttpServer;

namespace MauiWebRunner.Cli;

/// <summary>
/// The localhost server (Shiny.Net.HttpServer, loopback only): the app package at /__app/{name}, and the runner site at
/// every other path. One origin, so the runner's service workers and Cache API hand-over work as on GitHub Pages.
/// </summary>
sealed class LocalServer : IAsyncDisposable
{
	static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		[".html"] = "text/html; charset=utf-8",
		[".js"] = "text/javascript; charset=utf-8",
		[".mjs"] = "text/javascript; charset=utf-8",
		[".css"] = "text/css; charset=utf-8",
		[".json"] = "application/json; charset=utf-8",
		[".map"] = "application/json; charset=utf-8",
		[".txt"] = "text/plain; charset=utf-8",
		[".wasm"] = "application/wasm",
		[".dll"] = "application/octet-stream",
		[".pdb"] = "application/octet-stream",
		[".dat"] = "application/octet-stream",
		[".blat"] = "application/octet-stream",
		[".webcil"] = "application/octet-stream",
		[".png"] = "image/png",
		[".jpg"] = "image/jpeg",
		[".svg"] = "image/svg+xml",
		[".ico"] = "image/x-icon",
		[".ttf"] = "font/ttf",
		[".otf"] = "font/otf",
		[".woff"] = "font/woff",
		[".woff2"] = "font/woff2",
		[".apk"] = "application/vnd.android.package-archive",
		[".ipa"] = "application/octet-stream",
	};

	readonly HttpServer _server;

	LocalServer(HttpServer server, string baseUrl)
	{
		_server = server;
		BaseUrl = baseUrl;
	}

	public string BaseUrl { get; }

	/// <param name="fallbackToFreePort">Take any free port when <paramref name="port"/> is busy.</param>
	public static async Task<LocalServer> StartAsync(SiteSource site, string package, int port, bool fallbackToFreePort, CancellationToken ct)
	{
		if (port != 0 && fallbackToFreePort && !IsFree(port))
			port = 0;
		port = port == 0 ? FreePort() : port;

		var appPath = $"/__app/{Uri.EscapeDataString(Path.GetFileName(package))}";
		var server = new HttpServer(new HttpServerOptions { Address = IPAddress.Loopback, Port = port });
		server.OnRequest(ctx => HandleAsync(ctx, site, package, appPath));
		try
		{
			await server.StartAsync(ct);
		}
		catch (SocketException ex)
		{
			throw new CliException($"Couldn't listen on port {port}: {ex.Message} (pick another with --port).");
		}
		return new LocalServer(server, $"http://localhost:{port}");
	}

	static async Task HandleAsync(HttpContext ctx, SiteSource site, string package, string appPath)
	{
		var ct = ctx.RequestAborted;
		var path = ctx.Request.Path;
		if (ctx.Request.Method is not ("GET" or "HEAD"))
		{
			ctx.Response.StatusCode = 405;
			return;
		}

		if (string.Equals(path, appPath, StringComparison.Ordinal))
		{
			await SendFileAsync(ctx, package, ct);
			return;
		}

		string? file;
		try
		{
			file = await site.GetFileAsync(path, ct);
		}
		catch (HttpRequestException ex)
		{
			Out.Warn($"{path}: {ex.Message}");
			ctx.Response.StatusCode = 502;
			await ctx.Response.WriteTextAsync($"Couldn't download {path} from the runner site: {ex.Message}", "text/plain; charset=utf-8", ct);
			return;
		}

		if (file is null)
		{
			ctx.Response.StatusCode = 404;
			await ctx.Response.WriteTextAsync("Not found", "text/plain; charset=utf-8", ct);
			return;
		}
		await SendFileAsync(ctx, file, ct);
	}

	static async Task SendFileAsync(HttpContext ctx, string file, CancellationToken ct)
	{
		var contentType = ContentTypes.GetValueOrDefault(Path.GetExtension(file), "application/octet-stream");
		await using var stream = File.OpenRead(file);
		ctx.Response.ContentLength = stream.Length;
		await ctx.Response.WriteStreamAsync(stream, contentType, ct);
	}

	static bool IsFree(int port)
	{
		try
		{
			using var probe = new TcpListener(IPAddress.Loopback, port);
			probe.Start();
			return true;
		}
		catch (SocketException)
		{
			return false;
		}
	}

	static int FreePort()
	{
		using var probe = new TcpListener(IPAddress.Loopback, 0);
		probe.Start();
		return ((IPEndPoint)probe.LocalEndpoint).Port;
	}

	public async ValueTask DisposeAsync()
	{
		await _server.StopAsync(CancellationToken.None);
		await _server.DisposeAsync();
	}
}
