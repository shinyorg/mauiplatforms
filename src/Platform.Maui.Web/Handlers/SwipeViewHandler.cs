using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Platform.Web.Interop;
using Microsoft.Maui.Platform.Measure;

namespace Microsoft.Maui.Platform.Web.Handlers;

/// <summary>
/// SwipeView: the content sits on a surface that a horizontal (or vertical) drag slides aside to
/// reveal the swipe items behind it. Reveal mode opens to the items' width; Execute mode runs the
/// first item when the drag passes the threshold. Open and Close work from code too.
/// </summary>
/// <remarks>
/// <see cref="SwipeTransitionMode"/>: Reveal (the default) uncovers the items where they sit; Drag slides them in
/// from the edge with the content. MAUI's own <see cref="ISwipeView.SwipeTransitionMode"/> is always Reveal off
/// iOS and Android, so the iOS and Android platform-specifics (<c>ios:SwipeView.SwipeTransitionMode</c>,
/// <c>android:SwipeView.SwipeTransitionMode</c>) are honored here too, iOS's first.
/// </remarks>
/// <remarks>
/// The items are rendered when a side starts to open, so changes to them made while the view is
/// closed are picked up on the next swipe.
/// </remarks>
public class SwipeViewHandler : WebElementHandler<ISwipeView, WebElement>
{
	public static IPropertyMapper<ISwipeView, SwipeViewHandler> Mapper =
		new PropertyMapper<ISwipeView, SwipeViewHandler>(WebElementHandler.ViewMapper)
		{
			[nameof(IContentView.Content)] = MapContent,
			// The content's surface paints the background: the items behind it must not show through.
			[nameof(IView.Background)] = MapBackground,
			[nameof(IView.IsEnabled)] = MapIsEnabled,
			[nameof(ISwipeView.LeftItems)] = MapSwipeItems,
			[nameof(ISwipeView.RightItems)] = MapSwipeItems,
			[nameof(ISwipeView.TopItems)] = MapSwipeItems,
			[nameof(ISwipeView.BottomItems)] = MapSwipeItems,
			[nameof(ISwipeView.IsOpen)] = MapIsOpen,
			[nameof(ISwipeView.SwipeTransitionMode)] = MapSwipeTransitionMode,
		};

	public static CommandMapper<ISwipeView, SwipeViewHandler> CommandMapper =
		new(WebElementHandler.ViewCommandMapper)
		{
			[nameof(ISwipeView.RequestOpen)] = MapRequestOpen,
			[nameof(ISwipeView.RequestClose)] = MapRequestClose,
		};

	public SwipeViewHandler() : base(Mapper, CommandMapper)
	{
	}

	public SwipeViewHandler(IPropertyMapper? mapper, CommandMapper? commandMapper = null)
		: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
	{
	}

	/// <summary>The width of a SwipeItem with a short text, as on the native platforms.</summary>
	const double MinItemWidth = 80;
	const double MinItemHeight = 64;
	/// <summary>How long the surface takes to settle; matches the CSS transition.</summary>
	const int SettleMs = 220;

	WebElement _surface = null!;
	WebElement? _content;
	SwipePanel? _panel;
	double _offset;
	double _dragBase;
	bool _dragging;
	bool _horizontal = true;
	SwipeDirection? _dragDirection;
	// The side a gesture opens, fixed once it picks one: dragging back past closed stops there, as on
	// the native platforms, rather than switching to the other side's items.
	OpenSwipeItem? _gestureSide;
	int _hideTimer = -1;
	Size _measuredConstraints = new(-1, -1);

	protected override WebElement CreatePlatformView()
	{
		var root = new WebElement("div", "maui-swipe-view");
		_surface = new WebElement("div", "maui-swipe-surface");
		root.Append(_surface);
		return root;
	}

	protected override void ConnectHandler(WebElement platformView)
	{
		base.ConnectHandler(platformView);
		Track(platformView.OnSwipeView(_surface, OnGesture));
	}

