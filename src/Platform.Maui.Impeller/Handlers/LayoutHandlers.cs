using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Platform.Impeller.Controls;

namespace Microsoft.Maui.Platform.Impeller.Handlers;

/// <summary>A layout's node: MAUI's layout manager places the children; the node only draws a background and clips.</summary>
public class ImpellerLayoutView : ImpellerView
{
	protected internal override bool DrawsPointerState => false;
}

/// <summary>
/// One handler for every MAUI layout (Grid, StackLayout, FlexLayout, AbsoluteLayout, custom): the layout's
/// ILayoutManager computes child frames.
/// </summary>
public class LayoutHandler : ImpellerViewHandler<ILayout, ImpellerLayoutView>, ILayoutHandler
{
	public static IPropertyMapper<ILayout, LayoutHandler> Mapper =
		new PropertyMapper<ILayout, LayoutHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(ILayout.ClipsToBounds)] = MapClipsToBounds,
		};

	public static CommandMapper<ILayout, LayoutHandler> CommandMapper = new(ImpellerViewHandler.ViewCommandMapper)
	{
		[nameof(ILayoutHandler.Add)] = MapAdd,
		[nameof(ILayoutHandler.Remove)] = MapRemove,
		[nameof(ILayoutHandler.Clear)] = MapClear,
		[nameof(ILayoutHandler.Insert)] = MapInsert,
		[nameof(ILayoutHandler.Update)] = MapUpdate,
		[nameof(ILayoutHandler.UpdateZIndex)] = MapUpdateZIndex,
	};

	public LayoutHandler() : base(Mapper, CommandMapper)
	{
	}

	public LayoutHandler(IPropertyMapper? mapper, CommandMapper? commandMapper = null)
		: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
	{
	}

	object ILayoutHandler.PlatformView => PlatformView;

	protected override ImpellerLayoutView CreatePlatformView() => new();

	public override void SetVirtualView(IView view)
	{
		base.SetVirtualView(view);
		// Existing children are not announced through Add; mirror them now.
		PlatformView.Clear();
		foreach (var child in VirtualView)
			PlatformView.Add(ToPlatform(child));
	}

	Size _measuredConstraints = new(-1, -1);
	Size _measuredSize = new(-1, -1);

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		var (wc, hc) = ImpellerViewHandler.ConstrainToView(VirtualView, widthConstraint, heightConstraint);
		// Measured inside the safe-area padding of the last arrange (SafeAreaEdges), which is added back, as MAUI's
		// iOS MauiView does.
		var padding = PlatformView.SafeAreaPadding;
		(wc, hc) = ImpellerSafeArea.Deflate(wc, hc, padding);
		_measuredConstraints = new Size(wc, hc);
		_measuredSize = VirtualView.CrossPlatformMeasure(wc, hc);
		return new Size(_measuredSize.Width + padding.HorizontalThickness, _measuredSize.Height + padding.VerticalThickness);
	}

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		var inner = ImpellerSafeArea.Inner(frame.Size, ImpellerSafeArea.Update(VirtualView, PlatformView, frame));
		// Layout managers arrange from their last measure: re-measure at the final size when it differs from both
		// the constraints and the size that measure produced (as the native MAUI layout views do).
		if (_measuredConstraints != inner.Size && _measuredSize != inner.Size)
		{
			_measuredConstraints = inner.Size;
			_measuredSize = VirtualView.CrossPlatformMeasure(inner.Width, inner.Height);
		}
		VirtualView.CrossPlatformArrange(inner);
	}

	public void Add(IView child)
	{
		PlatformView.Insert(VirtualView.IndexOf(child), ToPlatform(child));
		PlatformView.InvalidateLayout();
	}

	public void Insert(int index, IView child)
	{
		PlatformView.Insert(index, ToPlatform(child));
		PlatformView.InvalidateLayout();
	}

	public void Remove(IView child)
	{
		if (child.Handler?.PlatformView is ImpellerView node)
			PlatformView.Remove(node);
		PlatformView.InvalidateLayout();
	}

	public void Clear()
	{
		PlatformView.Clear();
		PlatformView.InvalidateLayout();
	}

	public void Update(int index, IView child)
	{
		PlatformView.Replace(index, ToPlatform(child));
		PlatformView.InvalidateLayout();
	}

	public void UpdateZIndex(IView child) => ImpellerViewHandler.MapZIndex(child.Handler!, child);

	public static void MapClipsToBounds(LayoutHandler handler, ILayout layout) => handler.PlatformView.ClipsToBounds = layout.ClipsToBounds;

	public static void MapAdd(LayoutHandler handler, ILayout layout, object? arg)
	{
		if (arg is LayoutHandlerUpdate update)
			handler.Add(update.View);
	}

	public static void MapRemove(LayoutHandler handler, ILayout layout, object? arg)
	{
		if (arg is LayoutHandlerUpdate update)
			handler.Remove(update.View);
	}

	public static void MapInsert(LayoutHandler handler, ILayout layout, object? arg)
	{
		if (arg is LayoutHandlerUpdate update)
			handler.Insert(update.Index, update.View);
	}

	public static void MapClear(LayoutHandler handler, ILayout layout, object? arg) => handler.Clear();

	public static void MapUpdate(LayoutHandler handler, ILayout layout, object? arg)
	{
		if (arg is LayoutHandlerUpdate update)
			handler.Update(update.Index, update.View);
	}

	public static void MapUpdateZIndex(LayoutHandler handler, ILayout layout, object? arg)
	{
		if (arg is IView view)
			handler.UpdateZIndex(view);
	}
}

