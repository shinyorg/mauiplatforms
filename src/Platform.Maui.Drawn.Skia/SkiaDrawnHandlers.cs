using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Handlers;

namespace Microsoft.Maui.Platform.Drawn.Skia;

/// <summary>
/// Hosts a <see cref="DrawnRenderer"/> in the Skia tree: every <see cref="DrawnView"/> and every view type registered
/// with <c>AddDrawnRenderer</c>. The backend's view mapper still applies the view's common properties to the node.
/// </summary>
public sealed class SkiaDrawnHandler : SkiaViewHandler<IView, SkiaDrawnNode>, IDrawnAdapterHandler, ISkiaDrawnOwner
{
	DrawnRenderer? _renderer;

	public SkiaDrawnHandler() : base(SkiaViewHandler.ViewMapper)
	{
	}

	protected override SkiaDrawnNode CreatePlatformView() => new(this);

	protected override void ConnectHandler(SkiaDrawnNode platformView)
	{
		base.ConnectHandler(platformView);
		_renderer = DrawnRegistry.CreateRenderer(VirtualView);
		platformView.Renderer = _renderer;
		_renderer.Attach(VirtualView, platformView);
		platformView.SyncState();
		platformView.SyncContent();
	}

	protected override void DisconnectHandler(SkiaDrawnNode platformView)
	{
		if (_renderer is { } renderer)
		{
			var content = renderer.Content;
			renderer.Detach();
			renderer.DetachContent();
			platformView.Renderer = null;
			platformView.SyncContent();
			content?.Handler?.DisconnectHandler();
		}
		_renderer = null;
		base.DisconnectHandler(platformView);
	}

	public override void UpdateValue(string property)
	{
		base.UpdateValue(property);
		_renderer?.InvokePropertyChanged(property);
	}

	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
	{
		if (_renderer is null)
			return Size.Zero;
		try
		{
			return _renderer.Measure(widthConstraint, heightConstraint);
		}
		catch (Exception ex)
		{
			DrawnDiagnostics.Report($"{VirtualView}.Measure", ex);
			return Size.Zero;
		}
	}

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		try
		{
			_renderer?.Arrange(new Rect(Point.Zero, frame.Size));
		}
		catch (Exception ex)
		{
			DrawnDiagnostics.Report($"{VirtualView}.Arrange", ex);
		}
	}

	void ISkiaDrawnOwner.InvalidateDrawnMeasure()
	{
		InvalidateNativeMeasure();
		(VirtualView as IView)?.InvalidateMeasure();
	}

	SkiaView ISkiaDrawnOwner.ToContentNode(IView content) => ToPlatform(content);
}

/// <summary>The backend's content view handler with a <see cref="DrawnDecorator"/> drawing around the view.</summary>
public sealed class SkiaDrawnContentViewHandler : ContentViewHandler, IDrawnAdapterHandler
{
	DrawnDecorator? _decorator;

	public SkiaDrawnContentViewHandler() : base(Mapper)
	{
	}

	protected override SkiaBorderView CreatePlatformView() => new SkiaDrawnBorderNode(this);

	protected override void ConnectHandler(SkiaBorderView platformView)
	{
		base.ConnectHandler(platformView);
		var node = (SkiaDrawnBorderNode)platformView;
		_decorator = DrawnRegistry.CreateDecorator(VirtualView);
		node.Decorator = _decorator;
		_decorator.Attach(VirtualView, node);
	}

	// The node comes as the argument: PlatformView throws once the handler has let go of it.
	protected override void DisconnectHandler(SkiaBorderView platformView)
	{
		_decorator?.Detach();
		if (platformView is SkiaDrawnBorderNode node)
			node.Decorator = null;
		_decorator = null;
		base.DisconnectHandler(platformView);
	}

	public override void UpdateValue(string property)
	{
		base.UpdateValue(property);
		_decorator?.InvokePropertyChanged(property);
	}

	internal void InvalidateDrawnMeasure()
	{
		InvalidateNativeMeasure();
		(VirtualView as IView)?.InvalidateMeasure();
	}
}

static class SkiaDrawnConvert
{
	public static DrawnPointerEventArgs Pointer(SkiaPointerEventArgs e)
		=> new(e.PointerId, e.Position, Device(e.Device), (DrawnPointerButtons)(int)e.Buttons, (DrawnKeyModifiers)(int)e.Modifiers)
		{
			ClickCount = e.ClickCount,
			WheelDelta = new Point(e.WheelDelta.X, e.WheelDelta.Y),
			WheelPrecise = e.WheelPrecise,
		};

	static DrawnPointerDevice Device(SkiaPointerDevice device) => device switch
	{
		SkiaPointerDevice.Touch => DrawnPointerDevice.Touch,
		SkiaPointerDevice.Pen => DrawnPointerDevice.Pen,
		_ => DrawnPointerDevice.Mouse,
	};

	public static DrawnKeyEventArgs Key(SkiaKeyEventArgs e)
		=> new(e.Key, (DrawnKeyModifiers)(int)e.Modifiers, e.IsRepeat) { Code = e.Code };

	public static SkiaCursor Cursor(DrawnCursor cursor) => cursor switch
	{
		DrawnCursor.Arrow => SkiaCursor.Arrow,
		DrawnCursor.Hand => SkiaCursor.Hand,
		DrawnCursor.IBeam => SkiaCursor.IBeam,
		DrawnCursor.Move => SkiaCursor.Move,
		DrawnCursor.ResizeHorizontal => SkiaCursor.ResizeHorizontal,
		DrawnCursor.ResizeVertical => SkiaCursor.ResizeVertical,
		DrawnCursor.NotAllowed => SkiaCursor.NotAllowed,
		_ => SkiaCursor.Default,
	};

	public static SkiaSemanticRole Role(DrawnSemanticRole role) => role switch
	{
		DrawnSemanticRole.Text => SkiaSemanticRole.Text,
		DrawnSemanticRole.Button => SkiaSemanticRole.Button,
		DrawnSemanticRole.TextField => SkiaSemanticRole.TextField,
		DrawnSemanticRole.CheckBox => SkiaSemanticRole.CheckBox,
		DrawnSemanticRole.Switch => SkiaSemanticRole.Switch,
		DrawnSemanticRole.Slider => SkiaSemanticRole.Slider,
		DrawnSemanticRole.ProgressBar => SkiaSemanticRole.ProgressBar,
		DrawnSemanticRole.Image => SkiaSemanticRole.Image,
		DrawnSemanticRole.Header => SkiaSemanticRole.Header,
		DrawnSemanticRole.Link => SkiaSemanticRole.Link,
		DrawnSemanticRole.List => SkiaSemanticRole.List,
		DrawnSemanticRole.ListItem => SkiaSemanticRole.ListItem,
		DrawnSemanticRole.Tab => SkiaSemanticRole.Tab,
		DrawnSemanticRole.RadioButton => SkiaSemanticRole.RadioButton,
		DrawnSemanticRole.Group => SkiaSemanticRole.Group,
		DrawnSemanticRole.Grid => SkiaSemanticRole.Grid,
		DrawnSemanticRole.Cell => SkiaSemanticRole.Cell,
		DrawnSemanticRole.Stepper => SkiaSemanticRole.Stepper,
		DrawnSemanticRole.ComboBox => SkiaSemanticRole.ComboBox,
		_ => SkiaSemanticRole.None,
	};
}