	protected override void DisconnectHandler(WebElement platformView)
	{
		StopHideTimer();
		_panel?.Dispose();
		_panel = null;
		_offset = 0;
		_dragging = false;
		base.DisconnectHandler(platformView);
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		var (wc, hc) = WebElementHandler.ConstrainToView(VirtualView, widthConstraint, heightConstraint);
		var size = MeasureContent(wc, hc);
		return new Size(
			HandlerSize.Resolve(widthConstraint, VirtualView.Width, size.Width, VirtualView.MinimumWidth, VirtualView.MaximumWidth),
			HandlerSize.Resolve(heightConstraint, VirtualView.Height, size.Height, VirtualView.MinimumHeight, VirtualView.MaximumHeight));
	}

	Size MeasureContent(double widthConstraint, double heightConstraint)
	{
		_measuredConstraints = new Size(widthConstraint, heightConstraint);
		return VirtualView.CrossPlatformMeasure(widthConstraint, heightConstraint);
	}

	public override void PlatformArrange(Rect frame)
	{
		var resized = frame.Size != ArrangedFrame.Size;
		base.PlatformArrange(frame);
		if (_measuredConstraints != frame.Size)
			MeasureContent(frame.Width, frame.Height);
		VirtualView.CrossPlatformArrange(new Rect(Point.Zero, frame.Size));
		// The items were laid out for the old size; close rather than show them misplaced.
		if (resized && _offset != 0 && !_dragging)
			Settle(0, animated: false);
	}

	public static void MapContent(SwipeViewHandler handler, ISwipeView view)
	{
		var content = view.PresentedContent is { } presented ? handler.ToPlatform(presented) : null;
		if (handler._content == content)
			return;
		if (handler._content is not null)
			handler._surface.Remove(handler._content);
		handler._content = content;
		if (content is not null)
			handler._surface.Append(content);
		WebLayoutScheduler.Request();
	}

	public static void MapBackground(SwipeViewHandler handler, ISwipeView view)
	{
		var css = WebCss.Paint(view.Background);
		var gradient = WebCss.IsGradient(view.Background);
		handler._surface.SetStyle("background-color", gradient ? null : css);
		handler._surface.SetStyle("background-image", gradient ? css : null);
	}

	public static void MapIsEnabled(SwipeViewHandler handler, ISwipeView view)
	{
		WebElementHandler.MapIsEnabled(handler, view);
		if (!view.IsEnabled && handler._offset != 0)
			handler.Close(animated: true);
	}

	/// <summary>
	/// Lets the browser keep scrolling along the axis without items: a row with left and right items
	/// still scrolls its list vertically under a finger.
	/// </summary>
	public static void MapSwipeItems(SwipeViewHandler handler, ISwipeView view)
	{
		var horizontal = HasItems(view.LeftItems) || HasItems(view.RightItems);
		var vertical = HasItems(view.TopItems) || HasItems(view.BottomItems);
		handler._surface.SetStyle("touch-action", (horizontal, vertical) switch
		{
			(true, true) => "none",
			(true, false) => "pan-y",
			(false, true) => "pan-x",
			_ => null,
		});
		// Rebuilt from the new items on the next open.
		if (handler._offset == 0 && !handler._dragging)
		{
			handler._panel?.Dispose();
			handler._panel = null;
		}
	}

	/// <summary>Drag mode moves the items with the content (maui-web.css); Reveal leaves them in place and uncovers them.</summary>
	public static void MapSwipeTransitionMode(SwipeViewHandler handler, ISwipeView view)
		=> handler.PlatformView.ToggleClass("maui-swipe-drag", TransitionMode(view) == SwipeTransitionMode.Drag);

	/// <summary>The view's transition mode: its own when it isn't the default, else an iOS or Android platform-specific.</summary>
	public static SwipeTransitionMode TransitionMode(ISwipeView view)
	{
		if (view.SwipeTransitionMode != SwipeTransitionMode.Reveal || view is not Microsoft.Maui.Controls.BindableObject bindable)
			return view.SwipeTransitionMode;
		if (bindable.IsSet(Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.SwipeView.SwipeTransitionModeProperty))
			return Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.SwipeView.GetSwipeTransitionMode(bindable);
		if (bindable.IsSet(Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.SwipeView.SwipeTransitionModeProperty))
			return Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.SwipeView.GetSwipeTransitionMode(bindable);
		return SwipeTransitionMode.Reveal;
	}

