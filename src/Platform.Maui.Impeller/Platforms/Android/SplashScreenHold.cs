using Android.OS;
using Android.Views;
using View = Android.Views.View;

namespace Microsoft.Maui.Platform.Impeller.Android;

/// <summary>
/// Keeps the splash screen (an activity themed <c>Maui.SplashTheme</c>) up until Impeller has drawn the first frame: the
/// window doesn't draw before then, so Android keeps showing its starting window (the system splash screen on Android
/// 12+, the theme's window background before that) instead of an empty surface. The window's background then becomes
/// the app theme's, so the splash doesn't show again behind the surface when the window resizes.
/// </summary>
sealed class SplashScreenHold : Java.Lang.Object, ViewTreeObserver.IOnPreDrawListener
{
	// A first frame that never comes (no GL, an app stuck starting) doesn't keep the splash up for good.
	const long TimeoutMilliseconds = 5000;

	readonly ImpellerActivity _activity;
	readonly AndroidImpellerWindowHost _host;
	readonly View _decor;
	readonly Handler _handler = new(Looper.MainLooper!);
	bool _released;

	SplashScreenHold(ImpellerActivity activity, AndroidImpellerWindowHost host, View decor)
	{
		_activity = activity;
		_host = host;
		_decor = decor;
	}

	public static void Start(ImpellerActivity activity, AndroidImpellerWindowHost host)
	{
		if (activity.Window?.DecorView is not { } decor)
			return;
		var hold = new SplashScreenHold(activity, host, decor);
		decor.ViewTreeObserver?.AddOnPreDrawListener(hold);
		host.AfterNextFrame(hold.Release);
		host.RequestFrame();
		hold._handler.PostDelayed(hold.Release, TimeoutMilliseconds);
	}

	public bool OnPreDraw() => _released;

	void Release()
	{
		if (_released)
			return;
		_released = true;
		_handler.RemoveCallbacksAndMessages(null);
		_decor.ViewTreeObserver?.RemoveOnPreDrawListener(this);
		_host.UseThemeWindowBackground();
		_decor.Invalidate();
	}
}
