using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Platform.Drawn;

/// <summary>
/// A handler of your own for <typeparamref name="TView"/>, drawn by a <see cref="DrawnRenderer"/> on whichever drawn
/// backend the app runs. Use it instead of <see cref="DrawnHostingExtensions.AddDrawnRenderer{TView}"/> when the control
/// looks for something on its handler (<c>Handler as IMyController</c>): subclass it, implement that interface, and
/// register it as any handler (<c>handlers.AddHandler&lt;TView&gt;(_ =&gt; new MyHandler())</c>).
/// </summary>
/// <remarks>
/// The backend's node is the platform view, and the backend's view mapper (<see cref="DrawnViewHandler.ViewMapper"/>,
/// which a subclass's mapper should chain) applies the view's common properties to it, as for the backend's own
/// handlers. The renderer draws, measures, takes input and hosts content as one registered with AddDrawnRenderer does.
/// </remarks>
public abstract class DrawnViewHandler<TView> : ViewHandler<TView, object>
	where TView : class, IView
{
	IDrawnHandlerBridge? _bridge;
	DrawnRenderer? _renderer;

	protected DrawnViewHandler(IPropertyMapper? mapper = null, CommandMapper? commandMapper = null)
		: base(mapper ?? DrawnViewHandler.ViewMapper, commandMapper)
	{
	}

	/// <summary>The renderer drawing the view, from <see cref="ConnectHandler"/> until <see cref="DisconnectHandler"/>.</summary>
	public DrawnRenderer? Renderer => _renderer;

	/// <summary>The virtual view, or null once the handler has been disconnected.</summary>
	protected TView? CurrentView => ((IElementHandler)this).VirtualView as TView;

	/// <summary>The renderer for the view, made once per connection.</summary>
	protected abstract DrawnRenderer CreateRenderer();

	protected override object CreatePlatformView()
	{
		_bridge = DrawnViewHandler.Factory.CreateHandlerBridge(this);
		return _bridge.Node;
	}

	protected override void ConnectHandler(object platformView)
	{
		base.ConnectHandler(platformView);
		_renderer = CreateRenderer();
		_bridge?.Connect(VirtualView, _renderer);
	}

	protected override void DisconnectHandler(object platformView)
	{
		_bridge?.Disconnect();
		_renderer = null;
		base.DisconnectHandler(platformView);
	}

	public override void UpdateValue(string property)
	{
		_bridge?.InvalidateMeasure();
		base.UpdateValue(property);
		_bridge?.PropertyChanged(property);
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		=> _bridge is { } bridge && VirtualView is { } view ? bridge.GetDesiredSize(view, widthConstraint, heightConstraint) : Size.Zero;

	public override void PlatformArrange(Rect frame) => _bridge?.Arrange(frame);
}

/// <summary>What <see cref="DrawnViewHandler{TView}"/> handlers share.</summary>
public static class DrawnViewHandler
{
	/// <summary>
	/// The app's drawn backend's view mapper (background, opacity, transforms, clip, shadow, visibility, gestures,
	/// semantics on the backend's node): chain it from a <see cref="DrawnViewHandler{TView}"/> subclass's mapper.
	/// </summary>
	public static IPropertyMapper<IView, IViewHandler> ViewMapper => DrawnPlatform.Factory?.ViewMapper ?? Microsoft.Maui.Handlers.ViewHandler.ViewMapper;

	internal static IDrawnHandlerFactory Factory
		=> DrawnPlatform.Factory ?? throw new InvalidOperationException("Drawn handlers need a drawn backend: call UseDrawnSkia(), UseDrawnImpeller() or UseDrawnGraphics().");
}

/// <summary>
/// A backend adapter's side of a <see cref="DrawnViewHandler{TView}"/>: the backend node it hosts and what that node
/// needs from the handler. Each adapter implements it once.
/// </summary>
public interface IDrawnHandlerBridge
{
	/// <summary>The backend node: the handler's platform view.</summary>
	object Node { get; }

	/// <summary>Wires the node to the view and the renderer (when the handler connects).</summary>
	void Connect(IView view, DrawnRenderer renderer);

	/// <summary>Lets go of the view and the renderer (when the handler disconnects).</summary>
	void Disconnect();

	/// <summary>Discards cached measurements (before a property is mapped).</summary>
	void InvalidateMeasure();

	/// <summary>A property of the view changed, after the mappers ran: repaints the node and tells the renderer.</summary>
	void PropertyChanged(string property);

	/// <summary>The view's size for the constraints: the renderer's natural size within the view's requests and limits.</summary>
	Size GetDesiredSize(IView view, double widthConstraint, double heightConstraint);

	/// <summary>Places the node in its parent and arranges the renderer's content.</summary>
	void Arrange(Rect frame);
}
