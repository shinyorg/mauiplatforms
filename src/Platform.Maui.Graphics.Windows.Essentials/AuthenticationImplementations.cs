using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Authentication;

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>
/// Web authentication in the default browser with a loopback redirect (RFC 8252, the native-app flow desktop apps
/// use). A listener on 127.0.0.1 takes the browser's redirect, and its query (or fragment, which a small page sends
/// back) becomes the result. The callback is <c>http://127.0.0.1[:port]/path</c>, or a custom scheme such as
/// <c>myapp://callback</c>, which the loopback address stands in for (see <see cref="CreateLoopbackListener"/>), so the
/// mobile heads' callback works here unchanged. Either way <c>redirect_uri</c> in the sign-in URL is set to the address
/// actually bound.
/// </summary>
sealed class WebAuthenticatorImplementation : IWebAuthenticator
{
	public Task<WebAuthenticatorResult> AuthenticateAsync(WebAuthenticatorOptions webAuthenticatorOptions)
		=> AuthenticateAsync(webAuthenticatorOptions, CancellationToken.None);

	public async Task<WebAuthenticatorResult> AuthenticateAsync(WebAuthenticatorOptions webAuthenticatorOptions, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(webAuthenticatorOptions);
		var callbackUrl = webAuthenticatorOptions.CallbackUrl ?? throw new ArgumentException("CallbackUrl is required.", nameof(webAuthenticatorOptions));
		var authUrl = webAuthenticatorOptions.Url ?? throw new ArgumentException("Url is required.", nameof(webAuthenticatorOptions));
		if (!callbackUrl.IsAbsoluteUri)
			throw new ArgumentException("CallbackUrl must be an absolute URL.", nameof(webAuthenticatorOptions));

		using var listener = CreateLoopbackListener(callbackUrl, out var redirectUri);

		// The provider sends the browser back to the address actually bound.
		var authUri = new UriBuilder(authUrl);
		var query = System.Web.HttpUtility.ParseQueryString(authUri.Query);
		query["redirect_uri"] = redirectUri.ToString();
		authUri.Query = query.ToString();

		cancellationToken.ThrowIfCancellationRequested();
		if (!EssentialsInterop.ShellOpen(authUri.Uri.AbsoluteUri))
			throw new InvalidOperationException("The default browser couldn't be opened.");

		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(TimeSpan.FromMinutes(5));

		// Requests that aren't the callback (a favicon, a stray probe) are answered and the wait goes on.
		Uri? responseUrl = null;
		while (responseUrl is null)
		{
			using var client = await listener.AcceptTcpClientAsync(timeout.Token).ConfigureAwait(false);
			responseUrl = await TryHandleCallbackAsync(client, redirectUri, timeout.Token).ConfigureAwait(false);
		}

		return new WebAuthenticatorResult(responseUrl, webAuthenticatorOptions.ResponseDecoder);
	}

	/// <summary>
	/// A listener on the loopback address. A loopback HTTP callback (<c>http://127.0.0.1:port/path</c>, or localhost) is
	/// used as given, port 0 or none meaning any free port. Any other callback (<c>myapp://callback</c>, the URL the
	/// mobile heads use) can't reach a desktop app that hasn't registered the scheme, so the loopback address stands in
	/// for it, with its host and path as the path (<c>http://127.0.0.1:port/callback</c>): providers accept any port on
	/// a loopback redirect for native apps (RFC 8252 7.3).
	/// </summary>
	static TcpListener CreateLoopbackListener(Uri callbackUrl, out Uri redirectUri)
	{
		var isLoopbackHttp = string.Equals(callbackUrl.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && callbackUrl.IsLoopback;
		var port = !isLoopbackHttp || callbackUrl.IsDefaultPort || callbackUrl.Port == 0 ? 0 : callbackUrl.Port;
		var address = isLoopbackHttp && IPAddress.TryParse(callbackUrl.DnsSafeHost, out var parsed) ? parsed : IPAddress.Loopback;
		var path = isLoopbackHttp ? callbackUrl.AbsolutePath : "/" + (callbackUrl.Host + callbackUrl.AbsolutePath).Trim('/');
		var listener = new TcpListener(address, port);
		listener.Start();
		var endpoint = (IPEndPoint)listener.LocalEndpoint;
		redirectUri = new UriBuilder(Uri.UriSchemeHttp, endpoint.Address.ToString(), endpoint.Port, string.IsNullOrEmpty(path) ? "/" : path).Uri;
		return listener;
	}

	// The marker the forwarding page adds, so the second request is known to carry the fragment.
	const string FragmentMarker = "maui-fragment";

	// A callback with nothing in its query may carry its result in the fragment (the implicit flow's #access_token=...),
	// which browsers never send to the server: this page sends it back as the query.
	const string ForwardFragmentPage = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Signing in</title></head><body><p>Signing in…</p>"
		+ "<script>location.replace(location.pathname + '?" + FragmentMarker + "=1' + (location.hash.length > 1 ? '&' + location.hash.substring(1) : ''))</script>"
		+ "</body></html>";

	static async Task<Uri?> TryHandleCallbackAsync(TcpClient client, Uri redirectUri, CancellationToken cancellationToken)
	{
		using var stream = client.GetStream();
		using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);

		var requestLine = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
		if (string.IsNullOrWhiteSpace(requestLine))
		{
			await WriteResponseAsync(stream, HttpStatusCode.BadRequest, Message("Invalid authentication callback."), cancellationToken).ConfigureAwait(false);
			return null;
		}

		var header = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
		while (!string.IsNullOrEmpty(header))
			header = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);