/// <summary>
/// Hosts a single presented view: ContentView, TemplatedView/ControlTemplate content, Border, and the base for pages.
/// </summary>
public class ContentViewHandler : ImpellerViewHandler<IContentView, ImpellerBorderView>
{
	public static IPropertyMapper<IContentView, ContentViewHandler> Mapper =
		new PropertyMapper<IContentView, ContentViewHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(IContentView.Content)] = MapContent,
			[nameof(Microsoft.Maui.Controls.TemplatedView.IsClippedToBounds)] = MapClipsToBounds,
		};

	public ContentViewHandler() : base(Mapper)
	{
	}

	protected ContentViewHandler(IPropertyMapper mapper, CommandMapper? commandMapper = null) : base(mapper, commandMapper)
	{
	}

	ImpellerView? _content;

	protected override ImpellerBorderView CreatePlatformView() => new();

	Size _measuredConstraints = new(-1, -1);

	/// <summary>
	/// Measures the content in a frame this big: inside the safe-area padding of the last arrange (SafeAreaEdges),
	/// which is added back to the size.
	/// </summary>
	protected Size MeasureContent(double widthConstraint, double heightConstraint)
	{
		var padding = PlatformView.SafeAreaPadding;
		var (wc, hc) = ImpellerSafeArea.Deflate(widthConstraint, heightConstraint, padding);
		_measuredConstraints = new Size(wc, hc);
		var size = VirtualView.CrossPlatformMeasure(wc, hc);
		return new Size(size.Width + padding.HorizontalThickness, size.Height + padding.VerticalThickness);
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		var (wc, hc) = ImpellerViewHandler.ConstrainToView(VirtualView, widthConstraint, heightConstraint);
		var size = MeasureContent(wc, hc);
		return new Size(
			LayoutManager.ResolveConstraints(widthConstraint, VirtualView.Width, size.Width, VirtualView.MinimumWidth, VirtualView.MaximumWidth),
			LayoutManager.ResolveConstraints(heightConstraint, VirtualView.Height, size.Height, VirtualView.MinimumHeight, VirtualView.MaximumHeight));
	}

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		var inner = ImpellerSafeArea.Inner(frame.Size, ImpellerSafeArea.Update(VirtualView, PlatformView, frame));
		if (_measuredConstraints != inner.Size)
		{
			_measuredConstraints = inner.Size;
			VirtualView.CrossPlatformMeasure(inner.Width, inner.Height);
		}
		VirtualView.CrossPlatformArrange(inner);
	}

	public static void MapContent(ContentViewHandler handler, IContentView view)
	{
		var content = view.PresentedContent is { } presented ? handler.ToPlatform(presented) : null;
		if (handler._content == content)
			return;
		if (handler._content is not null)
			handler.PlatformView.Remove(handler._content);
		handler._content = content;
		if (content is not null)
			handler.PlatformView.Insert(0, content);
		handler.PlatformView.InvalidateLayout();
	}

	public static void MapClipsToBounds(ContentViewHandler handler, IContentView view)
		=> handler.PlatformView.ClipContent = view is IBorderView or Microsoft.Maui.Controls.TemplatedView { IsClippedToBounds: true };
}