	public static void MapIsOpen(SwipeViewHandler handler, ISwipeView view)
	{
		if (!view.IsOpen && handler._offset != 0 && !handler._dragging)
			handler.Close(animated: true);
	}

	public static void MapRequestOpen(SwipeViewHandler handler, ISwipeView view, object? args)
	{
		if (args is SwipeViewOpenRequest request)
			handler.Open(request.OpenSwipeItem, request.Animated);
	}

	public static void MapRequestClose(SwipeViewHandler handler, ISwipeView view, object? args)
		=> handler.Close(args is not SwipeViewCloseRequest { Animated: false });

	static bool HasItems(ISwipeItems? items) => items is { Count: > 0 };

	static bool IsVisible(ISwipeItem item) => item switch
	{
		ISwipeItemMenuItem menu => menu.Visibility == Visibility.Visible,
		IView view => view.Visibility == Visibility.Visible,
		_ => true,
	};

	ISwipeItems? ItemsFor(OpenSwipeItem side) => side switch
	{
		OpenSwipeItem.LeftItems => VirtualView.LeftItems,
		OpenSwipeItem.RightItems => VirtualView.RightItems,
		OpenSwipeItem.TopItems => VirtualView.TopItems,
		_ => VirtualView.BottomItems,
	};

	static OpenSwipeItem SideFor(bool horizontal, double offset) => (horizontal, offset > 0) switch
	{
		(true, true) => OpenSwipeItem.LeftItems,
		(true, false) => OpenSwipeItem.RightItems,
		(false, true) => OpenSwipeItem.TopItems,
		_ => OpenSwipeItem.BottomItems,
	};

	static bool IsHorizontal(OpenSwipeItem side) => side is OpenSwipeItem.LeftItems or OpenSwipeItem.RightItems;

	/// <summary>The direction a finger moves to open <paramref name="side"/>.</summary>
	static SwipeDirection OpeningDirection(OpenSwipeItem side) => side switch
	{
		OpenSwipeItem.LeftItems => SwipeDirection.Right,
		OpenSwipeItem.RightItems => SwipeDirection.Left,
		OpenSwipeItem.TopItems => SwipeDirection.Down,
		_ => SwipeDirection.Up,
	};

	double Length(bool horizontal) => horizontal ? ArrangedFrame.Width : ArrangedFrame.Height;

	// Gesture kinds from maui-web.js listenSwipeView: 0 asks whether a drag on an axis (1 horizontal,
	// 2 vertical) is ours, 1 started, 2 moved, 3 completed, 4 canceled, 5 tapped the content while
	// open, 6 pressed outside the view while open.
	bool OnGesture(int kind, double a, double b)
	{
		switch (kind)
		{
			case 0:
				return CanDrag(a == 1);
			case 1:
				BeginDrag(a == 1);
				break;
			case 2:
				DragTo(_dragBase + (_horizontal ? a : b));
				break;
			case 3:
				EndDrag();
				break;
			case 4:
				_dragging = false;
				// Back to where the drag started, which may be the other side's items.
				if (_dragBase != 0)
					PanelFor(SideFor(_horizontal, _dragBase));
				Settle(_dragBase, animated: true);
				break;
			case 5:
			case 6:
				Close(animated: true);
				break;
		}
		return true;
	}

	bool CanDrag(bool horizontal)
	{
		if (!VirtualView.IsEnabled)
			return false;
		// An open side closes along its own axis only.
		if (_offset != 0)
			return horizontal == _horizontal;
		return horizontal
			? HasItems(VirtualView.LeftItems) || HasItems(VirtualView.RightItems)
			: HasItems(VirtualView.TopItems) || HasItems(VirtualView.BottomItems);
	}

	void BeginDrag(bool horizontal)
	{
		StopHideTimer();
		_dragging = true;
		_dragDirection = null;
		_horizontal = horizontal;
		_dragBase = _offset;
		_gestureSide = _offset != 0 ? _panel?.Side : null;
		PlatformView.AddClass("maui-swiping");
	}

