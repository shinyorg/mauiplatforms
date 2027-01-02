using AVFoundation;
using AVKit;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Platform.Skia.Media;
using ObjCRuntime;
using SkiaSharp;
#if __IOS__ || __TVOS__
using PlatformView = UIKit.UIView;
#else
using AppKit;
using PlatformView = AppKit.NSView;
#endif

namespace Microsoft.Maui.Platform.Skia.Apple.Media;

/// <summary>
/// Calls back once per refresh of the display a view is on (a <see cref="CADisplayLink"/>: from the view on macOS 14+,
/// so it follows the window to another screen and its refresh rate; the main screen's on iOS). Before any view is
/// known, macOS uses the key window's view, else the main screen.
/// </summary>
internal sealed class AppleDisplayLink : NSObject
{
	static readonly Selector TickSelector = new("tick:");
	readonly Action _tick;
	CADisplayLink? _link;
	PlatformView? _view;

	public AppleDisplayLink(Action tick) => _tick = tick;

	public bool IsRunning => _link is not null;

	/// <summary>Starts ticking (or moves to <paramref name="view"/>'s display when it differs from the current one).</summary>
	public void Start(PlatformView? view)
	{
		view ??= _view;
		if (_link is not null && ReferenceEquals(view, _view))
			return;
		Stop();
		_view = view;
		_link = Create(view);
		_link.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
	}

	CADisplayLink Create(PlatformView? view)
	{
#if __IOS__ || __TVOS__
		return CADisplayLink.Create(this, TickSelector);
#else
		var target = view ?? NSApplication.SharedApplication.KeyWindow?.ContentView ?? NSApplication.SharedApplication.MainWindow?.ContentView;
		return target is not null
			? target.GetDisplayLink(this, TickSelector)
			: (NSScreen.MainScreen ?? NSScreen.Screens[0]).GetDisplayLink(this, TickSelector);
#endif
	}

	/// <summary>Follows <paramref name="view"/> from now on (restarting the link there if it is running).</summary>
	public void Follow(PlatformView view)
	{
		if (ReferenceEquals(view, _view))
			return;
		if (_link is null)
		{
			_view = view;
			return;
		}
		Start(view);
	}

	public void Stop()
	{
		_link?.Invalidate();
		_link?.Dispose();
		_link = null;
	}

	[Export("tick:")]
	void Tick(CADisplayLink link) => _tick();

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			Stop();
			_view = null;
		}
		base.Dispose(disposing);
	}
}

/// <summary>
/// Picture-in-picture for an <see cref="AVPlayer"/> whose picture is drawn in the scene. AVKit needs a layer in a
/// window: an <see cref="AVPlayerLayer"/> on the same player, added to the host's Metal view (the view the player was
/// last drawn in) under the scene's own pixels: transparent and one point big, so nothing of it shows, while the
/// in-scene texture keeps coming from the item's video output (the layer and the output share the one decoder).
/// </summary>
internal sealed class ApplePictureInPicture : AVPictureInPictureControllerDelegate
{
	readonly AVPlayer _player;
	readonly Action<bool> _changed;
	AVPlayerLayer? _layer;
	AVPictureInPictureController? _controller;
	IDisposable? _possibleObserver;
	TaskCompletionSource<bool>? _possible;
	TaskCompletionSource<bool>? _starting;
	PlatformView? _view;
	bool _disposed;

	public ApplePictureInPicture(AVPlayer player, Action<bool> changed)
	{
		_player = player;
		_changed = changed;
	}

	/// <summary>Whether this device and OS can show picture-in-picture at all.</summary>
	public static bool IsSupported => AVPictureInPictureController.IsPictureInPictureSupported;

	public bool IsActive => _controller?.PictureInPictureActive == true;

	/// <summary>Puts the player layer in <paramref name="view"/> (the view the video is drawn in).</summary>
	public void Attach(PlatformView view)
	{
		if (_disposed || ReferenceEquals(view, _view) || IsActive || view.Layer is not { } host)
			return;
		_view = view;
		var layer = _layer ??= CreateLayer();
		layer.RemoveFromSuperLayer();
		host.AddSublayer(layer);
		if (_controller is not null)
			return;
		var controller = new AVPictureInPictureController(layer) { Delegate = this };
		_possibleObserver = controller.AddObserver("pictureInPicturePossible", NSKeyValueObservingOptions.New, _ => OnPossibleChanged());
		_controller = controller;
	}