		var parts = requestLine.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length < 2 || !string.Equals(parts[0], "GET", StringComparison.OrdinalIgnoreCase))
		{
			await WriteResponseAsync(stream, HttpStatusCode.MethodNotAllowed, Message("Only GET callbacks are supported."), cancellationToken).ConfigureAwait(false);
			return null;
		}

		if (!Uri.TryCreate(redirectUri, parts[1], out var responseUri))
		{
			await WriteResponseAsync(stream, HttpStatusCode.BadRequest, Message("Invalid authentication callback."), cancellationToken).ConfigureAwait(false);
			return null;
		}

		if (!string.Equals(responseUri.AbsolutePath, redirectUri.AbsolutePath, StringComparison.Ordinal))
		{
			await WriteResponseAsync(stream, HttpStatusCode.NotFound, Message("Waiting for the configured authentication callback."), cancellationToken).ConfigureAwait(false);
			return null;
		}

		if (responseUri.Query.Length <= 1)
		{
			await WriteResponseAsync(stream, HttpStatusCode.OK, ForwardFragmentPage, cancellationToken).ConfigureAwait(false);
			return null;
		}

		await WriteResponseAsync(stream, HttpStatusCode.OK, CompletePage, cancellationToken).ConfigureAwait(false);
		var query = System.Web.HttpUtility.ParseQueryString(responseUri.Query);
		query.Remove(FragmentMarker);
		return new UriBuilder(responseUri) { Query = query.ToString() }.Uri;
	}

	const string CompletePage = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Signed in</title></head><body>"
		+ "<h1>Authentication complete</h1><p>You can close this window.</p>"
		+ "<script>history.replaceState(null, '', location.pathname)</script></body></html>";

	static string Message(string text) => $"<!DOCTYPE html><html><body><p>{WebUtility.HtmlEncode(text)}</p></body></html>";

	static async Task WriteResponseAsync(Stream stream, HttpStatusCode status, string body, CancellationToken cancellationToken)
	{
		var response = $"HTTP/1.1 {(int)status} {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n{body}";
		await stream.WriteAsync(Encoding.UTF8.GetBytes(response), cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}
}

/// <summary>
/// Passkeys would need Windows' WebAuthn API (webauthn.dll), which this host doesn't call yet: not supported, and
/// both operations throw <see cref="FeatureNotSupportedException"/>, as .NET MAUI does where passkeys are unavailable.
/// </summary>
sealed class PasskeysImplementation : IPasskeys
{
	public bool IsSupported => false;

	public Task<PasskeyCreationResponse> CreateAsync(PasskeyCreationOptions options, CancellationToken cancellationToken = default)
		=> Task.FromException<PasskeyCreationResponse>(new FeatureNotSupportedException("Passkeys aren't available on this Windows host."));

	public Task<PasskeyAssertionResponse> AssertAsync(PasskeyRequestOptions options, CancellationToken cancellationToken = default)
		=> Task.FromException<PasskeyAssertionResponse>(new FeatureNotSupportedException("Passkeys aren't available on this Windows host."));
}

/// <summary>Sign in with Apple is Apple's platforms only: it throws <see cref="FeatureNotSupportedException"/>, as on .NET MAUI's Windows.</summary>
sealed class AppleSignInAuthenticatorImplementation : IAppleSignInAuthenticator
{
	public Task<WebAuthenticatorResult> AuthenticateAsync(AppleSignInAuthenticator.Options? options = null)
		=> Task.FromException<WebAuthenticatorResult>(new FeatureNotSupportedException("Sign in with Apple is only available on Apple's platforms."));
}
