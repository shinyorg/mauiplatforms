using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.Maui.Authentication;
using Microsoft.Maui.Essentials.Web.Interop;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Essentials.Web;

/// <summary>How <see cref="WebAuthenticator"/> runs a sign-in in the browser.</summary>
public enum WebAuthenticatorMode
{
	/// <summary>
	/// <see cref="Popup"/>, except in a web app added to an iOS home screen, which opens popups in a separate Safari
	/// context that can't hand the result back; there it's <see cref="Redirect"/>.
	/// </summary>
	Auto,

	/// <summary>
	/// The sign-in runs in a popup window, the browser's version of the native sign-in sheet, and
	/// <c>AuthenticateAsync</c> returns its result. The call has to come from a user gesture (a tap or click), or the
	/// browser blocks the popup.
	/// </summary>
	Popup,

	/// <summary>
	/// The tab itself goes to the identity provider and comes back to the app, which starts again. The task
	/// <c>AuthenticateAsync</c> returns never completes, because the page is gone: read the result on the next start
	/// with <see cref="WebAuthenticatorWeb.TryGetRedirectResult(out WebAuthenticatorResult?)"/>.
	/// </summary>
	Redirect,
}

/// <summary>
/// The browser's WebAuthenticator settings. A browser has no custom URL schemes and no loopback listener, so the
/// identity provider redirects to a page the app's own origin serves: <see cref="CallbackUrl"/>, which
/// Platform.Maui.Web.Essentials ships. Pass it as the <c>CallbackUrl</c> and register it with the identity provider
/// (or put it in the auth server's redirect):
/// <code>
/// var callback = OperatingSystem.IsBrowser() ? WebAuthenticatorWeb.CallbackUrl : new Uri("myapp://");
/// var result = await WebAuthenticator.Default.AuthenticateAsync(new Uri(authUrl), callback);
/// </code>
/// </summary>
public static class WebAuthenticatorWeb
{
	/// <summary>The callback page's file name, served from the site root (next to index.html).</summary>
	public const string CallbackPage = "maui-auth-callback.html";

	const string RedirectResultKey = "maui-web-auth-result";

	/// <summary>
	/// The callback page, resolved against the document's base URI: <c>https://example.com/maui-auth-callback.html</c>,
	/// or <c>https://example.com/myapp/maui-auth-callback.html</c> for a site deployed under <c>/myapp/</c>.
	/// </summary>
	public static Uri CallbackUrl => new(new Uri(BrowserJs.BaseUri), CallbackPage);

	/// <summary>How the sign-in runs. Defaults to <see cref="WebAuthenticatorMode.Auto"/>.</summary>
	public static WebAuthenticatorMode Mode { get; set; } = WebAuthenticatorMode.Auto;

	/// <summary>
	/// How long a popup sign-in may take before <c>AuthenticateAsync</c> gives up with a
	/// <see cref="TaskCanceledException"/>. Defaults to 10 minutes; <see cref="System.Threading.Timeout.InfiniteTimeSpan"/>
	/// leaves only the cancellation token. Browsers stop reporting whether a popup is still open once it reaches most
	/// identity providers, so a user closing the popup isn't noticed: pass a token to let them cancel sooner.
	/// </summary>
	public static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(10);

	/// <summary>The popup's size in CSS pixels. Defaults to 500 by 650.</summary>
	public static Size PopupSize { get; set; } = new(500, 650);

	/// <summary>
	/// After a <see cref="WebAuthenticatorMode.Redirect"/> sign-in, the result the app came back with, once: a second
	/// call returns false. Call it while the app starts (in <c>CreateWindow</c>, or the first page).
	/// </summary>
	public static bool TryGetRedirectResult([NotNullWhen(true)] out WebAuthenticatorResult? result)
		=> TryGetRedirectResult(null, out result);

	/// <summary>
	/// <see cref="TryGetRedirectResult(out WebAuthenticatorResult?)"/>, decoding the callback URL with
	/// <paramref name="responseDecoder"/> (as <see cref="WebAuthenticatorOptions.ResponseDecoder"/> does) when given.
	/// </summary>
	public static bool TryGetRedirectResult(IWebAuthenticatorResponseDecoder? responseDecoder, [NotNullWhen(true)] out WebAuthenticatorResult? result)
	{
		result = null;
		var raw = BrowserJs.SessionGet(RedirectResultKey);
		if (string.IsNullOrEmpty(raw))
			return false;
		BrowserJs.SessionRemove(RedirectResultKey);

		var url = ReadUrl(raw);
		if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
			return false;
		result = new WebAuthenticatorResult(uri, responseDecoder);
		return true;
	}

	// {"url": "...", "callback": "..."}, read without System.Text.Json's reflection-based serializer.
	static string? ReadUrl(string json)
	{
		try
		{
			using var document = JsonDocument.Parse(json);
			return document.RootElement.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String ? url.GetString() : null;
		}
		catch (JsonException)
		{
			return null;
		}
	}
}

/// <summary>
/// The browser blocked the sign-in popup, because <c>AuthenticateAsync</c> wasn't called from a user gesture (or too
/// long after one). Ask the user to tap again, or use <see cref="WebAuthenticatorMode.Redirect"/>. A
/// <see cref="TaskCanceledException"/>, so code that already handles a cancelled sign-in keeps working.
/// </summary>
public sealed class WebAuthenticatorPopupBlockedException : TaskCanceledException
{
	public WebAuthenticatorPopupBlockedException()
		: base("The browser blocked the sign-in popup. Start the sign-in from a tap or click, or use WebAuthenticatorMode.Redirect.")
	{
	}
}
