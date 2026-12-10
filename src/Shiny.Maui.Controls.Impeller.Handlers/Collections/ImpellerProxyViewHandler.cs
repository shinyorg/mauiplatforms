using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Handlers;

namespace Shiny.Maui.Controls.Impeller.Handlers;

/// <summary>
/// A handler that draws its control with a tree of ordinary MAUI views (a ScrollView, a CollectionView, a layout)
/// which the Impeller backend already draws. The tree is a logical child of the control, so it inherits its resources,
/// styles and visibility (a grid shown after starting hidden shows its items); the handler measures and arranges it as
/// the control's content. The port of the DOM web backend's
/// <c>ProxyViewHandler</c> (Shiny.Maui.Controls.Web).
/// </summary>
/// <remarks>
/// The package's own handlers use RecyclerView, UICollectionView and ItemsRepeater, none of which a drawn backend has.
/// Composing the same behaviour from MAUI views keeps this side small and leaves virtualization (where the control
/// needs it) to the backend's CollectionView.
/// </remarks>
public abstract class ImpellerProxyViewHandler<TView> : ImpellerViewHandler<TView, ImpellerView>
	where TView : View
{
	View? _proxy;
	ImpellerView? _proxyNode;

	protected ImpellerProxyViewHandler(IPropertyMapper mapper) : base(mapper)
	{
	}

	/// <summary>The MAUI view tree drawing the control. Exists from ConnectHandler on.</summary>
	protected View Proxy => _proxy ?? throw new InvalidOperationException("The handler is not connected.");

	protected bool IsConnected => _proxy is not null;

	protected abstract View CreateProxy(TView view);

	protected override ImpellerView CreatePlatformView() => new() { ClipsToBounds = true };

	protected override void ConnectHandler(ImpellerView platformView)
	{
		base.ConnectHandler(platformView);
		_proxy = CreateProxy(VirtualView);
		// A logical child, not just a parent link: MAUI propagates IsVisible (and IsEnabled, InputTransparent) through
		// the logical children, and a proxy that missed the update stays hidden when its control starts out hidden.
		VirtualView.AddLogicalChild(_proxy);
		_proxyNode = ToPlatform(_proxy);
		platformView.Insert(0, _proxyNode);
	}

	protected override void DisconnectHandler(ImpellerView platformView)
	{
		if (_proxyNode is not null)
			platformView.Remove(_proxyNode);
		if (_proxy is not null)
		{
			_proxy.Handler?.DisconnectHandler();
			VirtualView.RemoveLogicalChild(_proxy);
		}
		_proxy = null;
		_proxyNode = null;
		base.DisconnectHandler(platformView);
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		if (_proxy is null)
			return Size.Zero;

		IView view = VirtualView;
		var (wc, hc) = ImpellerViewHandler.ConstrainToView(view, widthConstraint, heightConstraint);
		var size = ((IView)_proxy).Measure(wc, hc);
		return new Size(
			LayoutManager.ResolveConstraints(widthConstraint, view.Width, size.Width, view.MinimumWidth, view.MaximumWidth),
			LayoutManager.ResolveConstraints(heightConstraint, view.Height, size.Height, view.MinimumHeight, view.MaximumHeight));
	}

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		if (_proxy is null)
			return;

		((IView)_proxy).Measure(frame.Width, frame.Height);
		((IView)_proxy).Arrange(new Rect(Point.Zero, frame.Size));
	}
}
