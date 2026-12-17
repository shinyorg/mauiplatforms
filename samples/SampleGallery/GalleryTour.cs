using Microsoft.Maui.Authentication;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;

namespace SampleGallery;

/// <summary>
/// Test hooks every head shares, whatever the backend. The browser heads read them from the page's URL
/// (<see cref="StartFromQuery"/>):
/// <list type="bullet">
/// <item><c>?maui-gallery-page=Title</c>: opens that gallery page.</item>
/// <item><c>?maui-gallery-tour=1</c>: opens every page of every tab in turn, writing <c>[tour] Title</c> to the console
/// before each one, so whatever the backend logs while a page opens follows its marker; ends with
/// <c>[tour] done: N pages, M failed to open</c>. <c>&amp;maui-gallery-tour-skip=N</c> starts at the page after the first N.</item>
/// <item><c>?maui-gallery-modal=popup</c> (with <c>maui-gallery-page=Modal Pages</c>): pushes that modal when the page
/// opens (popup, dialog, full or stacked), as <see cref="Pages.ModalDemoPage.AutoOpen"/> says.</item>
/// <item><c>?maui-gallery-essentials=1</c>: runs <see cref="EssentialsCheck"/> (one <c>[essentials]</c> line per call).</item>
/// <item><c>?maui-gallery-theme=id</c>: wears that Platform.Maui.Themes theme (cupertino, material, fluent, adwaita, macos,
/// high-contrast; <c>gallery</c> for the gallery's own look), as if picked on the Themes page.</item>
/// <item><c>?maui-gallery-auth=popup|redirect|blocked|cancel&amp;maui-gallery-auth-provider=URL</c>: a WebAuthenticator
/// sign-in against that identity provider (the demo one without it), logged as <c>[auth] ...</c> lines. Popup mode logs
/// <c>[auth] ready</c> and starts 2 s later, so a test can click the page first (a popup needs user activation);
/// <c>blocked</c> expects no click, <c>cancel</c> cancels after 4 s. A redirect sign-in's result is logged on the next
/// start, as <c>[auth] redirect result: ...</c>.</item>
/// </list>
/// The backends' own hooks (SKIA_TOUR, IMPELLER_TOUR, MG_TOUR, ...) still snapshot each page on the native heads.
/// </summary>
public static class GalleryTour
{
	/// <summary>Starts whatever <paramref name="query"/> (the URL's search part, "?a=b&amp;c=d") asks for.</summary>
	public static void StartFromQuery(string? query)
	{
		var values = (query ?? string.Empty).TrimStart('?')
			.Split('&', StringSplitOptions.RemoveEmptyEntries)
			.Select(static pair => pair.Split('=', 2))
			.ToDictionary(static p => Uri.UnescapeDataString(p[0]), static p => p.Length > 1 ? Uri.UnescapeDataString(p[1].Replace('+', ' ')) : string.Empty);
		if (values.TryGetValue("maui-gallery-modal", out var modal) && modal.Length > 0)
			Pages.ModalDemoPage.AutoOpen = modal;
		var dispatcher = Dispatcher.GetForCurrentThread();
		if (dispatcher is null)
			return;
		if (values.TryGetValue("maui-gallery-theme", out var themeId) && themeId.Length > 0)
			GalleryThemes.Select(Platform.Maui.Themes.MauiThemes.Find(themeId));
		if (GalleryAuth.TakeRedirectResult())
		{
			Console.WriteLine($"[auth] redirect result: {GalleryAuth.Describe(GalleryAuth.RedirectResult!)}");
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), static () => MainShell.Current?.Navigate("Location, Sensors & Speech"));
		}
		else if (values.TryGetValue("maui-gallery-auth", out var auth) && GalleryAuth.Browser is { } browser)
			StartAuth(dispatcher, browser, auth, values.TryGetValue("maui-gallery-auth-provider", out var provider) ? provider : null);
		if (values.TryGetValue("maui-gallery-essentials", out var essentials) && essentials is "1" or "true")
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), static () => _ = RunEssentialsAsync());
		if (values.TryGetValue("maui-gallery-tour", out var tour) && tour is "1" or "true")
			Run(dispatcher, TimeSpan.FromSeconds(1.2), skip: values.TryGetValue("maui-gallery-tour-skip", out var skip) && int.TryParse(skip, out var count) ? count : 0);
		else if (values.TryGetValue("maui-gallery-page", out var page) && page.Length > 0)
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => MainShell.Current?.Navigate(page));
	}

	static void StartAuth(IDispatcher dispatcher, GalleryAuth.BrowserHooks browser, string mode, string? provider)
	{
		var callback = browser.CallbackUrl();
		var url = provider is { Length: > 0 } ? GalleryAuth.ProviderUrl(provider, callback, "tour") : GalleryAuth.DemoProviderUrl(callback, "tour");
		browser.UseRedirect(mode == "redirect");
		Console.WriteLine("[auth] ready");
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(2), async () =>
		{
			using var cancel = new CancellationTokenSource();
			if (mode == "cancel")
				cancel.CancelAfter(TimeSpan.FromSeconds(4));
			try
			{
				var result = await WebAuthenticator.Default.AuthenticateAsync(new WebAuthenticatorOptions { Url = url, CallbackUrl = callback }, cancel.Token);
				Console.WriteLine($"[auth] result: {GalleryAuth.Describe(result)}");
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[auth] failed: {GalleryAuth.Describe(ex)}");
			}
		});
	}

	static async Task RunEssentialsAsync()
	{
		await EssentialsCheck.RunAsync(Path.Combine(Path.GetTempPath(), "gallery-essentials", "report.txt"));
		Console.WriteLine("[essentials] done");
	}

	/// <summary>Opens every gallery page in turn, <paramref name="dwell"/> apart; <paramref name="afterEach"/> runs before the next one.</summary>
	public static void Run(IDispatcher dispatcher, TimeSpan dwell, Action<int, string>? afterEach = null, Action? done = null, int skip = 0)
	{
		var titles = MainShell.Tabs.SelectMany(static t => t.Items).Select(static i => i.Title).Distinct().ToList();
		var index = Math.Clamp(skip, 0, titles.Count);
		var failed = 0;
		void Next()
		{
			if (index >= titles.Count || MainShell.Current is not { } shell)
			{
				Console.WriteLine($"[tour] done: {titles.Count} pages, {failed} failed to open");
				done?.Invoke();
				return;
			}
			var number = index;
			var title = titles[index++];
			Console.WriteLine($"[tour] {title}");
			try
			{
				shell.Navigate(title);
			}
			catch (Exception ex)
			{
				failed++;
				Console.WriteLine($"[tour] {title} failed to open: {ex}");
			}
			dispatcher.DispatchDelayed(dwell, () =>
			{
				afterEach?.Invoke(number, title);
				Next();
			});
		}
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1.5), Next);
	}
}
