using Bench.Pages;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;

namespace Bench;

/// <summary>The app: a Shell with a flyout, as most MAUI apps start, opening on <see cref="MainPage"/>.</summary>
public class BenchApp : Application
{
	protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState)
	{
		var shell = new Shell { FlyoutBehavior = FlyoutBehavior.Flyout, Title = "Bench" };
		shell.Items.Add(new FlyoutItem
		{
			Title = "Today",
			Items = { new ShellContent { Title = "Today", Route = "today", ContentTemplate = new DataTemplate(static () => new MainPage()) } },
		});
		shell.Items.Add(new FlyoutItem
		{
			Title = "All tasks",
			Items = { new ShellContent { Title = "All tasks", Route = "all", ContentTemplate = new DataTemplate(static () => new CollectionPage()) } },
		});
		var window = new Window(shell) { Title = "Bench" };
#if MACOS || MACCATALYST
		// The same phone-sized window on the desktop heads.
		window.Width = 430;
		window.Height = 932;
#endif
		return window;
	}
}

public static class BenchHost
{
	/// <summary>The head's name: backend-platform.</summary>
	public const string Name = Backend + "-" + Platform;

#if BENCH_SKIA
	public const string Backend = "skia";
#elif BENCH_IMPELLER
	public const string Backend = "impeller";
#elif BENCH_GRAPHICS
	public const string Backend = "graphics";
#elif BENCH_DOM
	public const string Backend = "dom";
#else
	public const string Backend = "native";
#endif

#if ANDROID
	public const string Platform = "android";
#elif IOS
	public const string Platform = "ios";
#elif MACCATALYST
	public const string Platform = "maccatalyst";
#elif MACOS
	public const string Platform = "macos";
#elif BROWSER
	public const string Platform = "web";
#else
	public const string Platform = "other";
#endif

	/// <summary>First managed code: the head's Main (or Application constructor on Android).</summary>
	public static void Started()
	{
		BenchTrace.Mark("main");
		BenchTrace.Head = Name;
	}

	/// <summary>Builds the app with the head's backend call, marking the builder's start and end.</summary>
	public static MauiApp Build(Action<MauiAppBuilder> useBackend)
	{
		BenchTrace.Mark("create-maui-app");
		var builder = MauiApp.CreateBuilder();
		useBackend(builder);
		var app = builder.Build();
		BenchTrace.Mark("maui-app-built");
		return app;
	}

	/// <summary>The browser's query string as settings: ?bench=full&amp;exit=1 → BENCH_MODE, BENCH_EXIT.</summary>
	public static void ReadQuery(string? search)
	{
		foreach (var pair in (search ?? "").TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2))
			BenchDriver.Settings["BENCH_" + Uri.UnescapeDataString(pair[0]).ToUpperInvariant()] = Uri.UnescapeDataString(pair[1]);
	}
}