/// <summary>ContentPage. Pages fill the space they are given.</summary>
public class PageHandler : ContentViewHandler
{
	public static new IPropertyMapper<IContentView, PageHandler> Mapper =
		new PropertyMapper<IContentView, PageHandler>(ContentViewHandler.Mapper)
		{
			[nameof(ITitledElement.Title)] = MapTitle,
		};

	public PageHandler() : base(Mapper)
	{
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		MeasureContent(widthConstraint, heightConstraint);
		return new Size(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);
	}

	public static void MapTitle(PageHandler handler, IContentView view)
	{
		// The window title follows the root page's title when the window sets none.
		if (view is ITitledElement titled && handler.PlatformView.Root is { } root && root.Content == handler.PlatformView
			&& string.IsNullOrEmpty(root.VirtualWindow?.Title))
			root.Host.SetTitle(titled.Title);
	}
}

/// <summary>A page with no content model (the Page base class): an empty, page-sized node.</summary>
public class EmptyPageHandler : ImpellerViewHandler<IView, ImpellerLayoutView>
{
	public EmptyPageHandler() : base(ImpellerViewHandler.ViewMapper)
	{
	}

	protected override ImpellerLayoutView CreatePlatformView() => new();

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);
}

/// <summary>Border: a stroke shape with padding, clipping its content to the shape.</summary>
public class BorderHandler : ContentViewHandler
{
	public static new IPropertyMapper<IBorderView, BorderHandler> Mapper =
		new PropertyMapper<IBorderView, BorderHandler>(ContentViewHandler.Mapper)
		{
			[nameof(IBorderStroke.Shape)] = MapStroke,
			[nameof(IStroke.Stroke)] = MapStroke,
			[nameof(IStroke.StrokeThickness)] = MapStroke,
			[nameof(IStroke.StrokeDashPattern)] = MapStroke,
			[nameof(IStroke.StrokeDashOffset)] = MapStroke,
			[nameof(IStroke.StrokeLineCap)] = MapStroke,
			[nameof(IStroke.StrokeLineJoin)] = MapStroke,
			[nameof(IStroke.StrokeMiterLimit)] = MapStroke,
		};

	public BorderHandler() : base(Mapper)
	{
	}

	protected override void ConnectHandler(ImpellerBorderView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.ClipContent = true;
	}

	public static void MapStroke(BorderHandler handler, IBorderView border)
	{
		var node = handler.PlatformView;
		node.StrokeShape = border.Shape;
		node.Stroke = border.Stroke;
		node.StrokeThickness = border.StrokeThickness;
		node.StrokeDashPattern = border.StrokeDashPattern;
		node.StrokeDashOffset = border.StrokeDashOffset;
		node.StrokeLineCap = border.StrokeLineCap;
		node.StrokeLineJoin = border.StrokeLineJoin;
		node.StrokeMiterLimit = border.StrokeMiterLimit;
		node.ClipContent = true;
	}
}

