// Adapted from dotnet/maui (src/Essentials/src/WebAuthenticator/WebAuthenticator.macos.cs), MIT License,
// Copyright (c) .NET Foundation and Contributors. .NET MAUI has the file but never builds it (it ships no
// net-macos Essentials), so it is copied here and brought up to date.

using AppKit;
using AuthenticationServices;
using Foundation;
using Microsoft.Maui.Authentication;

namespace Microsoft.Maui.Essentials.MauiGraphics.MacOS;

/// <summary>
/// WebAuthenticator on macOS: <see cref="ASWebAuthenticationSession"/>, the system sign-in sheet iOS uses, attached to
/// the app's key window. The callback is a custom scheme (<c>myapp://</c>): the session catches the redirect itself, so
/// the scheme needn't be registered in Info.plist for it.
/// </summary>
/// <remarks>
/// Changes from .NET MAUI's file: the hosts require macOS 14, so the pre-10.15 fallback (the default browser plus a
/// <c>kAEGetURL</c> Apple-event handler) is gone, and with it the Info.plist URL scheme check that only that fallback
/// needed. MAUI's internal helpers (<c>Platform.GetCurrentWindow</c>, <c>WebUtils</c>) are replaced by the window
/// lookup below and the public <see cref="WebAuthenticatorResult"/> constructor, which also honours
/// <see cref="WebAuthenticatorOptions.ResponseDecoder"/>. A second call cancels the first, as on iOS.
/// </remarks>
sealed class WebAuthenticatorImplementation : IWebAuthenticator
{
	const int CanceledLoginErrorCode = 1;
	const string SessionErrorDomain = "com.apple.AuthenticationServices.WebAuthenticationSession";

	TaskCompletionSource<WebAuthenticatorResult>? _pending;
	ASWebAuthenticationSession? _session;
	ContextProvider? _contextProvider;

	public Task<WebAuthenticatorResult> AuthenticateAsync(WebAuthenticatorOptions webAuthenticatorOptions)
		=> AuthenticateAsync(webAuthenticatorOptions, CancellationToken.None);

	public async Task<WebAuthenticatorResult> AuthenticateAsync(WebAuthenticatorOptions webAuthenticatorOptions, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(webAuthenticatorOptions);
		var url = webAuthenticatorOptions.Url ?? throw new ArgumentException("Url is required.", nameof(webAuthenticatorOptions));
		var callbackUrl = webAuthenticatorOptions.CallbackUrl ?? throw new ArgumentException("CallbackUrl is required.", nameof(webAuthenticatorOptions));
		if (!callbackUrl.IsAbsoluteUri || string.IsNullOrEmpty(callbackUrl.Scheme))
			throw new ArgumentException("CallbackUrl needs a URL scheme (for example, myapp://).", nameof(webAuthenticatorOptions));
		cancellationToken.ThrowIfCancellationRequested();

		// Cancel any previous sign-in that's still pending.
		_pending?.TrySetCanceled();
		_session?.Cancel();

		var pending = new TaskCompletionSource<WebAuthenticatorResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		_pending = pending;
		var decoder = webAuthenticatorOptions.ResponseDecoder;

		void Completed(NSUrl? resultUrl, NSError? error)
		{
			if (error is null && resultUrl?.AbsoluteString is { } absolute && Uri.TryCreate(absolute, UriKind.Absolute, out var uri))
				pending.TrySetResult(new WebAuthenticatorResult(uri, decoder));
			else if (error is null || (error.Domain == SessionErrorDomain && error.Code == CanceledLoginErrorCode))
				pending.TrySetCanceled();
			else
				pending.TrySetException(new NSErrorException(error));
		}

		// AppKit: the session is created, presented and cancelled on the main thread.
		await RunOnMainThreadAsync(() =>
		{
			var session = new ASWebAuthenticationSession(new NSUrl(url.AbsoluteUri), callbackUrl.Scheme, Completed);
			_contextProvider = new ContextProvider(CurrentWindow());
			session.PresentationContextProvider = _contextProvider;
			session.PrefersEphemeralWebBrowserSession = webAuthenticatorOptions.PrefersEphemeralWebBrowserSession;
			_session = session;
			if (!session.Start())
				pending.TrySetException(new InvalidOperationException("The sign-in sheet couldn't be started."));
		});

		using var registration = cancellationToken.Register(() =>
		{
			if (pending.TrySetCanceled())
				MainThreadHelper.BeginInvokeOnMainThread(() => _session?.Cancel());
		});

		try
		{
			return await pending.Task;
		}
		finally
		{
			if (ReferenceEquals(_pending, pending))
			{
				_pending = null;
				var session = _session;
				_session = null;
				_contextProvider = null;
				session?.Dispose();
			}
		}
	}

	// The window the sheet attaches to: the key window, else the main one.
	static NSWindow? CurrentWindow()
	{
		var app = NSApplication.SharedApplication;
		return app.KeyWindow ?? app.MainWindow;
	}

	static Task RunOnMainThreadAsync(Action action)
	{
		if (MainThreadHelper.IsMainThread)
		{
			action();
			return Task.CompletedTask;
		}
		var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		MainThreadHelper.BeginInvokeOnMainThread(() =>
		{
			try
			{
				action();
				done.TrySetResult();
			}
			catch (Exception ex)
			{
				done.TrySetException(ex);
			}
		});
		return done.Task;
	}

	sealed class ContextProvider : NSObject, IASWebAuthenticationPresentationContextProviding
	{
		readonly NSWindow? _window;

		public ContextProvider(NSWindow? window) => _window = window;

		// AppKit asks on the main thread; an app with no window yet gets a fresh one, as Apple's samples do.
		public NSWindow GetPresentationAnchor(ASWebAuthenticationSession session) => _window ?? CurrentWindow() ?? new NSWindow();
	}
}
