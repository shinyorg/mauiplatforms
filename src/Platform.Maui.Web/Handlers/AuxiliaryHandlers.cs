using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Web.Interop;
using Microsoft.Maui.Platform.Web;

namespace Microsoft.Maui.Platform.Web.Handlers;

/// <summary>
/// RefreshView: pull down while the content is scrolled to its top (touch, pen or mouse) and let go past the
/// threshold to refresh, which sets IsRefreshing and so runs the Command. The content follows the pull, and stays
/// down while the view refreshes, with the spinner in the gap above it; it slides back up when IsRefreshing ends.
/// </summary>
public class RefreshViewHandler : ContentViewHandler
{
	public static new IPropertyMapper<IContentView, RefreshViewHandler> Mapper =
		new PropertyMapper<IContentView, RefreshViewHandler>(ContentViewHandler.Mapper)
		{
			[nameof(IRefreshView.IsRefreshing)] = MapIsRefreshing,
			[nameof(IRefreshView.RefreshColor)] = MapRefreshColor,
		};

	public RefreshViewHandler() : base(Mapper)
	{
	}

	/// <summary>How far (in the pull's own units, after resistance) the content must come down to refresh.</summary>
	public const double Threshold = 72;
	const double MaxPull = 110;
	/// <summary>How far the content stays down while it refreshes: the spinner sits in the gap above it.</summary>
	const double RefreshingOffset = 64;
	/// <summary>The pull moves the content by this fraction of the pointer's travel, as native pulls resist.</summary>
	const double Resistance = 0.6;

	WebElement _spinner = null!;
	bool _pulling;
	double _pull;

	protected override WebElement CreatePlatformView()
	{
		var root = new WebElement("div", "maui-refresh-view maui-clip");
		_spinner = new WebElement("div", "maui-activity-indicator maui-refresh-indicator");
		_spinner.Append(new WebElement("div"));
		_spinner.SetAttribute("aria-hidden", "true");
		root.Append(_spinner);
		return root;
	}

	protected override void ConnectHandler(WebElement platformView)
	{
		base.ConnectHandler(platformView);
		Track(platformView.OnPull(OnPull));
	}

	protected override void DisconnectHandler(WebElement platformView)
	{
		_pulling = false;
		base.DisconnectHandler(platformView);
	}

	bool CanPull => VirtualView is IRefreshView { IsRefreshing: false, IsEnabled: true, IsRefreshEnabled: true };

	// Pull kinds from maui-web.js listenPull: 0 may a pull start, 1 moved (dy), 2 released, 3 canceled.
	bool OnPull(int kind, double dy)
	{
		switch (kind)
		{
			case 0:
				return CanPull;
			case 1:
				_pulling = true;
				_pull = Math.Min(MaxPull, dy * Resistance);
				PlatformView.AddClass("maui-pulling");
				SetOffset(_pull);
				break;
			case 2:
			case 3:
				EndPull(refresh: kind == 2 && _pull >= Threshold);
				break;
		}
		return true;
	}

	void EndPull(bool refresh)
	{
		if (!_pulling)
			return;
		_pulling = false;
		_pull = 0;
		PlatformView.RemoveClass("maui-pulling");
		if (refresh && VirtualView is IRefreshView view && CanPull)
		{
			// RefreshView runs its Command (and raises Refreshing) when IsRefreshing turns true.
			view.IsRefreshing = true;
			return;
		}
		SetOffset(0);
	}

	void SetOffset(double offset)
	{
		PlatformView.SetStyle("--maui-pull", WebCss.Px(offset));
		PlatformView.SetStyle("--maui-pull-progress", Math.Min(1, offset / Threshold).ToString(System.Globalization.CultureInfo.InvariantCulture));
		PlatformView.ToggleClass("maui-pull-open", offset > 0);
	}

	public static void MapIsRefreshing(RefreshViewHandler handler, IContentView view)
	{
		var refreshing = view is IRefreshView { IsRefreshing: true };
		handler._spinner.ToggleClass("running", refreshing);
		handler.PlatformView.SetAttribute("aria-busy", refreshing ? "true" : null);
		if (!handler._pulling)
			handler.SetOffset(refreshing ? RefreshingOffset : 0);
	}

	public static void MapRefreshColor(RefreshViewHandler handler, IContentView view)
		=> handler._spinner.SetStyle("--maui-spinner", WebCss.PaintColor((view as IRefreshView)?.RefreshColor));
}

public class IndicatorViewHandler : WebElementHandler<IIndicatorView, WebElement>
{
	public static IPropertyMapper<IIndicatorView, IndicatorViewHandler> Mapper =
		new PropertyMapper<IIndicatorView, IndicatorViewHandler>(WebElementHandler.ViewMapper)
		{
			[nameof(IIndicatorView.Count)] = MapIndicators,
			[nameof(IIndicatorView.Position)] = MapIndicators,
			[nameof(IIndicatorView.HideSingle)] = MapIndicators,
			[nameof(IIndicatorView.MaximumVisible)] = MapIndicators,
			[nameof(IIndicatorView.IndicatorSize)] = MapIndicators,
			[nameof(IIndicatorView.IndicatorColor)] = MapIndicators,
			[nameof(IIndicatorView.SelectedIndicatorColor)] = MapIndicators,
			[nameof(IIndicatorView.IndicatorsShape)] = MapIndicators,
		};

