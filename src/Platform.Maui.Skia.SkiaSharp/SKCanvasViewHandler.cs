using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Handlers;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace Microsoft.Maui.Platform.Skia.SkiaSharpViews;

public static class SkiaSharpSkiaAppHostBuilderExtensions
{
	/// <summary>SkiaSharp's SKCanvasView on the Skia backend. Call after the host's UseMauiAppSkia..., instead of UseSkiaSharp().</summary>
	public static MauiAppBuilder UseSkiaSharpSkia(this MauiAppBuilder builder)
	{
		builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<SKCanvasView>(static _ => new SKCanvasViewHandler()));
		return builder;
	}
}

/// <summary>
/// The node of an SKCanvasView: the app's PaintSurface draws into an offscreen surface at the window's pixel density
/// (or in units, with IgnorePixelScaling), and the result is drawn in the scene. Touch events map pointer input.
/// </summary>
public class SkiaCanvasViewNode : SkiaView
{
	SKSurface? _surface;
	SKImageInfo _info;
	bool _dirty = true;
	SKImage? _image;

	public ISKCanvasView? Owner { get; set; }

	public bool IgnorePixelScaling { get; set; }

	public override bool HandlesPointerNatively => Owner?.EnableTouchEvents == true;

	public void InvalidateSurface()
	{
		_dirty = true;
		Invalidate();
	}

	double PixelScale => IgnorePixelScaling ? 1 : Root?.Host.Scale ?? 1;

	protected override void OnSizeChanged()
	{
		base.OnSizeChanged();
		InvalidateSurface();
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		if (Owner is not { } owner || Width <= 0 || Height <= 0)
			return;
		var scale = PixelScale;
		var width = Math.Max(1, (int)Math.Round(Width * scale));
		var height = Math.Max(1, (int)Math.Round(Height * scale));
		if (_surface is null || _info.Width != width || _info.Height != height)
		{
			_surface?.Dispose();
			_info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
			_surface = SKSurface.Create(_info);
			_dirty = true;
			owner.OnCanvasSizeChanged(new SKSizeI(width, height));
		}
		if (_surface is null)
			return;
		if (_dirty || _image is null)
		{
			_dirty = false;
			_surface.Canvas.Clear(SKColors.Transparent);
			try
			{
				owner.OnPaintSurface(new SKPaintSurfaceEventArgs(_surface, _info));
			}
			catch (Exception ex)
			{
				SkiaDiagnostics.ReportUnhandled("SKCanvasView.PaintSurface", ex);
			}
			_image?.Dispose();
			_image = _surface.Snapshot();
		}
		canvas.DrawImage(_image, new SKRect(0, 0, (float)Width, (float)Height), new SKSamplingOptions(SKFilterMode.Linear), null);
	}

	protected override void OnDetached()
	{
		_image?.Dispose();
		_image = null;
		_surface?.Dispose();
		_surface = null;
		base.OnDetached();
	}

	public bool RaiseTouch(SKTouchAction action, SkiaPointerEventArgs e, long wheel = 0)
	{
		if (Owner is not { EnableTouchEvents: true } owner)
			return false;
		var scale = (float)PixelScale;
		var location = new SKPoint((float)e.Position.X * scale, (float)e.Position.Y * scale);
		var button = e.Buttons.HasFlag(SkiaPointerButtons.Secondary) ? SKMouseButton.Right
			: e.Buttons.HasFlag(SkiaPointerButtons.Middle) ? SKMouseButton.Middle
			: e.Buttons.HasFlag(SkiaPointerButtons.Primary) ? SKMouseButton.Left
			: SKMouseButton.Unknown;
		var device = e.Device switch
		{
			SkiaPointerDevice.Touch => SKTouchDeviceType.Touch,
			SkiaPointerDevice.Pen => SKTouchDeviceType.Pen,
			_ => SKTouchDeviceType.Mouse,
		};
		var inContact = action is SKTouchAction.Pressed or SKTouchAction.Moved && (IsPressed || action == SKTouchAction.Pressed);
		var args = new SKTouchEventArgs(e.PointerId, action, button, device, location, inContact, (int)wheel, inContact ? 0.5f : 0);
		owner.OnTouch(args);
		return args.Handled;
	}

	protected override void OnPointerPressed(SkiaPointerEventArgs e) => e.Handled = RaiseTouch(SKTouchAction.Pressed, e) || Owner?.EnableTouchEvents == true;
	protected override void OnPointerMoved(SkiaPointerEventArgs e) => e.Handled = RaiseTouch(SKTouchAction.Moved, e);
	protected override void OnPointerReleased(SkiaPointerEventArgs e) => e.Handled = RaiseTouch(SKTouchAction.Released, e);
	protected override void OnPointerCanceled(SkiaPointerEventArgs e) => RaiseTouch(SKTouchAction.Cancelled, e);
	protected override void OnPointerEntered(SkiaPointerEventArgs e) => RaiseTouch(SKTouchAction.Entered, e);
	protected override void OnPointerExited(SkiaPointerEventArgs e) => RaiseTouch(SKTouchAction.Exited, e);
	protected override void OnPointerWheel(SkiaPointerEventArgs e) => e.Handled = RaiseTouch(SKTouchAction.WheelChanged, e, (long)-e.WheelDelta.Y);
}

public class SKCanvasViewHandler : SkiaViewHandler<ISKCanvasView, SkiaCanvasViewNode>
{
	public static IPropertyMapper<ISKCanvasView, SKCanvasViewHandler> Mapper =
		new PropertyMapper<ISKCanvasView, SKCanvasViewHandler>(SkiaViewHandler.ViewMapper)
		{
			[nameof(ISKCanvasView.IgnorePixelScaling)] = (h, v) => { h.PlatformView.IgnorePixelScaling = v.IgnorePixelScaling; h.PlatformView.InvalidateSurface(); },
			[nameof(ISKCanvasView.EnableTouchEvents)] = (h, v) => h.PlatformView.HandlesInput = v.EnableTouchEvents,
		};

	public static CommandMapper<ISKCanvasView, SKCanvasViewHandler> CommandMapper = new(SkiaViewHandler.ViewCommandMapper)
	{
		[nameof(ISKCanvasView.InvalidateSurface)] = (h, _, _) => h.PlatformView.InvalidateSurface(),
	};

	public SKCanvasViewHandler() : base(Mapper, CommandMapper)
	{
	}

	protected override SkiaCanvasViewNode CreatePlatformView() => new();

	protected override void ConnectHandler(SkiaCanvasViewNode platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Owner = VirtualView;
	}

	protected override void DisconnectHandler(SkiaCanvasViewNode platformView)
	{
		platformView.Owner = null;
		base.DisconnectHandler(platformView);
	}

	protected override Size MeasureNative(double widthConstraint, double heightConstraint) => Size.Zero;
}