	void DragTo(double offset)
	{
		if (!_dragging)
			return;
		var side = SideFor(_horizontal, offset);
		var panel = offset == 0 || (_gestureSide is { } locked && side != locked) ? null : PanelFor(side);
		if (panel is null)
		{
			ApplyOffset(0);
			return;
		}
		_gestureSide ??= side;

		var limit = panel.Items.Mode == SwipeMode.Execute ? Length(_horizontal) : panel.Extent;
		offset = Math.Sign(offset) * Math.Min(Math.Abs(offset), limit);

		if (_dragDirection is null && offset != _dragBase)
		{
			_dragDirection = _horizontal
				? (offset > _dragBase ? SwipeDirection.Right : SwipeDirection.Left)
				: (offset > _dragBase ? SwipeDirection.Down : SwipeDirection.Up);
			VirtualView.SwipeStarted(new SwipeViewSwipeStarted(_dragDirection.Value));
		}

		ApplyOffset(offset);
		if (_dragDirection is { } direction)
			VirtualView.SwipeChanging(new SwipeViewSwipeChanging(direction, offset));
	}

	void EndDrag()
	{
		_dragging = false;
		var direction = _dragDirection;
		if (_offset == 0 || _panel is null)
		{
			Settle(0, animated: true);
			if (direction is { } d)
				VirtualView.SwipeEnded(new SwipeViewSwipeEnded(d, false));
			return;
		}

		var panel = _panel;
		var distance = Math.Abs(_offset);
		var threshold = VirtualView.Threshold;
		if (panel.Items.Mode == SwipeMode.Execute)
		{
			var executeAt = threshold > 0 ? threshold : Length(_horizontal) * 0.6;
			if (distance >= executeAt && panel.FirstEnabled is { } item)
			{
				Settle(0, animated: true);
				VirtualView.SwipeEnded(new SwipeViewSwipeEnded(direction ?? OpeningDirection(panel.Side), false));
				item.OnInvoked();
				return;
			}
		}

		// Reveal mode (or an Execute swipe that fell short of the threshold, which reveals the
		// items like Reveal does): open once the drag passes the threshold, or half the items.
		var openAt = threshold > 0 ? Math.Min(threshold, panel.Extent) : panel.Extent / 2;
		var open = distance >= openAt;
		Settle(open ? Math.Sign(_offset) * panel.Extent : 0, animated: true);
		VirtualView.SwipeEnded(new SwipeViewSwipeEnded(direction ?? OpeningDirection(panel.Side), open));
	}

	void Open(OpenSwipeItem side, bool animated)
	{
		if (_dragging || !VirtualView.IsEnabled)
			return;
		if (_offset != 0 && _panel?.Side != side)
			Settle(0, animated: false);
		_horizontal = IsHorizontal(side);
		if (PanelFor(side) is not { } panel)
			return;
		var sign = side is OpenSwipeItem.LeftItems or OpenSwipeItem.TopItems ? 1 : -1;
		Settle(sign * panel.Extent, animated);
	}

	void Close(bool animated)
	{
		if (_dragging)
			return;
		Settle(0, animated);
	}

	/// <summary>Moves the surface to its resting offset and records whether the view is open.</summary>
	void Settle(double offset, bool animated)
	{
		PlatformView.ToggleClass("maui-swiping", !animated);
		ApplyOffset(offset);
		StopHideTimer();
		if (offset == 0)
		{
			if (animated && !Dom.PrefersReducedMotion())
				_hideTimer = Dom.StartTimeout(HidePanel, SettleMs);
			else
				HidePanel();
		}
		var open = offset != 0;
		if (VirtualView.IsOpen != open)
			VirtualView.IsOpen = open;
	}

	void ApplyOffset(double offset)
	{
		_offset = offset;
		_surface.SetStyle("transform", offset == 0 ? null
			: _horizontal ? $"translate3d({WebCss.Px(offset)}, 0, 0)" : $"translate3d(0, {WebCss.Px(offset)}, 0)");
		// The items' clip (maui-web.css) eases with the surface: they are uncovered, not shown whole.
		PlatformView.SetStyle("--maui-swipe-offset", WebCss.Px(offset));
		PlatformView.SetAttribute("data-swipe-open", offset == 0 ? null : "true");
		if (offset != 0)
			_panel?.Element.RemoveClass("maui-hidden");
	}

