using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Web;

namespace Microsoft.Maui.Platform.Web.Handlers;

/// <summary>
/// SwipeView: a press and drag (mouse, pen or touch) slides the content aside to reveal the swipe
/// items behind it, as with <see cref="SwipeTransitionMode.Reveal"/>. Released past the threshold,
/// Reveal items stay open and Execute items invoke the first item. Open and Close work from code.
/// </summary>
/// <remarks>
/// The content sits in a surface that slides over the items. A swipeable view doesn't start text
/// selection, so a drag on it is the swipe rather than the browser's selection of the page. On touch
/// screens the browser still scrolls across the swipe axis.
/// </remarks>
public class SwipeViewHandler : ContentViewHandler
{
	public static new IPropertyMapper<IContentView, SwipeViewHandler> Mapper =
		new PropertyMapper<IContentView, SwipeViewHandler>(ContentViewHandler.Mapper)
		{
			[nameof(IContentView.Content)] = MapSwipeContent,
			[nameof(ISwipeView.LeftItems)] = MapSwipeItems,
			[nameof(ISwipeView.RightItems)] = MapSwipeItems,
			[nameof(ISwipeView.TopItems)] = MapSwipeItems,
			[nameof(ISwipeView.BottomItems)] = MapSwipeItems,
		};

	public static CommandMapper<IContentView, SwipeViewHandler> CommandMapper = new(WebElementHandler.ViewCommandMapper)
	{
		[nameof(ISwipeView.RequestOpen)] = MapRequestOpen,
		[nameof(ISwipeView.RequestClose)] = MapRequestClose,
	};

	public SwipeViewHandler() : base(Mapper, CommandMapper)
	{
	}

	protected SwipeViewHandler(IPropertyMapper mapper, CommandMapper? commandMapper = null) : base(mapper, commandMapper ?? CommandMapper)
	{
	}

	// The pointer travel before a press becomes a swipe; until then a press is a tap on the content.
	const double Slop = 8;
	const double MinItemWidth = 80;
	const double MinItemHeight = 56;
	// Without a Threshold, as on the native platforms: a Reveal swipe opens once dragged this share of
	// its items, and an Execute swipe runs its item once dragged this share of the view.
	const double RevealFraction = 0.6;
	const double ExecuteFraction = 0.6;

	enum Gesture { None, Undecided, Swiping, Ignored }

	WebElement _surface = null!;
	WebElement _actions = null!;
	WebElement? _content;
	readonly List<IDisposable> _itemSubscriptions = new();
	readonly List<string?> _iconUrls = new();
	CancellationTokenSource? _iconCts;

	SwipeDirection? _side;
	ISwipeItems? _sideItems;
	WebElement? _strip;
	double _openExtent;
	double _offset;
	Gesture _gesture;
	double _gestureStart;
	bool _swipeStarted;
	bool _horizontal = true;
	// The side a gesture swipes to, fixed once it picks one: dragging back past the closed position
	// stops there rather than switching to the other side's items.
	SwipeDirection? _gestureSide;

	protected override WebElement CreatePlatformView()
	{
		var root = new WebElement("div", "maui-swipe-view");
		_actions = new WebElement("div", "maui-swipe-actions");
		_surface = new WebElement("div", "maui-swipe-surface");
		// Over the content while the view is open: a tap there closes it, as on the native platforms,
		// instead of reaching the content.
		var shield = new WebElement("div", "maui-swipe-shield");
		_surface.Append(shield);
		root.Append(_actions);
		root.Append(_surface);
		Track(shield.On("click", () => Close(animated: true)));
		return root;
	}

	protected override void ConnectHandler(WebElement platformView)
	{
		base.ConnectHandler(platformView);
		Track(platformView.OnPan(Slop, OnPan));
	}

	protected override void DisconnectHandler(WebElement platformView)
	{
		ClearItems();
		_side = null;
		_offset = 0;
		_gesture = Gesture.None;
		base.DisconnectHandler(platformView);
	}

