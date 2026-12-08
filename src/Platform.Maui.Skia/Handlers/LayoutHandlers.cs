using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Platform.Skia.Controls;

namespace Microsoft.Maui.Platform.Skia.Handlers;

/// <summary>A layout's node: MAUI's layout manager places the children; the node only draws a background and clips.</summary>
public class SkiaLayoutView : SkiaView
{
	protected internal override bool DrawsPointerState => false;
}

/// <summary>
/// One handler for every MAUI layout (Grid, StackLayout, FlexLayout, AbsoluteLayout, custom): the layout's
/// ILayoutManager computes child frames.
/// </summary>
public class LayoutHandler : SkiaViewHandler<ILayout, SkiaLayoutView>, ILayoutHandler
{
	public static IPropertyMapper<ILayout, LayoutHandler> Mapper =
		new PropertyMapper<ILayout, LayoutHandler>(SkiaViewHandler.ViewMapper)
		{
			[nameof(ILayout.ClipsToBounds)] = MapClipsToBounds,
		};

	public static CommandMapper<ILayout, LayoutHandler> CommandMapper = new(SkiaViewHandler.ViewCommandMapper)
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

	protected override SkiaLayoutView CreatePlatformView() => new();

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
		var (wc, hc) = SkiaViewHandler.ConstrainToView(VirtualView, widthConstraint, heightConstraint);
		_measuredConstraints = new Size(wc, hc);
		_measuredSize = VirtualView.CrossPlatformMeasure(wc, hc);
		return _measuredSize;
	}

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		// Layout managers arrange from their last measure: re-measure at the final size when it differs from both
		// the constraints and the size that measure produced (as the native MAUI layout views do).
		if (_measuredConstraints != frame.Size && _measuredSize != frame.Size)
		{
			_measuredConstraints = frame.Size;
			_measuredSize = VirtualView.CrossPlatformMeasure(frame.Width, frame.Height);
		}
		VirtualView.CrossPlatformArrange(new Rect(Point.Zero, frame.Size));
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
		if (child.Handler?.PlatformView is SkiaView node)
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

	public void UpdateZIndex(IView child) => SkiaViewHandler.MapZIndex(child.Handler!, child);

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
public class ContentViewHandler : SkiaViewHandler<IContentView, SkiaBorderView>
{
	public static IPropertyMapper<IContentView, ContentViewHandler> Mapper =
		new PropertyMapper<IContentView, ContentViewHandler>(SkiaViewHandler.ViewMapper)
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

	SkiaView? _content;

	protected override SkiaBorderView CreatePlatformView() => new();

	Size _measuredConstraints = new(-1, -1);

	protected Size MeasureContent(double widthConstraint, double heightConstraint)
	{
		_measuredConstraints = new Size(widthConstraint, heightConstraint);
		return VirtualView.CrossPlatformMeasure(widthConstraint, heightConstraint);
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		var (wc, hc) = SkiaViewHandler.ConstrainToView(VirtualView, widthConstraint, heightConstraint);
		var size = MeasureContent(wc, hc);
		return new Size(
			LayoutManager.ResolveConstraints(widthConstraint, VirtualView.Width, size.Width, VirtualView.MinimumWidth, VirtualView.MaximumWidth),
			LayoutManager.ResolveConstraints(heightConstraint, VirtualView.Height, size.Height, VirtualView.MinimumHeight, VirtualView.MaximumHeight));
	}

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		if (_measuredConstraints != frame.Size)
			MeasureContent(frame.Width, frame.Height);
		VirtualView.CrossPlatformArrange(new Rect(Point.Zero, frame.Size));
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
public class EmptyPageHandler : SkiaViewHandler<IView, SkiaLayoutView>
{
	public EmptyPageHandler() : base(SkiaViewHandler.ViewMapper)
	{
	}

	protected override SkiaLayoutView CreatePlatformView() => new();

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

	protected override void ConnectHandler(SkiaBorderView platformView)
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

/// <summary>ScrollView: content measured unbounded along the scrolling axes, scrolled by <see cref="SkiaScrollView"/>.</summary>
public class ScrollViewHandler : SkiaViewHandler<IScrollView, SkiaScrollView>
{
	public static IPropertyMapper<IScrollView, ScrollViewHandler> Mapper =
		new PropertyMapper<IScrollView, ScrollViewHandler>(SkiaViewHandler.ViewMapper)
		{
			[nameof(IContentView.Content)] = MapContent,
			[nameof(IScrollView.Orientation)] = MapOrientation,
			[nameof(IScrollView.HorizontalScrollBarVisibility)] = MapScrollBars,
			[nameof(IScrollView.VerticalScrollBarVisibility)] = MapScrollBars,
		};

	public static CommandMapper<IScrollView, ScrollViewHandler> CommandMapper = new(SkiaViewHandler.ViewCommandMapper)
	{
		[nameof(IScrollView.RequestScrollTo)] = MapRequestScrollTo,
	};

	public ScrollViewHandler() : base(Mapper, CommandMapper)
	{
	}

	SkiaView? _content;

	protected override SkiaScrollView CreatePlatformView() => new();

	protected override void ConnectHandler(SkiaScrollView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Scrolled += OnScrolled;
		platformView.ScrollFinished += OnScrollFinished;
	}

	protected override void DisconnectHandler(SkiaScrollView platformView)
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
		var content = MeasureContent(view,
			orientation is ScrollOrientation.Vertical ? widthConstraint : double.PositiveInfinity,
			orientation is ScrollOrientation.Horizontal ? heightConstraint : double.PositiveInfinity);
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
		var desired = MeasureContent(view, horizontal ? double.PositiveInfinity : frame.Width, vertical ? double.PositiveInfinity : frame.Height);
		// The content gets at least the viewport, so Fill options still stretch.
		view.CrossPlatformArrange(new Rect(0, 0,
			horizontal ? Math.Max(frame.Width, desired.Width) : frame.Width,
			vertical ? Math.Max(frame.Height, desired.Height) : frame.Height));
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