	// Hidden once the surface is back over it, so a transparent content never shows the items through.
	void HidePanel()
	{
		_hideTimer = -1;
		if (_offset == 0 && !_dragging)
			_panel?.Element.AddClass("maui-hidden");
	}

	void StopHideTimer()
	{
		if (_hideTimer < 0)
			return;
		Dom.StopTimeout(_hideTimer);
		_hideTimer = -1;
	}

	/// <summary>The panel of items for a side, built when that side starts to open; null when it has none.</summary>
	SwipePanel? PanelFor(OpenSwipeItem side)
	{
		if (_panel?.Side == side)
		{
			_panel.Element.RemoveClass("maui-hidden");
			return _panel.Extent > 0 ? _panel : null;
		}
		// Only one side shows at a time; a drag across the closed position switches sides.
		_panel?.Dispose();
		_panel = null;
		if (ItemsFor(side) is not { } items)
			return null;
		var visible = items.Where(IsVisible).ToList();
		if (visible.Count == 0)
			return null;
		_panel = BuildPanel(side, items, visible);
		return _panel;
	}

	SwipePanel BuildPanel(OpenSwipeItem side, ISwipeItems items, List<ISwipeItem> visible)
	{
		var element = new WebElement("div", "maui-swipe-items");
		element.SetAttribute("data-side", side switch
		{
			OpenSwipeItem.LeftItems => "left",
			OpenSwipeItem.RightItems => "right",
			OpenSwipeItem.TopItems => "top",
			_ => "bottom",
		});
		PlatformView.Insert(0, element);
		var panel = new SwipePanel(side, items, element);

		var size = ArrangedFrame.Size;
		var horizontal = IsHorizontal(side);
		var elements = visible.Select(item => (Item: item, Element: CreateItem(panel, item))).ToList();

		if (horizontal)
		{
			var widths = elements.Select(e => ItemWidth(e.Item, e.Element, size.Height)).ToList();
			panel.Extent = Math.Min(widths.Sum(), size.Width);
			var x = side == OpenSwipeItem.LeftItems ? 0 : size.Width - panel.Extent;
			for (var i = 0; i < elements.Count; i++)
			{
				Place(elements[i].Item, elements[i].Element, new Rect(x, 0, widths[i], size.Height));
				x += widths[i];
			}
		}
		else
		{
			var width = size.Width / elements.Count;
			panel.Extent = Math.Min(elements.Max(e => ItemHeight(e.Item, e.Element, width)), size.Height);
			var y = side == OpenSwipeItem.TopItems ? 0 : size.Height - panel.Extent;
			for (var i = 0; i < elements.Count; i++)
				Place(elements[i].Item, elements[i].Element, new Rect(i * width, y, width, panel.Extent));
		}

		// Drag mode slides the panel in from the edge by its extent (maui-web.css).
		element.SetStyle("--maui-swipe-extent", WebCss.Px(panel.Extent));

		// An Execute swipe can travel past the items: the first item's color fills the rest.
		if (items.Mode == SwipeMode.Execute && visible[0] is ISwipeItemMenuItem { Background: { } fill })
			element.SetStyle("background", WebCss.Paint(fill));
		return panel;
	}