	public override void PlatformArrange(Rect frame)
	{
		var resized = frame.Size != ArrangedFrame.Size;
		base.PlatformArrange(frame);
		// Item extents depend on the view's size: lay an open side out again at the new size.
		if (resized && _side is { } side && _offset != 0 && _gesture != Gesture.Swiping)
		{
			ShowSide(side);
			SetAnimated(false);
			SetOffset(Sign(side) * _openExtent);
		}
	}

	public static void MapSwipeContent(SwipeViewHandler handler, IContentView view)
	{
		var content = view.PresentedContent is { } presented ? handler.ToPlatform(presented) : null;
		if (handler._content == content)
			return;
		if (handler._content is not null)
			handler._surface.Remove(handler._content);
		handler._content = content;
		if (content is not null)
			handler._surface.Insert(0, content);
		WebLayoutScheduler.Request();
	}

	public static void MapSwipeItems(SwipeViewHandler handler, IContentView view)
	{
		if (view is not ISwipeView swipe)
			return;
		var horizontal = HasItems(swipe, SwipeDirection.Right) || HasItems(swipe, SwipeDirection.Left);
		var vertical = HasItems(swipe, SwipeDirection.Down) || HasItems(swipe, SwipeDirection.Up);
		handler.PlatformView.ToggleClass("maui-swipeable", horizontal || vertical);
		// Touch screens keep scrolling across the swipe axis; along it, the drag is the swipe.
		handler.PlatformView.SetStyle("touch-action", horizontal && vertical ? "none" : horizontal ? "pan-y" : vertical ? "pan-x" : null);

		// The open side's items changed (or were replaced): show the new ones, or close if none are left.
		if (handler._side is { } side && handler._offset != 0)
		{
			if (!HasItems(swipe, side))
			{
				handler._gesture = Gesture.Ignored;
				handler.Close(animated: false);
				handler.ClearItems();
				return;
			}
			handler.ShowSide(side);
			handler.SetAnimated(false);
			handler.SetOffset(Sign(side) * (handler._gesture == Gesture.Swiping ? Math.Min(Math.Abs(handler._offset), handler.MaxExtent()) : handler._openExtent));
		}
	}

	public static void MapRequestOpen(SwipeViewHandler handler, IContentView view, object? args)
	{
		if (args is not SwipeViewOpenRequest request || view is not ISwipeView swipe)
			return;
		var side = request.OpenSwipeItem switch
		{
			OpenSwipeItem.LeftItems => SwipeDirection.Right,
			OpenSwipeItem.RightItems => SwipeDirection.Left,
			OpenSwipeItem.TopItems => SwipeDirection.Down,
			_ => SwipeDirection.Up,
		};
		if (HasItems(swipe, side))
			handler.Open(side, request.Animated);
	}

	public static void MapRequestClose(SwipeViewHandler handler, IContentView view, object? args)
		=> handler.Close(args is not SwipeViewCloseRequest { Animated: false });

	void OnPan(int kind, double dx, double dy)
	{
		if (CurrentView is not ISwipeView view)
			return;

		switch (kind)
		{
			case 1:
				_gesture = view.IsEnabled ? Gesture.Undecided : Gesture.Ignored;
				_gestureStart = _offset;
				_gestureSide = _offset != 0 ? _side : null;
				_swipeStarted = false;
				break;

			case 2:
				if (_gesture == Gesture.Undecided)
				{
					// An open view keeps its axis; otherwise the drag's dominant direction picks it.
					var horizontal = _offset != 0 ? _horizontal : Math.Abs(dx) >= Math.Abs(dy);
					var any = horizontal
						? HasItems(view, SwipeDirection.Right) || HasItems(view, SwipeDirection.Left)
						: HasItems(view, SwipeDirection.Down) || HasItems(view, SwipeDirection.Up);
					if (!any)
					{
						_gesture = Gesture.Ignored;
						break;
					}
					_gesture = Gesture.Swiping;
					if (_offset == 0)
					{
						// Build the items afresh for each swipe from closed: they may have changed.
						ClearItems();
						_side = null;
						_horizontal = horizontal;
					}
					SetAnimated(false);
				}
				if (_gesture == Gesture.Swiping)
					MoveTo(view, _gestureStart + (_horizontal ? dx : dy));
				break;

			case 3:
				if (_gesture == Gesture.Swiping)
					Settle(view);
				_gesture = Gesture.None;
				break;

			case 4:
				if (_gesture == Gesture.Swiping)
				{
					SetAnimated(true);
					SetOffset(_gestureStart);
					EndSwipe(view, _gestureStart != 0);
				}
				_gesture = Gesture.None;
				break;
		}
	}