/// <summary>ScrollView: content measured unbounded along the scrolling axes, scrolled by <see cref="ImpellerScrollView"/>.</summary>
public class ScrollViewHandler : ImpellerViewHandler<IScrollView, ImpellerScrollView>
{
	public static IPropertyMapper<IScrollView, ScrollViewHandler> Mapper =
		new PropertyMapper<IScrollView, ScrollViewHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(IContentView.Content)] = MapContent,
			[nameof(IScrollView.Orientation)] = MapOrientation,
			[nameof(IScrollView.HorizontalScrollBarVisibility)] = MapScrollBars,
			[nameof(IScrollView.VerticalScrollBarVisibility)] = MapScrollBars,
		};

	public static CommandMapper<IScrollView, ScrollViewHandler> CommandMapper = new(ImpellerViewHandler.ViewCommandMapper)
	{
		[nameof(IScrollView.RequestScrollTo)] = MapRequestScrollTo,
	};

	public ScrollViewHandler() : base(Mapper, CommandMapper)
	{
	}

	ImpellerView? _content;

	protected override ImpellerScrollView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerScrollView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Scrolled += OnScrolled;
		platformView.ScrollFinished += OnScrollFinished;
	}

	protected override void DisconnectHandler(ImpellerScrollView platformView)
	{
		platformView.Scrolled -= OnScrolled;
		platformView.ScrollFinished -= OnScrollFinished;
		base.DisconnectHandler(platformView);
	}

	void OnScrolled(object? sender, Point offset)
	{
		if (CurrentView is not { } view)
			return;
		view.HorizontalOffset = offset.X;
		view.VerticalOffset = offset.Y;
	}

	void OnScrollFinished(object? sender, EventArgs e) => CurrentView?.ScrollFinished();

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		var view = VirtualView;
		var orientation = view.Orientation;
		// The safe-area inset (SafeAreaEdges) of the last arrange is part of the content's extent.
		var inset = PlatformView.SafeAreaPadding;
		var content = MeasureContent(view,
			orientation is ScrollOrientation.Vertical ? widthConstraint - inset.HorizontalThickness : double.PositiveInfinity,
			orientation is ScrollOrientation.Horizontal ? heightConstraint - inset.VerticalThickness : double.PositiveInfinity);
		content = new Size(content.Width + inset.HorizontalThickness, content.Height + inset.VerticalThickness);
		return new Size(
			LayoutManager.ResolveConstraints(widthConstraint, view.Width, Math.Min(content.Width, widthConstraint), view.MinimumWidth, view.MaximumWidth),
			LayoutManager.ResolveConstraints(heightConstraint, view.Height, Math.Min(content.Height, heightConstraint), view.MinimumHeight, view.MaximumHeight));
	}

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		var view = VirtualView;
		var horizontal = view.Orientation is ScrollOrientation.Horizontal or ScrollOrientation.Both;
		var vertical = view.Orientation is ScrollOrientation.Vertical or ScrollOrientation.Both;
		// A ScrollView reaching under a system bar insets its content (SafeAreaEdges: Default, Container, All), as
		// UIKit's content inset adjustment does: the content starts clear of the bar and scrolls under it. On Android
		// MAUI pads the scroll view, which clips its content to the padding: it doesn't scroll under the bar.
		var inset = ImpellerSafeArea.Update(view, PlatformView, frame);
		PlatformView.ContentInset = inset;
		PlatformView.ClipsToContentInset = OperatingSystem.IsAndroid();
		var viewport = ImpellerSafeArea.Inner(frame.Size, inset);
		var desired = MeasureContent(view, horizontal ? double.PositiveInfinity : viewport.Width, vertical ? double.PositiveInfinity : viewport.Height);
		// The content gets at least the viewport, so Fill options still stretch.
		view.CrossPlatformArrange(new Rect(inset.Left, inset.Top,
			horizontal ? Math.Max(viewport.Width, desired.Width) : viewport.Width,
			vertical ? Math.Max(viewport.Height, desired.Height) : viewport.Height));
		PlatformView.Clamp();
	}

	/// <summary>The content measured inside the padding, plus the padding (ScrollView.CrossPlatformMeasure leaves it to the handler).</summary>
	static Size MeasureContent(IScrollView view, double width, double height)
	{
		var padding = view.Padding;
		var size = view.PresentedContent is { } content
			? content.Measure(width - padding.HorizontalThickness, height - padding.VerticalThickness)
			: Size.Zero;
		return new Size(size.Width + padding.HorizontalThickness, size.Height + padding.VerticalThickness);
	}

	public static void MapContent(ScrollViewHandler handler, IScrollView scrollView)
	{
		var content = scrollView.PresentedContent is { } presented ? handler.ToPlatform(presented) : null;
		if (handler._content == content)
			return;
		if (handler._content is not null)
			handler.PlatformView.Remove(handler._content);
		handler._content = content;
		if (content is not null)
			handler.PlatformView.Add(content);
		handler.PlatformView.InvalidateLayout();
	}

	public static void MapOrientation(ScrollViewHandler handler, IScrollView scrollView)
	{
		handler.PlatformView.Orientation = scrollView.Orientation;
		handler.PlatformView.InvalidateLayout();
	}

	public static void MapScrollBars(ScrollViewHandler handler, IScrollView scrollView)
	{
		handler.PlatformView.HorizontalScrollBarVisibility = scrollView.HorizontalScrollBarVisibility;
		handler.PlatformView.VerticalScrollBarVisibility = scrollView.VerticalScrollBarVisibility;
	}

	public static void MapRequestScrollTo(ScrollViewHandler handler, IScrollView scrollView, object? args)
	{
		if (args is ScrollToRequest request)
		{
			// Layout first, so a scroll requested right after content changed sees the new extent.
			handler.PlatformView.Root?.UpdateLayout();
			handler.PlatformView.ScrollTo(request.HorizontalOffset, request.VerticalOffset, !request.Instant);
		}
	}
}
