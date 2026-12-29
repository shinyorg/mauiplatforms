using System.Runtime.InteropServices.JavaScript;
using Microsoft.Maui.Authentication;
using Microsoft.Maui.Essentials.Web.Interop;

namespace Microsoft.Maui.Essentials.Web.Authentication;

/// <summary>
/// <see cref="IWebAuthenticator"/> in the browser: the sign-in runs in a popup (or, in
/// <see cref="WebAuthenticatorMode.Redirect"/>, the tab itself) and comes back through
/// <see cref="WebAuthenticatorWeb.CallbackUrl"/>, a page on the app's own origin. See <see cref="WebAuthenticatorWeb"/>.
/// </summary>
/// <remarks>
/// Unlike the loopback implementations on Windows and Linux, the authentication URL is used as given: the callback URL
/// doesn't change from one sign-in to the next, so the app (or its auth server) puts it in <c>redirect_uri</c> itself.
/// <see cref="WebAuthenticatorOptions.PrefersEphemeralWebBrowserSession"/> has no browser equivalent and is ignored.
/// One sign-in at a time: a second call cancels the first, as on iOS.
/// </remarks>
internal sealed class WebWebAuthenticator : IWebAuthenticator
{
	// WebAssembly runs .NET on the browser's one thread, so no locking.
	TaskCompletionSource<WebAuthenticatorResult>? _pending;

	public Task<WebAuthenticatorResult> AuthenticateAsync(WebAuthenticatorOptions webAuthenticatorOptions)
		=> AuthenticateAsync(webAuthenticatorOptions, CancellationToken.None);

	public async Task<WebAuthenticatorResult> AuthenticateAsync(WebAuthenticatorOptions webAuthenticatorOptions, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(webAuthenticatorOptions);
		var url = webAuthenticatorOptions.Url ?? throw new ArgumentException("Url is required.", nameof(webAuthenticatorOptions));
		var callbackUrl = webAuthenticatorOptions.CallbackUrl ?? throw new ArgumentException("CallbackUrl is required.", nameof(webAuthenticatorOptions));
		ValidateCallbackUrl(callbackUrl);
		cancellationToken.ThrowIfCancellationRequested();

		// Loaded when the app was built, so this normally completes at once and the user's tap still counts when the
		// popup opens.
		await EssentialsJs.EnsureLoadedAsync();

		if (UseRedirect())
		{
			EssentialsJs.AuthRedirect(url.AbsoluteUri, callbackUrl.AbsoluteUri);
			// The page is going away; nothing is left to complete this.
			return await new TaskCompletionSource<WebAuthenticatorResult>().Task;
		}

		_pending?.TrySetCanceled();
		var pending = new TaskCompletionSource<WebAuthenticatorResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		_pending = pending;

		Task<string?> popup;
		try
		{
			var size = WebAuthenticatorWeb.PopupSize;
			popup = EssentialsJs.AuthPopup(url.AbsoluteUri, callbackUrl.AbsoluteUri, (int)size.Width, (int)size.Height);
		}
		catch (JSException ex) when (IsPopupBlocked(ex))
		{
			throw new WebAuthenticatorPopupBlockedException();
		}

		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		if (WebAuthenticatorWeb.Timeout != System.Threading.Timeout.InfiniteTimeSpan)
			timeout.CancelAfter(WebAuthenticatorWeb.Timeout);
		using var registration = timeout.Token.Register(static state => ((TaskCompletionSource<WebAuthenticatorResult>)state!).TrySetCanceled(), pending);

		Complete(popup, pending, webAuthenticatorOptions.ResponseDecoder);
		try
		{
			return await pending.Task;
		}
		finally
		{
			if (ReferenceEquals(_pending, pending))
			{
				_pending = null;
				// Cancelled or timed out: close the popup and stop listening. A no-op once the callback has arrived.
				EssentialsJs.AuthCancel();
			}
		}
	}

	static async void Complete(Task<string?> popup, TaskCompletionSource<WebAuthenticatorResult> pending, IWebAuthenticatorResponseDecoder? decoder)
	{
		try
		{
			var url = await popup;
			if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
				pending.TrySetCanceled();
			else
				pending.TrySetResult(new WebAuthenticatorResult(uri, decoder));
		}
		catch (JSException ex) when (IsPopupBlocked(ex))
		{
			pending.TrySetException(new WebAuthenticatorPopupBlockedException());
		}
		catch (Exception ex)
		{
			pending.TrySetException(ex);
		}
	}

	static bool UseRedirect() => WebAuthenticatorWeb.Mode switch
	{
		WebAuthenticatorMode.Redirect => true,
		WebAuthenticatorMode.Popup => false,
		_ => EssentialsJs.AuthPrefersRedirect(),
	};

	static bool IsPopupBlocked(JSException ex) => ex.Message.Contains("popup-blocked", StringComparison.Ordinal);

	/// <summary>A callback the browser can deliver: an http(s) page on the app's own origin.</summary>
	static void ValidateCallbackUrl(Uri callbackUrl)
	{
		if (!callbackUrl.IsAbsoluteUri || (callbackUrl.Scheme != Uri.UriSchemeHttps && callbackUrl.Scheme != Uri.UriSchemeHttp))
			throw new ArgumentException(
				$"The browser can't open '{callbackUrl}': a web app has no custom URL schemes. Use WebAuthenticatorWeb.CallbackUrl ({WebAuthenticatorWeb.CallbackUrl}) on the web.",
				nameof(callbackUrl));

		var appOrigin = new Uri(BrowserJs.BaseUri).GetLeftPart(UriPartial.Authority);
		if (!string.Equals(callbackUrl.GetLeftPart(UriPartial.Authority), appOrigin, StringComparison.OrdinalIgnoreCase))
			throw new ArgumentException(
				$"The callback '{callbackUrl}' isn't on the app's origin ({appOrigin}), so the result could never reach the app. Use WebAuthenticatorWeb.CallbackUrl ({WebAuthenticatorWeb.CallbackUrl}).",
				nameof(callbackUrl));
	}
}
