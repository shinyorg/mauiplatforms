using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Authentication;

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>
/// Web authentication in the default browser with a loopback redirect (RFC 8252, the native-app flow desktop apps
/// use): the callback URL must be <c>http://127.0.0.1[:port]/path</c> (or localhost); a listener on that address takes
/// the browser's redirect and its query becomes the result. The same flow as the Linux hosts' authenticator.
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
		if (!string.Equals(callbackUrl.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) || !callbackUrl.IsLoopback)
			throw new NotSupportedException("The Windows WebAuthenticator needs a loopback HTTP callback URL (for example, http://127.0.0.1/callback).");

		using var listener = CreateLoopbackListener(callbackUrl, out var redirectUri);

		// The caller's path, with the host and port of the address actually bound.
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
			responseUrl = await TryHandleCallbackAsync(client, redirectUri, cancellationToken).ConfigureAwait(false);
		}

		var responseQuery = System.Web.HttpUtility.ParseQueryString(responseUrl.Query);
		var properties = responseQuery.AllKeys
			.OfType<string>()
			.ToDictionary(key => key, key => responseQuery[key] ?? string.Empty);
		return new WebAuthenticatorResult(properties);
	}

	static TcpListener CreateLoopbackListener(Uri callbackUrl, out Uri redirectUri)
	{
		var port = callbackUrl.IsDefaultPort || callbackUrl.Port == 0 ? 0 : callbackUrl.Port;
		var address = IPAddress.TryParse(callbackUrl.DnsSafeHost, out var parsed) ? parsed : IPAddress.Loopback;
		var listener = new TcpListener(address, port);
		listener.Start();
		var endpoint = (IPEndPoint)listener.LocalEndpoint;
		redirectUri = new UriBuilder(callbackUrl)
		{
			Scheme = Uri.UriSchemeHttp,
			Host = endpoint.Address.ToString(),
			Port = endpoint.Port,
			Path = string.IsNullOrEmpty(callbackUrl.AbsolutePath) ? "/" : callbackUrl.AbsolutePath,
			Fragment = string.Empty,
		}.Uri;
		return listener;
	}

	static async Task<Uri?> TryHandleCallbackAsync(TcpClient client, Uri redirectUri, CancellationToken cancellationToken)
	{
		using var stream = client.GetStream();
		using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);

		var requestLine = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
		if (string.IsNullOrWhiteSpace(requestLine))
		{
			await WriteResponseAsync(stream, HttpStatusCode.BadRequest, "Invalid authentication callback.", cancellationToken).ConfigureAwait(false);
			return null;
		}

		var header = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
		while (!string.IsNullOrEmpty(header))
			header = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);

		var parts = requestLine.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length < 2 || !string.Equals(parts[0], "GET", StringComparison.OrdinalIgnoreCase))
		{
			await WriteResponseAsync(stream, HttpStatusCode.MethodNotAllowed, "Only GET callbacks are supported.", cancellationToken).ConfigureAwait(false);
			return null;
		}

		if (!Uri.TryCreate(redirectUri, parts[1], out var responseUri))
		{
			await WriteResponseAsync(stream, HttpStatusCode.BadRequest, "Invalid authentication callback.", cancellationToken).ConfigureAwait(false);
			return null;
		}

		if (!string.Equals(responseUri.AbsolutePath, redirectUri.AbsolutePath, StringComparison.Ordinal))
		{
			await WriteResponseAsync(stream, HttpStatusCode.NotFound, "Waiting for the configured authentication callback.", cancellationToken).ConfigureAwait(false);
			return null;
		}

		await WriteResponseAsync(stream, HttpStatusCode.OK, "Authentication complete", cancellationToken).ConfigureAwait(false);
		return responseUri;
	}

	static async Task WriteResponseAsync(Stream stream, HttpStatusCode status, string message, CancellationToken cancellationToken)
	{
		var body = status == HttpStatusCode.OK
			? "<html><body><h1>Authentication complete</h1><p>You can close this window.</p></body></html>"
			: $"<html><body><h1>{(int)status} {status}</h1><p>{WebUtility.HtmlEncode(message)}</p></body></html>";
		var response = $"HTTP/1.1 {(int)status} {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}";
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
