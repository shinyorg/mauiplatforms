using Microsoft.Maui.Authentication;
using Microsoft.Maui.Dispatching;

namespace SampleGallery;

/// <summary>
/// What the gallery's web authentication demo needs from a browser head. The drawn backends compile the gallery into a
/// plain net11.0 library, which can't see Platform.Maui.Web.Essentials' <c>WebAuthenticatorWeb</c>, so each browser
/// head hands it over from its Program.cs:
/// <code>
/// GalleryAuth.Browser = new(
///     () => WebAuthenticatorWeb.CallbackUrl,
///     redirect => WebAuthenticatorWeb.Mode = redirect ? WebAuthenticatorMode.Redirect : WebAuthenticatorMode.Auto,
///     () => WebAuthenticatorWeb.TryGetRedirectResult(out var result) ? result : null);
/// </code>
/// The native heads leave it null: their sign-in needs a registered URL scheme and a real identity provider. They are
/// checked with <see cref="StartFromEnvironment"/> instead.
/// </summary>
public static class GalleryAuth
{
	public sealed record BrowserHooks(Func<Uri> CallbackUrl, Action<bool> UseRedirect, Func<WebAuthenticatorResult?> TakeRedirectResult);

	public static BrowserHooks? Browser { get; set; }

	/// <summary>The result a redirect sign-in came back with, taken when the app started (<see cref="TakeRedirectResult"/>).</summary>
	public static WebAuthenticatorResult? RedirectResult { get; private set; }

	/// <summary>
	/// Called as the app starts (GalleryTour.StartFromQuery): after a redirect sign-in the app has just started again,
	/// and the result waits to be picked up. True when there was one.
	/// </summary>
	public static bool TakeRedirectResult()
	{
		RedirectResult = Browser?.TakeRedirectResult();
		return RedirectResult is not null;
	}

	/// <summary>
	/// The native heads' callback: <c>skiagallery://callback</c>, <c>impellergallery://callback</c> or
	/// <c>mggallery://callback</c>. iOS and Android register the scheme (Info.plist, a WebAuthenticatorCallbackActivity);
	/// macOS's sign-in sheet catches it itself; the Windows and Linux hosts stand a loopback address in for it.
	/// </summary>
	public static Uri NativeCallbackUrl { get; } = new($"{Backend.EnvironmentPrefix.ToLowerInvariant()}gallery://callback");

	/// <summary>
	/// <c>&lt;BACKEND&gt;_AUTH=https://provider/authorize</c> (SKIA_AUTH, IMPELLER_AUTH, MG_AUTH) on a native head: a
	/// WebAuthenticator sign-in against that provider, calling back to <see cref="NativeCallbackUrl"/>, logged as
	/// <c>[auth] starting|result|failed: ...</c> lines on standard output (Android's logcat shows only that). The session
	/// is ephemeral, so iOS and macOS ask nothing before the sheet opens.
	/// </summary>
	/// <remarks>
	/// It starts a second after <paramref name="window"/> is first activated (the sheet needs the app in the foreground);
	/// a host whose window never activates (Linux under Xvfb, with no window manager) starts it after 10 s instead. On the
	/// iOS simulator, the first launch right after <c>simctl install</c> sometimes fails with "could not be started":
	/// .NET MAUI's own session, before the system has the new app's URL scheme; later launches sign in.
	/// </remarks>
	public static void StartFromEnvironment(Microsoft.Maui.Controls.Window window)
	{
		if (Environment.GetEnvironmentVariable(Backend.EnvironmentPrefix + "_AUTH") is not { Length: > 0 } provider)
			return;
		if (Dispatcher.GetForCurrentThread() is not { } dispatcher)
			return;
		var started = false;
		void Start()
		{
			if (started)
				return;
			started = true;
			window.Activated -= OnActivated;
			dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), () => _ = SignInAsync(provider));
		}
		void OnActivated(object? sender, EventArgs e) => Start();
		window.Activated += OnActivated;
		dispatcher.DispatchDelayed(TimeSpan.FromSeconds(10), Start);
	}

	static async Task SignInAsync(string provider)
	{
		var url = ProviderUrl(provider, NativeCallbackUrl, "native");
		Console.WriteLine($"[auth] starting: {url}");
		try
		{
			var result = await WebAuthenticator.Default.AuthenticateAsync(new WebAuthenticatorOptions
			{
				Url = url,
				CallbackUrl = NativeCallbackUrl,
				PrefersEphemeralWebBrowserSession = true,
			});
			Console.WriteLine($"[auth] result: {Describe(result)}");
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[auth] failed: {Describe(ex)}");
		}
	}

	/// <summary><paramref name="provider"/> with the OAuth parameters a sign-in sends (redirect_uri and state).</summary>
	public static Uri ProviderUrl(string provider, Uri callbackUrl, string state)
		=> new($"{provider}{(provider.Contains('?') ? '&' : '?')}redirect_uri={Uri.EscapeDataString(callbackUrl.AbsoluteUri)}&state={Uri.EscapeDataString(state)}");

	/// <summary>The demo identity provider (Resources/Raw/webauth/demo-signin.html), next to the callback page.</summary>
	public static Uri DemoProviderUrl(Uri callbackUrl, string state)
		=> ProviderUrl(new Uri(callbackUrl, "webauth/demo-signin.html").AbsoluteUri, callbackUrl, state);

	/// <summary>One line for a result: its properties, sorted by name.</summary>
	public static string Describe(WebAuthenticatorResult result)
		=> result.Properties.Count == 0
			? "Signed in, with no properties in the callback."
			: string.Join(", ", result.Properties.OrderBy(static p => p.Key, StringComparer.Ordinal).Select(static p => $"{p.Key}={p.Value}"));

	/// <summary>An exception's first line ("Namespace.TypeName: message"), without reflection in the gallery's own code.</summary>
	public static string Describe(Exception ex) => ex.ToString().Split('\n', 2)[0].Trim();
}