	void MoveTo(ISwipeView view, double target)
	{
		var horizontal = _horizontal;
		SwipeDirection? direction = target > 0 ? (horizontal ? SwipeDirection.Right : SwipeDirection.Down)
			: target < 0 ? (horizontal ? SwipeDirection.Left : SwipeDirection.Up)
			: null;
		if (direction is { } d && (_gestureSide is { } locked ? d != locked : !HasItems(view, d)))
		{
			direction = null;
			target = 0;
		}
		_gestureSide ??= direction;

		if (direction is { } side)
		{
			if (side != _side || _strip is null)
				ShowSide(side);
			target = Sign(side) * Math.Min(Math.Abs(target), MaxExtent());
			if (!_swipeStarted)
			{
				_swipeStarted = true;
				view.SwipeStarted(new SwipeViewSwipeStarted(side));
			}
		}

		SetOffset(target);
		if (direction is { } changing)
			view.SwipeChanging(new SwipeViewSwipeChanging(changing, target));
	}

	void Settle(ISwipeView view)
	{
		SetAnimated(true);
		if (_side is not { } side || _offset == 0 || _sideItems is not { } items)
		{
			SetOffset(0);
			EndSwipe(view, false);
			return;
		}

		var distance = Math.Abs(_offset);
		if (items.Mode == SwipeMode.Execute)
		{
			var threshold = view.Threshold > 0 ? view.Threshold : AxisExtent * ExecuteFraction;
			if (distance >= Math.Min(threshold, MaxExtent()) && VisibleItems(items).FirstOrDefault() is { } first)
			{
				var remainOpen = items.SwipeBehaviorOnInvoked == SwipeBehaviorOnInvoked.RemainOpen;
				SetOffset(remainOpen ? Sign(side) * _openExtent : 0);
				// The swipe completed, so it ends open, as natively, even if the view then closes.
				EndSwipe(view, remainOpen, ended: true);
				if (IsItemEnabled(first))
					first.OnInvoked();
				return;
			}
		}
		else
		{
			var threshold = view.Threshold > 0 ? Math.Min(view.Threshold, _openExtent) : _openExtent * RevealFraction;
			if (distance >= threshold)
			{
				SetOffset(Sign(side) * _openExtent);
				EndSwipe(view, true);
				return;
			}
		}

		SetOffset(0);
		EndSwipe(view, false);
	}

	void EndSwipe(ISwipeView view, bool isOpen, bool? ended = null)
	{
		view.IsOpen = isOpen;
		if (_swipeStarted && _side is { } side)
			view.SwipeEnded(new SwipeViewSwipeEnded(side, ended ?? isOpen));
		_swipeStarted = false;
	}

	void Open(SwipeDirection side, bool animated)
	{
		if (Element is null || CurrentView is not ISwipeView view)
			return;
		if (side != _side || _offset == 0 || _strip is null)
			ShowSide(side);
		SetAnimated(animated);
		SetOffset(Sign(side) * _openExtent);
		view.IsOpen = true;
	}

	void Close(bool animated)
	{
		// An invoked item can remove its row (swipe to delete), disconnecting this handler.
		if (Element is null || CurrentView is not ISwipeView view)
			return;
		SetAnimated(animated);
		SetOffset(0);
		view.IsOpen = false;
	}

	void OnItemInvoked(ISwipeItem item, ISwipeItems items)
	{
		if (!IsItemEnabled(item))
			return;
		if (items.SwipeBehaviorOnInvoked != SwipeBehaviorOnInvoked.RemainOpen)
			Close(animated: true);
		item.OnInvoked();
	}

