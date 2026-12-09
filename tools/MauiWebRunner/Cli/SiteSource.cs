using System.Collections.Concurrent;

namespace MauiWebRunner.Cli;

/// <summary>
/// The MAUI Web Runner's static files, served from localhost so the runner and the app package share one origin.
/// From a URL (GitHub Pages by default) each file is downloaded the first time it's asked for and cached under
/// ~/.mauiwebrunner/site/{build}, keyed by the site's version.txt: a new deploy is a fresh cache, and a cached build
/// keeps working offline. From a folder (a local dist/), files are served as they are.
/// </summary>
sealed class SiteSource
{
	static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

	readonly Uri? _remote;
	readonly string _root;
	readonly ConcurrentDictionary<string, Lazy<Task<bool>>> _downloads = new();

	SiteSource(Uri? remote, string root, string description)
	{
		_remote = remote;
		_root = root;
		Description = description;
	}

	public string Description { get; }

	public static async Task<SiteSource> CreateAsync(string site, CancellationToken ct)
	{
		if (Directory.Exists(site))
		{
			var folder = Path.GetFullPath(site);
			return File.Exists(Path.Combine(folder, "index.html"))
				? new SiteSource(null, folder, folder)
				: throw new CliException($"{folder} has no index.html: --site wants the dist/ folder build-site.sh makes.");
		}

		if (!Uri.TryCreate(site.EndsWith('/') ? site : site + "/", UriKind.Absolute, out var remote))
			throw new CliException($"--site: {site} is neither a folder nor a URL.");

		var cacheRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".mauiwebrunner", "site", remote.Host);
		var version = await GetVersionAsync(remote, ct);
		if (version is not null)
			return new SiteSource(remote, Path.Combine(cacheRoot, version), $"{remote} (build {version})");

		// Offline, or a site without version.txt: the newest build cached before, else straight from the site.
		var cached = Directory.Exists(cacheRoot)
			? new DirectoryInfo(cacheRoot).GetDirectories().OrderByDescending(d => d.LastWriteTimeUtc).FirstOrDefault()
			: null;
		if (cached is not null)
		{
			Out.Warn($"Couldn't reach {remote}: using the runner cached from build {cached.Name}.");
			return new SiteSource(remote, cached.FullName, $"{remote} (cached build {cached.Name})");
		}
		return new SiteSource(remote, Path.Combine(cacheRoot, "unversioned"), remote.ToString());
	}

	static async Task<string?> GetVersionAsync(Uri remote, CancellationToken ct)
	{
		try
		{
			using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
			timeout.CancelAfter(TimeSpan.FromSeconds(10));
			var text = (await Http.GetStringAsync(new Uri(remote, "version.txt"), timeout.Token)).Trim();
			var safe = new string(text.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_').ToArray());
			return safe.Length > 0 ? safe : null;
		}
		catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
		{
			return null;
		}
	}

	/// <summary>The local file for a request path ("dom/" is dom/index.html), downloading it first if needed; null if none.</summary>
	public async Task<string?> GetFileAsync(string requestPath, CancellationToken ct)
	{
		var relative = Uri.UnescapeDataString(requestPath).TrimStart('/');
		if (relative.Length == 0 || relative.EndsWith('/'))
			relative += "index.html";

		var segments = relative.Split('/');
		if (segments.Any(s => s is "" or "." or ".." || s.Contains('\\')))
			return null;

		var local = Path.Combine([_root, .. segments]);
		if (File.Exists(local))
			return local;
		if (_remote is null)
			return null;

		// One download per file, however many requests ask for it at once.
		var download = _downloads.GetOrAdd(relative, path => new Lazy<Task<bool>>(() => DownloadAsync(path, local)));
		var found = await download.Value.WaitAsync(ct);
		if (!found)
			_downloads.TryRemove(relative, out _);
		return found ? local : null;
	}

	async Task<bool> DownloadAsync(string relative, string local)
	{
		using var response = await Http.GetAsync(new Uri(_remote!, relative), HttpCompletionOption.ResponseHeadersRead);
		if (!response.IsSuccessStatusCode)
			return false;

		Directory.CreateDirectory(Path.GetDirectoryName(local)!);
		var partial = $"{local}.{Guid.NewGuid():N}.part";
		await using (var file = File.Create(partial))
			await response.Content.CopyToAsync(file);
		File.Move(partial, local, overwrite: true);
		return true;
	}
}
