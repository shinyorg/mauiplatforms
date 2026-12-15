using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.MauiGraphics;
using Microsoft.Maui.Platform.MauiGraphics.Controls;
using Microsoft.Maui.Platform.MauiGraphics.Handlers;

namespace Microsoft.Maui.Platform.Drawn.Graphics;

/// <summary>
/// Hosts a <see cref="DrawnRenderer"/> in the Skia tree: every <see cref="DrawnView"/> and every view type registered
/// with <c>AddDrawnRenderer</c>. The backend's view mapper still applies the view's common properties to the node.
/// </summary>
public sealed class MgDrawnHandler : MgViewHandler<IView, MgDrawnNode>, IDrawnAdapterHandler, IMgDrawnOwner
{
	DrawnRenderer? _renderer;

	public MgDrawnHandler() : base(MgViewHandler.ViewMapper)
	{
	}

	protected override MgDrawnNode CreatePlatformView() => new(this);

	protected override void ConnectHandler(MgDrawnNode platformView)
	{
		base.ConnectHandler(platformView);
		_renderer = DrawnRegistry.CreateRenderer(VirtualView);
		platformView.Renderer = _renderer;
		_renderer.Attach(VirtualView, platformView);
		platformView.SyncState();
		platformView.SyncContent();
	}

	protected override void DisconnectHandler(MgDrawnNode platformView)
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

	void IMgDrawnOwner.InvalidateDrawnMeasure()
	{
		InvalidateNativeMeasure();
		(VirtualView as IView)?.InvalidateMeasure();
	}

	MgView IMgDrawnOwner.ToContentNode(IView content) => ToPlatform(content);
}

/// <summary>The backend's content view handler with a <see cref="DrawnDecorator"/> drawing around the view.</summary>
public sealed class MgDrawnContentViewHandler : ContentViewHandler, IDrawnAdapterHandler
{
	DrawnDecorator? _decorator;

	public MgDrawnContentViewHandler() : base(Mapper)
	{
	}

	protected override MgBorderView CreatePlatformView() => new MgDrawnBorderNode(this);

	protected override void ConnectHandler(MgBorderView platformView)
	{
		base.ConnectHandler(platformView);
		var node = (MgDrawnBorderNode)platformView;
		_decorator = DrawnRegistry.CreateDecorator(VirtualView);
		node.Decorator = _decorator;
		_decorator.Attach(VirtualView, node);
	}

	// The node comes as the argument: PlatformView throws once the handler has let go of it.
	protected override void DisconnectHandler(MgBorderView platformView)
	{
		_decorator?.Detach();
		if (platformView is MgDrawnBorderNode node)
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

static class MgDrawnConvert
{
	public static DrawnPointerEventArgs Pointer(MgPointerEventArgs e)
		=> new(e.PointerId, e.Position, Device(e.Device), (DrawnPointerButtons)(int)e.Buttons, (DrawnKeyModifiers)(int)e.Modifiers)
		{
			ClickCount = e.ClickCount,
			WheelDelta = new Point(e.WheelDelta.X, e.WheelDelta.Y),
			WheelPrecise = e.WheelPrecise,
		};

	static DrawnPointerDevice Device(MgPointerDevice device) => device switch
	{
		MgPointerDevice.Touch => DrawnPointerDevice.Touch,
		MgPointerDevice.Pen => DrawnPointerDevice.Pen,
		_ => DrawnPointerDevice.Mouse,
	};

	public static DrawnKeyEventArgs Key(MgKeyEventArgs e)
		=> new(e.Key, (DrawnKeyModifiers)(int)e.Modifiers, e.IsRepeat) { Code = e.Code };

	public static MgCursor Cursor(DrawnCursor cursor) => cursor switch
	{
		DrawnCursor.Arrow => MgCursor.Arrow,
		DrawnCursor.Hand => MgCursor.Hand,
		DrawnCursor.IBeam => MgCursor.IBeam,
		DrawnCursor.Move => MgCursor.Move,
		DrawnCursor.ResizeHorizontal => MgCursor.ResizeHorizontal,
		DrawnCursor.ResizeVertical => MgCursor.ResizeVertical,
		DrawnCursor.NotAllowed => MgCursor.NotAllowed,
		_ => MgCursor.Default,
	};

	public static MgSemanticRole Role(DrawnSemanticRole role) => role switch
	{
		DrawnSemanticRole.Text => MgSemanticRole.Text,
		DrawnSemanticRole.Button => MgSemanticRole.Button,
		DrawnSemanticRole.TextField => MgSemanticRole.TextField,
		DrawnSemanticRole.CheckBox => MgSemanticRole.CheckBox,
		DrawnSemanticRole.Switch => MgSemanticRole.Switch,
		DrawnSemanticRole.Slider => MgSemanticRole.Slider,
		DrawnSemanticRole.ProgressBar => MgSemanticRole.ProgressBar,
		DrawnSemanticRole.Image => MgSemanticRole.Image,
		DrawnSemanticRole.Header => MgSemanticRole.Header,
		DrawnSemanticRole.Link => MgSemanticRole.Link,
		DrawnSemanticRole.List => MgSemanticRole.List,
		DrawnSemanticRole.ListItem => MgSemanticRole.ListItem,
		DrawnSemanticRole.Tab => MgSemanticRole.Tab,
		DrawnSemanticRole.RadioButton => MgSemanticRole.RadioButton,
		DrawnSemanticRole.Group => MgSemanticRole.Group,
		DrawnSemanticRole.Grid => MgSemanticRole.Grid,
		DrawnSemanticRole.Cell => MgSemanticRole.Cell,
		DrawnSemanticRole.Stepper => MgSemanticRole.Stepper,
		DrawnSemanticRole.ComboBox => MgSemanticRole.ComboBox,
		_ => MgSemanticRole.None,
	};
}