	void SetAnimated(bool animated) => PlatformView.ToggleClass("maui-swipe-dragging", !animated);

	void SetOffset(double offset)
	{
		_offset = offset;
		var horizontal = _horizontal;
		_surface.SetStyle("transform", offset == 0 ? null : horizontal ? $"translateX({WebCss.Px(offset)})" : $"translateY({WebCss.Px(offset)})");
		_strip?.SetStyle(horizontal ? "width" : "height", WebCss.Px(Math.Abs(offset)));
		PlatformView.ToggleClass("maui-swipe-open", offset != 0);
	}

	double AxisExtent => _horizontal ? ArrangedFrame.Width : ArrangedFrame.Height;

	double MaxExtent() => _sideItems?.Mode == SwipeMode.Execute ? Math.Max(_openExtent, AxisExtent) : _openExtent;

	static int Sign(SwipeDirection side) => side is SwipeDirection.Right or SwipeDirection.Down ? 1 : -1;

	static ISwipeItems? ItemsFor(ISwipeView view, SwipeDirection side) => side switch
	{
		SwipeDirection.Right => view.LeftItems,
		SwipeDirection.Left => view.RightItems,
		SwipeDirection.Down => view.TopItems,
		_ => view.BottomItems,
	};

	static IEnumerable<ISwipeItem> VisibleItems(ISwipeItems? items)
		=> items?.Where(i => i switch
		{
			ISwipeItemMenuItem menu => menu.Visibility == Visibility.Visible,
			IView v => v.Visibility == Visibility.Visible,
			_ => true,
		}) ?? [];

	static bool IsItemEnabled(ISwipeItem item) => item switch
	{
		IMenuElement menu => menu.IsEnabled,
		IView v => v.IsEnabled,
		_ => true,
	};

	static bool HasItems(ISwipeView view, SwipeDirection side) => VisibleItems(ItemsFor(view, side)).Any();

	void ClearItems()
	{
		foreach (var s in _itemSubscriptions)
			s.Dispose();
		_itemSubscriptions.Clear();
		_iconCts?.Cancel();
		_iconCts = null;
		foreach (var url in _iconUrls)
			WebImageSource.Release(url);
		_iconUrls.Clear();
		_actions.Clear();
		_strip = null;
		_sideItems = null;
		_openExtent = 0;
	}

