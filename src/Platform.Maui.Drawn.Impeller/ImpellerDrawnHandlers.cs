using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Handlers;

namespace Microsoft.Maui.Platform.Drawn.Impeller;

/// <summary>
/// Hosts a <see cref="DrawnRenderer"/> in the Skia tree: every <see cref="DrawnView"/> and every view type registered
/// with <c>AddDrawnRenderer</c>. The backend's view mapper still applies the view's common properties to the node.
/// </summary>
public sealed class ImpellerDrawnHandler : ImpellerViewHandler<IView, ImpellerDrawnNode>, IDrawnAdapterHandler, IImpellerDrawnOwner
{
	DrawnRenderer? _renderer;

	public ImpellerDrawnHandler() : base(ImpellerViewHandler.ViewMapper)
	{
	}

	protected override ImpellerDrawnNode CreatePlatformView() => new(this);

	protected override void ConnectHandler(ImpellerDrawnNode platformView)
	{
		base.ConnectHandler(platformView);
		_renderer = DrawnRegistry.CreateRenderer(VirtualView);
		platformView.Renderer = _renderer;
		_renderer.Attach(VirtualView, platformView);
		platformView.SyncState();
		platformView.SyncContent();
	}

	protected override void DisconnectHandler(ImpellerDrawnNode platformView)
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

	void IImpellerDrawnOwner.InvalidateDrawnMeasure()
	{
		InvalidateNativeMeasure();
		(VirtualView as IView)?.InvalidateMeasure();
	}

	ImpellerView IImpellerDrawnOwner.ToContentNode(IView content) => ToPlatform(content);
}

/// <summary>The backend's content view handler with a <see cref="DrawnDecorator"/> drawing around the view.</summary>
public sealed class ImpellerDrawnContentViewHandler : ContentViewHandler, IDrawnAdapterHandler
{
	DrawnDecorator? _decorator;

	public ImpellerDrawnContentViewHandler() : base(Mapper)
	{
	}

	protected override ImpellerBorderView CreatePlatformView() => new ImpellerDrawnBorderNode(this);

	protected override void ConnectHandler(ImpellerBorderView platformView)
	{
		base.ConnectHandler(platformView);
		var node = (ImpellerDrawnBorderNode)platformView;
		_decorator = DrawnRegistry.CreateDecorator(VirtualView);
		node.Decorator = _decorator;
		_decorator.Attach(VirtualView, node);
	}

	// The node comes as the argument: PlatformView throws once the handler has let go of it.
	protected override void DisconnectHandler(ImpellerBorderView platformView)
	{
		_decorator?.Detach();
		if (platformView is ImpellerDrawnBorderNode node)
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

static class ImpellerDrawnConvert
{
	public static DrawnPointerEventArgs Pointer(ImpellerPointerEventArgs e)
		=> new(e.PointerId, e.Position, Device(e.Device), (DrawnPointerButtons)(int)e.Buttons, (DrawnKeyModifiers)(int)e.Modifiers)
		{
			ClickCount = e.ClickCount,
			WheelDelta = new Point(e.WheelDelta.X, e.WheelDelta.Y),
			WheelPrecise = e.WheelPrecise,
		};

	static DrawnPointerDevice Device(ImpellerPointerDevice device) => device switch
	{
		ImpellerPointerDevice.Touch => DrawnPointerDevice.Touch,
		ImpellerPointerDevice.Pen => DrawnPointerDevice.Pen,
		_ => DrawnPointerDevice.Mouse,
	};

	public static DrawnKeyEventArgs Key(ImpellerKeyEventArgs e)
		=> new(e.Key, (DrawnKeyModifiers)(int)e.Modifiers, e.IsRepeat) { Code = e.Code };

	public static ImpellerCursor Cursor(DrawnCursor cursor) => cursor switch
	{
		DrawnCursor.Arrow => ImpellerCursor.Arrow,
		DrawnCursor.Hand => ImpellerCursor.Hand,
		DrawnCursor.IBeam => ImpellerCursor.IBeam,
		DrawnCursor.Move => ImpellerCursor.Move,
		DrawnCursor.ResizeHorizontal => ImpellerCursor.ResizeHorizontal,
		DrawnCursor.ResizeVertical => ImpellerCursor.ResizeVertical,
		DrawnCursor.NotAllowed => ImpellerCursor.NotAllowed,
		_ => ImpellerCursor.Default,
	};

	public static ImpellerSemanticRole Role(DrawnSemanticRole role) => role switch
	{
		DrawnSemanticRole.Text => ImpellerSemanticRole.Text,
		DrawnSemanticRole.Button => ImpellerSemanticRole.Button,
		DrawnSemanticRole.TextField => ImpellerSemanticRole.TextField,
		DrawnSemanticRole.CheckBox => ImpellerSemanticRole.CheckBox,
		DrawnSemanticRole.Switch => ImpellerSemanticRole.Switch,
		DrawnSemanticRole.Slider => ImpellerSemanticRole.Slider,
		DrawnSemanticRole.ProgressBar => ImpellerSemanticRole.ProgressBar,
		DrawnSemanticRole.Image => ImpellerSemanticRole.Image,
		DrawnSemanticRole.Header => ImpellerSemanticRole.Header,
		DrawnSemanticRole.Link => ImpellerSemanticRole.Link,
		DrawnSemanticRole.List => ImpellerSemanticRole.List,
		DrawnSemanticRole.ListItem => ImpellerSemanticRole.ListItem,
		DrawnSemanticRole.Tab => ImpellerSemanticRole.Tab,
		DrawnSemanticRole.RadioButton => ImpellerSemanticRole.RadioButton,
		DrawnSemanticRole.Group => ImpellerSemanticRole.Group,
		DrawnSemanticRole.Grid => ImpellerSemanticRole.Grid,
		DrawnSemanticRole.Cell => ImpellerSemanticRole.Cell,
		DrawnSemanticRole.Stepper => ImpellerSemanticRole.Stepper,
		DrawnSemanticRole.ComboBox => ImpellerSemanticRole.ComboBox,
		_ => ImpellerSemanticRole.None,
	};
}