	AVPlayerLayer CreateLayer()
	{
		var layer = AVPlayerLayer.FromPlayer(_player);
		layer.Frame = new CGRect(0, 0, 1, 1);
		// AVKit treats a hidden or fully transparent layer as not visible and won't start; a barely visible one-point
		// layer counts, and the scene's next frame draws over its corner anyway.
		layer.Opacity = 0.01f;
		layer.VideoGravity = AVLayerVideoGravity.ResizeAspect;
		return layer;
	}

	void OnPossibleChanged()
	{
		if (_controller?.PictureInPicturePossible == true)
			_possible?.TrySetResult(true);
	}

	public async Task<bool> EnterAsync()
	{
		if (_disposed || _controller is not { } controller)
			return false;
		if (controller.PictureInPictureActive)
			return true;
		// Possible only once the layer has the item ready for display: wait a moment for it after opening.
		if (!controller.PictureInPicturePossible && !await WaitAsync(_possible = NewSource(), TimeSpan.FromSeconds(3)))
		{
			Console.WriteLine("[maui-skia] picture-in-picture is not possible now.");
			return false;
		}
		var starting = _starting = NewSource();
		controller.StartPictureInPicture();
		return await WaitAsync(starting, TimeSpan.FromSeconds(5));
	}

	static TaskCompletionSource<bool> NewSource() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	static async Task<bool> WaitAsync(TaskCompletionSource<bool> source, TimeSpan timeout)
	{
		var finished = await Task.WhenAny(source.Task, Task.Delay(timeout));
		return finished == source.Task && source.Task.Result;
	}

	public Task ExitAsync()
	{
		if (_controller is { PictureInPictureActive: true } controller)
			controller.StopPictureInPicture();
		return Task.CompletedTask;
	}

	// ---- AVPictureInPictureControllerDelegate (main thread) ------------------------

	public override void DidStartPictureInPicture(AVPictureInPictureController pictureInPictureController)
	{
		_starting?.TrySetResult(true);
		_changed(true);
	}

	public override void FailedToStartPictureInPicture(AVPictureInPictureController pictureInPictureController, NSError error)
	{
		Console.WriteLine($"[maui-skia] picture-in-picture failed to start: {error.LocalizedDescription}");
		_starting?.TrySetResult(false);
	}

	public override void DidStopPictureInPicture(AVPictureInPictureController pictureInPictureController) => _changed(false);

	/// <summary>The user asked to return from the floating window: bring the app's window back first.</summary>
	public override void RestoreUserInterfaceForPictureInPicture(AVPictureInPictureController pictureInPictureController, Action<bool> completionHandler)
	{
#if !__IOS__ && !__TVOS__
		if (_view?.Window is { } window)
		{
			NSApplication.SharedApplication.Activate();
			window.MakeKeyAndOrderFront(null);
		}
#endif
		completionHandler(true);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && !_disposed)
		{
			_disposed = true;
			if (_controller is { } controller)
			{
				if (controller.PictureInPictureActive)
					controller.StopPictureInPicture();
				controller.Delegate = null;
			}
			_possibleObserver?.Dispose();
			_possibleObserver = null;
			_controller?.Dispose();
			_controller = null;
			_layer?.RemoveFromSuperLayer();
			_layer?.Dispose();
			_layer = null;
			_view = null;
			_possible?.TrySetResult(false);
			_starting?.TrySetResult(false);
		}
		base.Dispose(disposing);
	}
}

/// <summary>
/// The player's frames as nodes see them: the same source, noting which host view draws it (so the player can pace
/// frames with that view's display and put its picture-in-picture layer in that window).
/// </summary>
internal sealed class AppleDrawnVideoSource(AppleVideoSource inner, Action<AppleMetalFrame> drawn) : ISkiaVideoFrameSource
{
	public event EventHandler? FrameAvailable
	{
		add => inner.FrameAvailable += value;
		remove => inner.FrameAvailable -= value;
	}

	public event EventHandler? ReadableChanged
	{
		add => inner.ReadableChanged += value;
		remove => inner.ReadableChanged -= value;
	}

	public SKSizeI FrameSize => inner.FrameSize;

	public int Rotation => inner.Rotation;

	public bool IsMirrored => inner.IsMirrored;

	public bool IsReadable => inner.IsReadable;

	public SKImage? AcquireFrame(ISkiaGpuFrame? gpu, SKSizeI targetPixels)
	{
		if (gpu is AppleMetalFrame metal)
			drawn(metal);
		return inner.AcquireFrame(gpu, targetPixels);
	}

	public ISkiaNativeView? CreateOverlay() => inner.CreateOverlay();
}