	/// <summary>Builds the items revealed by swiping in <paramref name="side"/>.</summary>
	void ShowSide(SwipeDirection side)
	{
		ClearItems();
		_side = side;
		_horizontal = side is SwipeDirection.Left or SwipeDirection.Right;
		if (CurrentView is not ISwipeView view || ItemsFor(view, side) is not { } items)
			return;
		_sideItems = items;

		var horizontal = _horizontal;
		var execute = items.Mode == SwipeMode.Execute;
		var visible = VisibleItems(items).ToList();
		// Execute mode shows only the item a full swipe runs.
		if (execute && visible.Count > 1)
			visible.RemoveRange(1, visible.Count - 1);

		var strip = new WebElement("div", "maui-swipe-items");
		strip.SetStyle("flex-direction", "row");
		strip.SetStyle(side switch
		{
			SwipeDirection.Right => "left",
			SwipeDirection.Left => "right",
			SwipeDirection.Down => "top",
			_ => "bottom",
		}, "0");
		if (horizontal)
		{
			strip.SetStyle("top", "0");
			strip.SetStyle("bottom", "0");
			strip.SetStyle("width", "0");
			strip.SetStyle("justify-content", side == SwipeDirection.Right ? "flex-start" : "flex-end");
		}
		else
		{
			strip.SetStyle("left", "0");
			strip.SetStyle("right", "0");
			strip.SetStyle("height", "0");
			strip.SetStyle("align-items", side == SwipeDirection.Down ? "flex-start" : "flex-end");
		}
		_actions.Append(strip);
		_strip = strip;

		var size = ArrangedFrame.Size;
		var cross = horizontal ? size.Height : (visible.Count > 0 ? size.Width / visible.Count : 0);
		var cells = new List<(WebElement Cell, ISwipeItemView? View, double Extent)>();
		foreach (var item in visible)
		{
			if (item is ISwipeItemView itemView)
			{
				var cell = new WebElement("div", "maui-swipe-item maui-swipe-item-view");
				cell.Append(ToPlatform(itemView));
				var measured = itemView.Measure(horizontal ? double.PositiveInfinity : cross, horizontal ? cross : double.PositiveInfinity);
				cells.Add((cell, itemView, horizontal ? measured.Width : measured.Height));
			}
			else
			{
				var button = CreateMenuItem(item as ISwipeItemMenuItem);
				var natural = button.Measure(double.PositiveInfinity, double.PositiveInfinity);
				cells.Add((button, null, horizontal ? Math.Max(MinItemWidth, natural.Width) : Math.Max(MinItemHeight, natural.Height)));
			}

			var invoked = item;
			_itemSubscriptions.Add(cells[^1].Cell.OnTap((_, _, _) =>
			{
				OnItemInvoked(invoked, items);
				return true;
			}));
		}

		_openExtent = horizontal ? cells.Sum(c => c.Extent) : (cells.Count > 0 ? cells.Max(c => c.Extent) : 0);
		_openExtent = Math.Min(_openExtent, horizontal ? size.Width : size.Height);

		foreach (var (cell, itemView, extent) in cells)
		{
			var width = horizontal ? extent : cross;
			var height = horizontal ? cross : _openExtent;
			if (execute)
			{
				// The item stretches with the swipe.
				cell.SetStyle("flex", "1 0 auto");
				cell.SetStyle(horizontal ? "min-width" : "min-height", WebCss.Px(horizontal ? width : height));
				cell.SetStyle(horizontal ? "height" : "width", "100%");
			}
			else
			{
				cell.SetStyle("width", WebCss.Px(width));
				cell.SetStyle("height", WebCss.Px(height));
			}
			strip.Append(cell);
			itemView?.Arrange(new Rect(0, 0, width, height));
		}
	}

	WebElement CreateMenuItem(ISwipeItemMenuItem? item)
	{
		var button = new WebElement("button", "maui-swipe-item");
		button.SetAttribute("type", "button");
		if (item is null)
			return button;

		var text = (item as IText)?.Text;
		if (item.AutomationId is { Length: > 0 } automationId)
			button.SetAttribute("data-automation-id", automationId);
		button.SetAttribute("aria-label", string.IsNullOrEmpty(text) ? null : text);
		button.SetAttribute("disabled", item.IsEnabled ? null : "");
		button.SetStyle("background", WebCss.Paint(item.Background));
		// Like the native handlers, text without a TextColor contrasts with a solid background.
		var textColor = (item as ITextStyle)?.TextColor
			?? (item.Background is SolidPaint { Color: { } background } ? (background.GetLuminosity() < 0.75 ? Colors.White : Colors.Black) : null);
		button.SetStyle("color", WebCss.Color(textColor));

		if (item.Source is { } source)
		{
			var icon = new WebElement("img", "maui-swipe-item-icon");
			icon.SetAttribute("alt", "");
			button.Append(icon);
			_iconCts ??= new CancellationTokenSource();
			_ = LoadIconAsync(icon, source, _iconCts.Token);
		}
		if (!string.IsNullOrEmpty(text))
		{
			var label = new WebElement("span");
			label.SetText(text);
			button.Append(label);
		}
		return button;
	}

	async Task LoadIconAsync(WebElement icon, IImageSource source, CancellationToken token)
	{
		try
		{
			var url = await WebImageSource.ResolveAsync(source, MauiContext?.Services.GetService(typeof(IFontManager)) as IFontManager, token);
			if (token.IsCancellationRequested)
			{
				WebImageSource.Release(url);
				return;
			}
			_iconUrls.Add(url);
			icon.SetAttribute("src", url);
		}
		catch (OperationCanceledException)
		{
		}
	}
}
