namespace Bench;

/// <summary>
/// The platform's display clock, on the UI thread: Choreographer on Android, CADisplayLink on iOS and Mac Catalyst, the
/// screen's display link on macOS, requestAnimationFrame in a browser. A frame that the UI thread is too busy for comes
/// late, so the intervals between callbacks are the frame times the user sees.
/// </summary>
public static partial class FrameClock
{
	/// <summary>Waits for <paramref name="count"/> frame intervals (ms), calling <paramref name="onFrame"/> in each frame.</summary>
	public static Task<List<double>> CollectAsync(int count, Action? onFrame)
	{
		var done = new TaskCompletionSource<List<double>>();
		var intervals = new List<double>(count);
		var last = double.NaN;
		Func<double, bool> tick = now =>
		{
			if (!double.IsNaN(last))
				intervals.Add(now - last);
			last = now;
			if (intervals.Count >= count)
			{
				done.TrySetResult(intervals);
				return false;
			}
			onFrame?.Invoke();
			return true;
		};
		Start(tick);
		// No frame at all for 2 s: the display is asleep (or the window can't draw), so the clock never ticks. Give up
		// with nothing rather than wait for ever.
		_ = Task.Delay(2000).ContinueWith(_ =>
		{
			if (double.IsNaN(last))
				done.TrySetResult([]);
		}, TaskScheduler.Default);
		return done.Task;
	}

#if ANDROID
	static void Start(Func<double, bool> tick) => Android.Views.Choreographer.Instance!.PostFrameCallback(new Callback(tick));

	sealed class Callback(Func<double, bool> tick) : Java.Lang.Object, Android.Views.Choreographer.IFrameCallback
	{
		public void DoFrame(long frameTimeNanos)
		{
			// The time the callback runs, not the vsync time: a late callback is a late frame.
			if (tick(BenchTrace.SinceProcessStart()))
				Android.Views.Choreographer.Instance!.PostFrameCallback(this);
		}
	}
#elif IOS || MACCATALYST || TVOS
	static void Start(Func<double, bool> tick)
	{
		CoreAnimation.CADisplayLink? link = null;
		link = CoreAnimation.CADisplayLink.Create(() =>
		{
			if (!tick(BenchTrace.SinceProcessStart()))
				link!.Invalidate();
		});
		link.AddToRunLoop(Foundation.NSRunLoop.Main, Foundation.NSRunLoopMode.Common);
	}
#elif MACOS
	static void Start(Func<double, bool> tick)
	{
		var target = new MacTarget(tick);
		var link = AppKit.NSScreen.MainScreen.GetDisplayLink(target, new ObjCRuntime.Selector("tick:"));
		target.Link = link;
		link.AddToRunLoop(Foundation.NSRunLoop.Main, Foundation.NSRunLoopMode.Common);
	}

	sealed class MacTarget(Func<double, bool> tick) : Foundation.NSObject
	{
		public CoreAnimation.CADisplayLink? Link { get; set; }

		[Foundation.Export("tick:")]
		public void Tick(CoreAnimation.CADisplayLink link)
		{
			if (!tick(BenchTrace.SinceProcessStart()))
				link.Invalidate();
		}
	}
#elif BROWSER
	static void Start(Func<double, bool> tick)
	{
		void Frame(double now)
		{
			if (tick(now))
				RequestAnimationFrame(Frame);
		}
		RequestAnimationFrame(Frame);
	}

	[System.Runtime.InteropServices.JavaScript.JSImport("globalThis.requestAnimationFrame")]
	private static partial void RequestAnimationFrame([System.Runtime.InteropServices.JavaScript.JSMarshalAs<System.Runtime.InteropServices.JavaScript.JSType.Function<System.Runtime.InteropServices.JavaScript.JSType.Number>>] Action<double> callback);
#else
	static void Start(Func<double, bool> tick)
	{
		var dispatcher = Microsoft.Maui.Controls.Application.Current!.Dispatcher;
		void Frame()
		{
			if (tick(BenchTrace.SinceProcessStart()))
				dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(16), Frame);
		}
		dispatcher.Dispatch(Frame);
	}
#endif
}