	WebElement CreateItem(SwipePanel panel, ISwipeItem item)
	{
		if (item is ISwipeItemView view)
		{
			var platform = ToPlatform(view);
			panel.Element.Append(platform);
			panel.Views.Add(platform);
			// A tap on the view itself invokes it; Buttons inside it handle their own taps.
			panel.Subscriptions.Add(platform.OnTap((_, _, _) => Invoke(panel, item)));
			return platform;
		}

		var button = new WebElement("button", "maui-swipe-item");
		button.SetAttribute("type", "button");
		button.SetAttribute("data-automation-id", string.IsNullOrEmpty(item.AutomationId) ? null : item.AutomationId);
		if (item is ISwipeItemMenuItem menu)
		{
			var gradient = WebCss.IsGradient(menu.Background);
			var paint = WebCss.Paint(menu.Background);
			button.SetStyle("background-color", gradient ? null : paint);
			button.SetStyle("background-image", gradient ? paint : null);
			// Like the native handlers, text without a TextColor contrasts with a solid background.
			var textColor = menu.TextColor
				?? (menu.Background is SolidPaint { Color: { } background } ? (background.GetLuminosity() < 0.75 ? Colors.White : Colors.Black) : null);
			button.SetStyle("color", WebCss.Color(textColor));
			if (MauiContext?.Services.GetService(typeof(IFontManager)) is WebFontManager fonts)
				fonts.Apply(button, menu.Font);
			button.SetProperty("disabled", !menu.IsEnabled);
			var text = new WebElement("span");
			text.SetText(menu.Text);
			button.Append(text);
			if (menu.Source is { } source)
				LoadIconAsync(panel, button, source).FireAndForget("SwipeItem icon");
		}
		panel.Element.Append(button);
		panel.Subscriptions.Add(button.OnTap((_, _, _) => Invoke(panel, item)));
		return button;
	}

	async Task LoadIconAsync(SwipePanel panel, WebElement button, IImageSource source)
	{
		var url = await WebImageSource.ResolveAsync(source, MauiContext?.Services.GetService(typeof(IFontManager)) as IFontManager, panel.Loading.Token);
		if (url is null)
			return;
		if (panel.Loading.IsCancellationRequested)
		{
			WebImageSource.Release(url);
			return;
		}
		panel.ImageUrls.Add(url);
		var image = new WebElement("img");
		image.SetAttribute("alt", "");
		image.SetAttribute("src", url);
		button.Insert(0, image);
	}

	// The icon size is fixed in CSS, so a button measures the same before and after its icon loads.
	static double ItemWidth(ISwipeItem item, WebElement element, double height)
		=> item is IView view
			? Math.Max(1, view.Measure(double.PositiveInfinity, height).Width)
			: Math.Max(MinItemWidth, element.Measure(double.PositiveInfinity, height).Width);

	static double ItemHeight(ISwipeItem item, WebElement element, double width)
		=> item is IView view
			? Math.Max(1, view.Measure(width, double.PositiveInfinity).Height)
			: Math.Max(MinItemHeight, element.Measure(width, double.PositiveInfinity).Height);

	static void Place(ISwipeItem item, WebElement element, Rect frame)
	{
		if (item is IView view)
		{
			view.Measure(frame.Width, frame.Height);
			view.Arrange(frame);
		}
		else
		{
			element.SetFrame(frame);
		}
	}

	bool Invoke(SwipePanel panel, ISwipeItem item)
	{
		if (item is ISwipeItemMenuItem { IsEnabled: false })
			return true;
		var behavior = panel.Items.SwipeBehaviorOnInvoked;
		item.OnInvoked();
		if (behavior != SwipeBehaviorOnInvoked.RemainOpen)
			Close(animated: true);
		return true;
	}

	sealed class SwipePanel(OpenSwipeItem side, ISwipeItems items, WebElement element) : IDisposable
	{
		public OpenSwipeItem Side { get; } = side;
		public ISwipeItems Items { get; } = items;
		public WebElement Element { get; } = element;
		public double Extent { get; set; }
		public List<IDisposable> Subscriptions { get; } = new();
		public List<WebElement> Views { get; } = new();
		public List<string> ImageUrls { get; } = new();
		public CancellationTokenSource Loading { get; } = new();

		public ISwipeItem? FirstEnabled => Items.Where(IsVisible).FirstOrDefault(i => i is not ISwipeItemMenuItem { IsEnabled: false });

		public void Dispose()
		{
			Loading.Cancel();
			foreach (var subscription in Subscriptions)
				subscription.Dispose();
			// SwipeItemViews keep their handlers; they are put back when the side opens again.
			foreach (var view in Views)
				view.Detach();
			foreach (var url in ImageUrls)
				WebImageSource.Release(url);
			Element.Detach();
		}
	}
}