	public IndicatorViewHandler() : base(Mapper)
	{
	}

	const double Spacing = 6;
	readonly List<IDisposable> _dotSubscriptions = new();

	protected override WebElement CreatePlatformView()
	{
		var root = new WebElement("div", "maui-indicator-view");
		root.SetStyle("display", "flex");
		root.SetStyle("gap", WebCss.Px(Spacing));
		root.SetStyle("align-items", "center");
		root.SetStyle("justify-content", "center");
		root.SetAttribute("role", "tablist");
		return root;
	}

	int VisibleCount
	{
		get
		{
			var view = VirtualView;
			var count = Math.Min(view.Count, view.MaximumVisible);
			return view.HideSingle && count <= 1 ? 0 : count;
		}
	}

	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
	{
		var size = Math.Max(1, VirtualView.IndicatorSize);
		var count = VisibleCount;
		return count == 0 ? Size.Zero : new Size(count * size + (count - 1) * Spacing, size);
	}

	public static void MapIndicators(IndicatorViewHandler handler, IIndicatorView view)
	{
		foreach (var s in handler._dotSubscriptions)
			s.Dispose();
		handler._dotSubscriptions.Clear();
		handler.PlatformView.Clear();

		var size = WebCss.Px(Math.Max(1, view.IndicatorSize));
		var round = view.IndicatorsShape is not Microsoft.Maui.Controls.Shapes.Rectangle;
		for (var i = 0; i < handler.VisibleCount; i++)
		{
			var selected = i == view.Position;
			var dot = new WebElement("button");
			dot.SetAttribute("type", "button");
			dot.SetAttribute("role", "tab");
			dot.SetAttribute("aria-label", $"Item {i + 1}");
			dot.SetAttribute("aria-selected", selected ? "true" : "false");
			dot.SetStyle("width", size);
			dot.SetStyle("height", size);
			dot.SetStyle("padding", "0");
			dot.SetStyle("border", "0");
			dot.SetStyle("cursor", "pointer");
			dot.SetStyle("border-radius", round ? "50%" : "0");
			dot.SetStyle("background", (selected ? WebCss.PaintColor(view.SelectedIndicatorColor) : WebCss.PaintColor(view.IndicatorColor))
				?? (selected ? "var(--maui-accent)" : "var(--maui-border)"));
			var index = i;
			handler._dotSubscriptions.Add(dot.On("click", () => view.Position = index));
			handler.PlatformView.Append(dot);
		}
		handler.CurrentView?.InvalidateMeasure();
	}
}

/// <summary>
/// Placeholder for controls this backend does not render (the obsolete ListView and TableView).
/// It keeps the app running and says what to use instead.
/// </summary>
public class UnsupportedViewHandler : WebElementHandler<IView, WebElement>
{
	public UnsupportedViewHandler() : base(WebElementHandler.ViewMapper)
	{
	}

	protected override WebElement CreatePlatformView()
	{
		var root = new WebElement("div", "maui-unsupported");
		root.SetStyle("border", "1px dashed var(--maui-border)");
		root.SetStyle("border-radius", "8px");
		root.SetStyle("padding", "12px");
		root.SetStyle("color", "var(--maui-muted)");
		return root;
	}

	protected override void ConnectHandler(WebElement platformView)
	{
		base.ConnectHandler(platformView);
#pragma warning disable CS0618 // ListView and TableView are obsolete
		var name = VirtualView switch
		{
			ListView => nameof(ListView),
			TableView => nameof(TableView),
			_ => "This control",
		};
#pragma warning restore CS0618
		platformView.SetText($"{name} is not supported by the web backend. Use CollectionView instead.");
		Dom.Log($"{name} is not supported by the web backend; rendering a placeholder.");
	}
}

/// <summary>A plain <see cref="Microsoft.Maui.Controls.Page"/> (not a ContentPage): an empty page that fills its space.</summary>
public class EmptyPageHandler : WebElementHandler<IView, WebElement>
{
	public EmptyPageHandler() : base(WebElementHandler.ViewMapper)
	{
	}

	protected override WebElement CreatePlatformView() => new("div", "maui-page");

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);
}

/// <summary>
/// For non-visual elements whose native counterparts the web backend doesn't render (menu bar and
/// context menu items, and swipe items, which SwipeViewHandler draws itself). Resolving their handler succeeds and does nothing.
/// </summary>
public class NullElementHandler : Microsoft.Maui.Handlers.ElementHandler<IElement, object>
{
	public NullElementHandler() : base(ElementMapper)
	{
	}

	protected override object CreatePlatformElement() => new();
}
