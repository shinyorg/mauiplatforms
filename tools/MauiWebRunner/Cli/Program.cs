using System.Diagnostics;
using MauiWebRunner.Cli;

const string DefaultSite = "https://shinyorg.github.io/mauiplatforms/runner/";
const int DefaultPort = 5733;

CliOptions options;
try
{
	options = CliOptions.Parse(args);
}
catch (CliException ex)
{
	Out.Error(ex.Message);
	return 1;
}
if (options.ShowHelp)
{
	CliOptions.PrintUsage();
	return 0;
}

using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
	e.Cancel = true;
	cancel.Cancel();
};

try
{
	// 1. The package: built from the head project, or the .apk / .ipa / .app given.
	var package = await PackageResolver.ResolveAsync(options, cancel.Token);
	Out.Step($"App package: {package}");

	// 2. The runner site: fetched from GitHub Pages and cached on disk, or a local build (--site <folder>).
	var site = await SiteSource.CreateAsync(options.Site ?? DefaultSite, cancel.Token);
	Out.Step($"Runner: {site.Description}");

	// 3. One localhost origin for both: the runner page fetches the app from /__app/ beside it.
	await using var server = await LocalServer.StartAsync(site, package, options.Port ?? DefaultPort, options.Port is null, cancel.Token);
	var url = $"{server.BaseUrl}/?apk=__app/{Uri.EscapeDataString(Path.GetFileName(package))}&renderer={options.Renderer}";
	Out.Step($"Serving on {server.BaseUrl}");
	Out.Info($"Open: {url}");

	if (options.OpenBrowser)
		OpenBrowser(url);

	Out.Info("Press Ctrl+C to stop.");
	await Task.Delay(Timeout.Infinite, cancel.Token).ContinueWith(_ => { }, TaskScheduler.Default);
	Out.Info("Stopping.");
	return 0;
}
catch (OperationCanceledException)
{
	return 130;
}
catch (CliException ex)
{
	Out.Error(ex.Message);
	return 1;
}

static void OpenBrowser(string url)
{
	try
	{
		Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
	}
	catch (Exception ex)
	{
		Out.Warn($"Couldn't open the browser ({ex.Message}): open the URL above yourself.");
	}
}
