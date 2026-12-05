using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Platform.Web;
using Microsoft.Maui.Platform.Web.Handlers;

namespace Shiny.Maui.Controls.Web;

/// <summary>
/// A handler that draws its control with a tree of ordinary MAUI views (a ScrollView, a CollectionView,
/// a layout) which the web backend already renders. The tree is a logical child of the control, so it
/// inherits its resources and styles; the handler measures and arranges it as the control's content.
/// </summary>
/// <remarks>
/// The native handlers in Shiny.Maui.Controls use RecyclerView, UICollectionView and ItemsRepeater,
/// none of which a browser has. Composing the same behaviour from MAUI views keeps the web side small
/// and leaves virtualization (where the control needs it) to the web CollectionView.
/// </remarks>
public abstract class ProxyViewHandler<TView> : WebElementHandler<TView, WebElement>
	where TView : View
{
	View? proxy;
	WebElement? proxyElement;

	protected ProxyViewHandler(IPropertyMapper mapper) : base(mapper)
	{
	}

	/// <summary>The MAUI view tree drawing the control. Exists from ConnectHandler on.</summary>
	protected View Proxy => proxy ?? throw new InvalidOperationException("The handler is not connected.");

	protected bool IsConnected => proxy is not null;

	protected abstract View CreateProxy(TView view);

	protected override WebElement CreatePlatformView() => new("div", "shiny-web-proxy");

	protected override void ConnectHandler(WebElement platformView)
	{
		base.ConnectHandler(platformView);
		proxy = CreateProxy(VirtualView);
		proxy.Parent = VirtualView;
		proxyElement = ToPlatform(proxy);
		platformView.Insert(0, proxyElement);
	}

	protected override void DisconnectHandler(WebElement platformView)
	{
		if (proxyElement is not null)
			platformView.Remove(proxyElement);
		if (proxy is not null)
		{
			proxy.Handler?.DisconnectHandler();
			proxy.Parent = null;
		}
		proxy = null;
		proxyElement = null;
		base.DisconnectHandler(platformView);
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		if (proxy is null)
			return Size.Zero;

		IView view = VirtualView;
		var (wc, hc) = WebElementHandler.ConstrainToView(view, widthConstraint, heightConstraint);
		var size = ((IView)proxy).Measure(wc, hc);
		return new Size(
			LayoutManager.ResolveConstraints(widthConstraint, view.Width, size.Width, view.MinimumWidth, view.MaximumWidth),
			LayoutManager.ResolveConstraints(heightConstraint, view.Height, size.Height, view.MinimumHeight, view.MaximumHeight));
	}

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		if (proxy is null)
			return;

		((IView)proxy).Measure(frame.Width, frame.Height);
		((IView)proxy).Arrange(new Rect(Point.Zero, frame.Size));
	}
}
