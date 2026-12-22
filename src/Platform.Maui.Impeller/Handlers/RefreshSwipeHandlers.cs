using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller.Handlers;

/// <summary>
/// RefreshView's node: pull down past the threshold while the content is scrolled to the top (touch, pen or mouse
/// drag) to refresh; a spinner shows while refreshing.
/// </summary>
public class ImpellerRefreshView : ImpellerView
{
	const double Threshold = 72;
	const double MaxPull = 110;
	/// <summary>How far the content stays down while it refreshes: the spinner sits in the gap above it.</summary>
	const double RefreshingOffset = 64;
	Point _start;
	bool _pulling;
	double _pull;
	double _offset;
	int _settle;
	bool _isRefreshing;
	double _angle;
	TimeSpan _last = TimeSpan.MinValue;

	public ImpellerRefreshView()
	{
		ClipsToBounds = true;
		Add(ContentHost);
	}

	/// <summary>Holds the content: it moves down with the pull, as on the native platforms.</summary>
	public ImpellerView ContentHost { get; } = new();

	public event EventHandler? RefreshRequested;

	public Color? RefreshColor { get; set; }

	public bool IsRefreshing
	{
		get => _isRefreshing;
		set
		{
			if (_isRefreshing == value)
				return;
			_isRefreshing = value;
			_pull = 0;
			_last = TimeSpan.MinValue;
			if (value)
				RequestAnimationFrame(Spin);
			SettleTo(value ? RefreshingOffset : 0);
			Invalidate();
		}
	}

	/// <summary>How far the content is pushed down.</summary>
	double Offset
	{
		get => _offset;
		set
		{
			_offset = value;
			ContentHost.TranslationY = value;
			Invalidate();
		}
	}

	/// <summary>Eases the content to <paramref name="target"/>: back up when a pull falls short or a refresh ends.</summary>
	void SettleTo(double target)
	{
		var generation = ++_settle;
		if (Root is null || ImpellerAccessibilitySettings.ReduceMotion || _offset == target)
		{
			Offset = target;
			return;
		}
		var from = _offset;
		var start = TimeSpan.MinValue;
		RequestAnimationFrame(Step);

		void Step(TimeSpan now)
		{
			if (generation != _settle)
				return;
			if (start == TimeSpan.MinValue)
				start = now;
			var t = Math.Clamp((now - start).TotalMilliseconds / 240, 0, 1);
			Offset = from + (target - from) * (1 - Math.Pow(1 - t, 3));
			if (t < 1)
				RequestAnimationFrame(Step);
		}
	}

	void Spin(TimeSpan now)
	{
		if (!_isRefreshing || Root is null)
			return;
		if (_last != TimeSpan.MinValue)
			_angle = (_angle + (now - _last).TotalSeconds * 360) % 360;
		_last = now;
		Invalidate();
		RequestAnimationFrame(Spin);
	}

	/// <summary>A downward drag at the top of its content would pull to refresh: a scroll view inside leaves it the drag rather than overscroll.</summary>
	internal bool AcceptsPull => !_isRefreshing && IsEffectivelyEnabled;

	/// <summary>True when the scrollable content under the press is at its top (or there is none).</summary>
	bool ContentAtTop(Point windowPoint)
	{
		var hit = Root?.HitTest(Root.FromRoot(windowPoint));
		for (var v = hit; v is not null && v != this; v = v.Parent)
		{
			if (v is ImpellerScrollView scroll)
				return scroll.ScrollOffset.Y <= 0.5;
		}
		return true;
	}

	protected internal override void OnPreviewPointerPressed(ImpellerPointerEventArgs e)
	{
		_start = e.WindowPosition;
		_pulling = false;
	}

	protected internal override bool OnInterceptPointerMoved(ImpellerPointerEventArgs e)
	{
		if (_isRefreshing || !IsEffectivelyEnabled)
			return false;
		var dx = e.WindowPosition.X - _start.X;
		var dy = e.WindowPosition.Y - _start.Y;
		var wants = dy > 10 && dy > Math.Abs(dx) * 1.5 && ContentAtTop(_start);
		_pulling = wants;
		return wants;
	}

	protected override void OnPointerMoved(ImpellerPointerEventArgs e)
	{
		if (!_pulling)
			return;
		var dy = Math.Max(0, e.WindowPosition.Y - _start.Y);
		_pull = Math.Min(MaxPull, dy * 0.6);
		_settle++;
		Offset = _pull;
	}

	protected override void OnPointerReleased(ImpellerPointerEventArgs e) => EndPull();

	protected override void OnPointerCanceled(ImpellerPointerEventArgs e) => EndPull();

	void EndPull()
	{
		if (!_pulling)
			return;
		_pulling = false;
		if (_pull >= Threshold)
		{
			IsRefreshing = true;
			RefreshRequested?.Invoke(this, EventArgs.Empty);
		}
		else
		{
			_pull = 0;
			SettleTo(0);
		}
	}

	// The pull indicator (a 20-unit circle with its shadow) is centered in the gap above the content and is revealed
	// with it: clipped to the gap, so it emerges from the top edge as the content comes down.
	protected override void OnDrawOverlay(ImpellerCanvas canvas)
	{
		if (_offset <= 0)
			return;
		var save = canvas.Save();
		canvas.ClipRect(new Rect(0, 0, Width, _offset).ToRenderRect());
		var theme = ImpellerTheme.Current;
		var y = (float)(_offset / 2);
		var center = new RenderPoint((float)Width / 2, y);
		var paint = new RenderPaint { IsAntialias = true, Color = theme.Surface, ImageFilter = RenderImageFilter.CreateDropShadow(0, 2, 4, 4, new RenderColor(0, 0, 0, 0x40)) };
		canvas.DrawCircle(center, 20, paint);
		paint.ImageFilter = null;
		paint.Style = RenderPaintStyle.Stroke;
		paint.StrokeWidth = 3;
		paint.StrokeCap = RenderStrokeCap.Round;
		paint.Color = RefreshColor?.ToRender() ?? theme.Primary;
		var progress = _isRefreshing ? 0.75 : Math.Min(1, _offset / Threshold) * 0.8;
		var start = _isRefreshing ? (float)_angle : (float)(_offset * 3);
		var arc = new RenderPath();
		arc.AddArc(RenderRect.Create(center.X - 10, center.Y - 10, 20, 20), start, (float)(progress * 360));
		canvas.DrawPath(arc, paint);
		canvas.RestoreToCount(save);
	}
}

public class RefreshViewHandler : ImpellerViewHandler<IRefreshView, ImpellerRefreshView>
{
	public static IPropertyMapper<IRefreshView, RefreshViewHandler> Mapper =
		new PropertyMapper<IRefreshView, RefreshViewHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(IRefreshView.Content)] = MapContent,
			[nameof(IRefreshView.IsRefreshing)] = (h, v) => h.PlatformView.IsRefreshing = v.IsRefreshing,
			[nameof(IRefreshView.RefreshColor)] = (h, v) => h.PlatformView.RefreshColor = v.RefreshColor.SolidColor(),
		};

	public RefreshViewHandler() : base(Mapper)
	{
	}

	ImpellerView? _content;

	protected override ImpellerRefreshView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerRefreshView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.RefreshRequested += OnRefreshRequested;
	}

	protected override void DisconnectHandler(ImpellerRefreshView platformView)
	{
		platformView.RefreshRequested -= OnRefreshRequested;
		base.DisconnectHandler(platformView);
	}

	void OnRefreshRequested(object? sender, EventArgs e)
	{
		if (CurrentView is { } view)
			view.IsRefreshing = true;
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		var size = VirtualView.Content?.Measure(widthConstraint, heightConstraint) ?? Size.Zero;
		return new Size(double.IsFinite(widthConstraint) ? widthConstraint : size.Width, double.IsFinite(heightConstraint) ? heightConstraint : size.Height);
	}

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		PlatformView.ContentHost.Frame = new Rect(0, 0, frame.Width, frame.Height);
		VirtualView.Content?.Arrange(new Rect(0, 0, frame.Width, frame.Height));
	}

	static void MapContent(RefreshViewHandler handler, IRefreshView view)
	{
		var content = view.Content is { } c ? handler.ToPlatform(c) : null;
		if (handler._content == content)
			return;
		if (handler._content is not null)
			handler.PlatformView.ContentHost.Remove(handler._content);
		handler._content = content;
		if (content is not null)
			handler.PlatformView.ContentHost.Add(content);
		handler.PlatformView.InvalidateLayout();
	}
}

/// <summary>
/// SwipeView's node: drag the content sideways to reveal the left or right items behind it. Reveal mode leaves them
/// open to tap; Execute mode runs the first item once the swipe passes the threshold.
/// </summary>
public class ImpellerSwipeView : ImpellerView
{
	public sealed class Item
	{
		public string Text = "";
		public RenderImage? Icon;
		public Color? Background;
		public ImpellerView? Custom;
		public IView? CustomView;
		public double Width = 80;
		public required Action Invoke;
	}

	const double Slop = 8;
	Point _start;
	double _startOffset;
	bool _dragging;
	double _offset;
	TimeSpan _animationStart = TimeSpan.MinValue;
	double _animationFrom;
	double _animationTo;

	public ImpellerSwipeView()
	{
		ClipsToBounds = true;
		ItemsLayer = new RevealedItemsLayer(this);
		Add(ItemsLayer);
		Add(ContentHost);
	}

	/// <summary>Holds custom SwipeItemViews; they show only in the revealed strip, like the drawn items.</summary>
	public ImpellerView ItemsLayer { get; }
	public ImpellerView ContentHost { get; } = new();

	public IReadOnlyList<Item> LeftItems { get; set; } = [];
	public IReadOnlyList<Item> RightItems { get; set; } = [];
	public bool LeftExecutes { get; set; }
	public bool RightExecutes { get; set; }
	public double Threshold { get; set; }

	/// <summary>
	/// <see cref="SwipeTransitionMode.Drag"/> attaches the items to the content's edge, so they slide in with it;
	/// <see cref="SwipeTransitionMode.Reveal"/> (the default) leaves them in place and uncovers them as the content moves away.
	/// </summary>
	public SwipeTransitionMode TransitionMode
	{
		get => _transitionMode;
		set
		{
			_transitionMode = value;
			ItemsLayer.Invalidate();
			Invalidate();
		}
	}

	SwipeTransitionMode _transitionMode;

	public event EventHandler<bool>? OpenChanged;

	/// <summary>How far the content is moved: positive reveals the left items.</summary>
	public double Offset
	{
		get => _offset;
		internal set
		{
			_offset = value;
			ContentHost.TranslationX = value;
			ItemsLayer.Invalidate();
			Invalidate();
		}
	}

	double LeftWidth => LeftItems.Sum(i => i.Width);
	double RightWidth => RightItems.Sum(i => i.Width);

	// Assistive technology can't swipe a row open: its items are the row's custom actions instead (VoiceOver's
	// Actions rotor, TalkBack's actions menu), and the row reads as one item with its content's texts.

	IReadOnlyList<Item> AllItems => [.. LeftItems, .. RightItems];

	protected internal override bool SemanticMergesDescendants => LeftItems.Count + RightItems.Count > 0;

	protected internal override void AddSemanticCustomActions(List<ImpellerSemanticCustomAction> actions)
		=> actions.AddRange(AllItems.Select((item, i) => new ImpellerSemanticCustomAction(i, item.Text)));

	protected internal override bool OnSemanticCustomAction(int id)
	{
		var items = AllItems;
		if (id < 0 || id >= items.Count)
			return false;
		Close(animated: false);
		items[id].Invoke();
		return true;
	}

	public void Open(bool left, bool animated = true) => AnimateTo(left ? LeftWidth : -RightWidth, animated);

	public void Close(bool animated = true) => AnimateTo(0, animated);

	void AnimateTo(double target, bool animated)
	{
		var wasOpen = _offset != 0;
		if (!animated || Root is null || ImpellerAccessibilitySettings.ReduceMotion)
		{
			Offset = target;
			NotifyOpen(wasOpen);
			return;
		}
		_animationFrom = _offset;
		_animationTo = target;
		_animationStart = TimeSpan.MinValue;
		RequestAnimationFrame(Step);

		void Step(TimeSpan now)
		{
			if (_animationStart == TimeSpan.MinValue)
				_animationStart = now;
			var t = Math.Clamp((now - _animationStart).TotalMilliseconds / 180, 0, 1);
			Offset = _animationFrom + (_animationTo - _animationFrom) * (1 - Math.Pow(1 - t, 3));
			if (t < 1)
				RequestAnimationFrame(Step);
			else
				NotifyOpen(wasOpen);
		}
	}

	void NotifyOpen(bool wasOpen)
	{
		var open = _offset != 0;
		if (open != wasOpen)
			OpenChanged?.Invoke(this, open);
	}

	protected internal override void OnPreviewPointerPressed(ImpellerPointerEventArgs e)
	{
		_start = e.WindowPosition;
		_startOffset = _offset;
		_dragging = false;
	}

	protected internal override bool OnInterceptPointerMoved(ImpellerPointerEventArgs e)
	{
		if (_dragging || !IsEffectivelyEnabled)
			return false;
		var dx = e.WindowPosition.X - _start.X;
		var dy = e.WindowPosition.Y - _start.Y;
		var wants = Math.Abs(dx) > Slop && Math.Abs(dx) > Math.Abs(dy) * 1.5
			&& ((dx > 0 && (LeftItems.Count > 0 || _offset < 0)) || (dx < 0 && (RightItems.Count > 0 || _offset > 0)));
		_dragging = wants;
		return wants;
	}

	protected override void OnPointerMoved(ImpellerPointerEventArgs e)
	{
		if (!_dragging)
			return;
		var dx = e.WindowPosition.X - _start.X;
		var max = LeftItems.Count > 0 ? (LeftExecutes ? Width : LeftWidth * 1.2) : 0;
		var min = RightItems.Count > 0 ? -(RightExecutes ? Width : RightWidth * 1.2) : 0;
		Offset = Math.Clamp(_startOffset + dx, min, max);
	}

	protected override void OnPointerReleased(ImpellerPointerEventArgs e)
	{
		if (!_dragging)
		{
			// A tap on open content closes it.
			if (_offset != 0 && e.Position.X >= 0)
				Close();
			return;
		}
		_dragging = false;
		var threshold = Threshold > 0 ? Threshold : Width * 0.4;
		if (_offset > 0)
		{
			if (LeftExecutes && _offset >= threshold && LeftItems.Count > 0)
			{
				Close();
				LeftItems[0].Invoke();
			}
			else
			{
				AnimateTo(_offset > LeftWidth / 2 ? LeftWidth : 0, true);
			}
		}
		else if (_offset < 0)
		{
			if (RightExecutes && -_offset >= threshold && RightItems.Count > 0)
			{
				Close();
				RightItems[0].Invoke();
			}
			else
			{
				AnimateTo(-_offset > RightWidth / 2 ? -RightWidth : 0, true);
			}
		}
	}

	protected override void OnPointerCanceled(ImpellerPointerEventArgs e)
	{
		_dragging = false;
		AnimateTo(0, true);
	}

	protected override void OnPointerPressed(ImpellerPointerEventArgs e)
	{
		// A press on a revealed item invokes it.
		var item = ItemAt(e.Position);
		if (item is not null && item.Custom is null)
		{
			e.Handled = true;
			Close();
			item.Invoke();
		}
	}

	protected override bool HitTestSelf(Point point) => _offset != 0;

	/// <summary>
	/// The strip the content has moved away from: the items show only there, so they are uncovered as the content
	/// slides, even when the content has no background of its own.
	/// </summary>
	Rect RevealedBounds => _offset > 0 ? new Rect(0, 0, Math.Min(_offset, Width), Height)
		: _offset < 0 ? new Rect(Math.Max(0, Width + _offset), 0, Math.Min(-_offset, Width), Height)
		: Rect.Zero;

	sealed class RevealedItemsLayer(ImpellerSwipeView owner) : ImpellerView
	{
		protected override void ClipChildren(ImpellerCanvas canvas) => canvas.ClipRect(owner.RevealedBounds.ToRenderRect());

		protected override Rect? ChildClipBounds => owner.RevealedBounds;
	}

	/// <summary>
	/// The revealed items' rectangles: left items from the left edge, right items from the right edge (Reveal), or
	/// against the content's edge, moving with it (Drag). Past the items' width they stretch to fill the strip.
	/// </summary>
	internal IEnumerable<(Item Item, Rect Bounds)> ItemBounds()
	{
		var drag = _transitionMode == SwipeTransitionMode.Drag;
		if (_offset > 0)
		{
			var scale = Math.Max(1, _offset / Math.Max(1, LeftWidth));
			var x = drag ? _offset - LeftWidth * scale : 0.0;
			foreach (var item in LeftItems)
			{
				var w = item.Width * scale;
				yield return (item, new Rect(x, 0, w, Height));
				x += w;
			}
		}
		else if (_offset < 0)
		{
			var scale = Math.Max(1, -_offset / Math.Max(1, RightWidth));
			var x = drag ? Width + _offset + RightWidth * scale : Width;
			foreach (var item in RightItems)
			{
				var w = item.Width * scale;
				x -= w;
				yield return (item, new Rect(x, 0, w, Height));
			}
		}
	}

	Item? ItemAt(Point p)
	{
		var contentLeft = _offset;
		var contentRight = Width + _offset;
		if (p.X >= contentLeft && p.X <= contentRight)
			return null;
		return ItemBounds().FirstOrDefault(l => l.Bounds.Contains(p)).Item;
	}

	/// <summary>Places custom SwipeItemViews (MAUI views) where they're revealed.</summary>
	public void ArrangeCustomItems()
	{
		foreach (var item in LeftItems.Concat(RightItems).Where(i => i.CustomView is not null))
		{
			var bounds = ItemBounds().FirstOrDefault(l => l.Item == item).Bounds;
			item.Custom!.IsVisible = bounds.Width > 0;
			if (bounds.Width > 0)
			{
				item.CustomView!.Measure(bounds.Width, bounds.Height);
				item.CustomView.Arrange(bounds);
			}
		}
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		if (_offset == 0)
			return;
		var theme = ImpellerTheme.Current;
		var paint = new RenderPaint { IsAntialias = true };
		var save = canvas.Save();
		canvas.ClipRect(RevealedBounds.ToRenderRect());
		foreach (var (item, bounds) in ItemBounds().Where(l => l.Item.Custom is null))
		{
			paint.Color = item.Background?.ToRender() ?? theme.Primary;
			canvas.DrawRect(bounds.ToRenderRect(), paint);
			var textColor = item.Background is { } bg && bg.GetLuminosity() > 0.6 ? RenderColors.Black : RenderColors.White;
			var text = new TextLayout(item.Text, new TextStyle { FontSize = 13, FontWeight = 600, Color = textColor }, new TextLayoutOptions { LineBreakMode = LineBreakMode.TailTruncation, MaxWidth = (float)bounds.Width - 8, Alignment = TextAlignment.Center });
			var iconHeight = item.Icon is null ? 0 : 22.0;
			var total = iconHeight + (iconHeight > 0 && item.Text.Length > 0 ? 4 : 0) + text.Size.Height;
			var y = bounds.Center.Y - total / 2;
			if (item.Icon is { } icon)
			{
				var rect = ImpellerImages.AspectRect(Aspect.AspectFit, new Size(icon.Width, icon.Height), new Rect(bounds.Center.X - 11, y, 22, 22));
				canvas.DrawImage(icon, rect.ToRenderRect(), new RenderSamplingOptions(RenderFilterMode.Linear, RenderMipmapMode.Linear), null);
				y += iconHeight + 4;
			}
			text.Draw(canvas, (float)bounds.X + 4, (float)y, (float)bounds.Width - 8);
		}
		canvas.RestoreToCount(save);
		ArrangeCustomItems();
	}
}

public class SwipeViewHandler : ImpellerViewHandler<ISwipeView, ImpellerSwipeView>
{
	public static IPropertyMapper<ISwipeView, SwipeViewHandler> Mapper =
		new PropertyMapper<ISwipeView, SwipeViewHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(ISwipeView.Content)] = MapContent,
			[nameof(ISwipeView.LeftItems)] = MapItems,
			[nameof(ISwipeView.RightItems)] = MapItems,
			[nameof(ISwipeView.Threshold)] = (h, v) => h.PlatformView.Threshold = v.Threshold,
			[nameof(ISwipeView.SwipeTransitionMode)] = (h, v) => h.PlatformView.TransitionMode = Microsoft.Maui.Platform.Swipe.SwipeTransitions.Resolve(v),
		};

	public static CommandMapper<ISwipeView, SwipeViewHandler> CommandMapper = new(ImpellerViewHandler.ViewCommandMapper)
	{
		[nameof(ISwipeView.RequestOpen)] = (h, _, args) =>
		{
			if (args is SwipeViewOpenRequest request)
				h.PlatformView.Open(request.OpenSwipeItem == OpenSwipeItem.LeftItems, request.Animated);
		},
		[nameof(ISwipeView.RequestClose)] = (h, _, args) => h.PlatformView.Close((args as SwipeViewCloseRequest)?.Animated ?? true),
	};

	public SwipeViewHandler() : base(Mapper, CommandMapper)
	{
	}

	ImpellerView? _content;
	readonly List<ImpellerView> _customNodes = new();

	protected override ImpellerSwipeView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerSwipeView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.OpenChanged += OnOpenChanged;
	}

	protected override void DisconnectHandler(ImpellerSwipeView platformView)
	{
		platformView.OpenChanged -= OnOpenChanged;
		base.DisconnectHandler(platformView);
	}

	void OnOpenChanged(object? sender, bool open)
	{
		if (CurrentView is { } view)
			view.IsOpen = open;
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		var size = VirtualView.PresentedContent?.Measure(widthConstraint, heightConstraint) ?? Size.Zero;
		return new Size(double.IsFinite(widthConstraint) ? widthConstraint : size.Width, size.Height);
	}

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		PlatformView.ItemsLayer.Frame = new Rect(0, 0, frame.Width, frame.Height);
		PlatformView.ContentHost.Frame = new Rect(0, 0, frame.Width, frame.Height);
		VirtualView.PresentedContent?.Arrange(new Rect(0, 0, frame.Width, frame.Height));
		PlatformView.ArrangeCustomItems();
	}

	static void MapContent(SwipeViewHandler handler, ISwipeView view)
	{
		var content = view.PresentedContent is { } c ? handler.ToPlatform(c) : null;
		if (handler._content == content)
			return;
		if (handler._content is not null)
			handler.PlatformView.ContentHost.Remove(handler._content);
		handler._content = content;
		if (content is not null)
			handler.PlatformView.ContentHost.Add(content);
		handler.PlatformView.InvalidateLayout();
	}

	static void MapItems(SwipeViewHandler handler, ISwipeView view)
	{
		foreach (var node in handler._customNodes)
			handler.PlatformView.ItemsLayer.Remove(node);
		handler._customNodes.Clear();
		handler.PlatformView.LeftItems = handler.Items(view.LeftItems);
		handler.PlatformView.RightItems = handler.Items(view.RightItems);
		handler.PlatformView.LeftExecutes = view.LeftItems?.Mode == SwipeMode.Execute;
		handler.PlatformView.RightExecutes = view.RightItems?.Mode == SwipeMode.Execute;
		handler.PlatformView.InvalidateLayout();
	}

	List<ImpellerSwipeView.Item> Items(ISwipeItems? items)
	{
		var result = new List<ImpellerSwipeView.Item>();
		if (items is null)
			return result;
		foreach (var item in items)
		{
			var captured = item;
			if (item is ISwipeItemView custom && MauiContext is not null)
			{
				var node = ToPlatform(custom);
				node.IsVisible = false;
				PlatformView.ItemsLayer.Add(node);
				_customNodes.Add(node);
				var size = custom.Measure(double.PositiveInfinity, double.PositiveInfinity);
				result.Add(new ImpellerSwipeView.Item { Custom = node, CustomView = custom, Width = Math.Max(60, size.Width), Invoke = () => captured.OnInvoked() });
			}
			else if (item is ISwipeItemMenuItem menu)
			{
				var entry = new ImpellerSwipeView.Item { Text = menu.Text ?? "", Background = menu.Background.SolidColor(), Invoke = () => captured.OnInvoked() };
				if (menu.Source is { } source)
					_ = LoadIconAsync(entry, source);
				result.Add(entry);
			}
		}
		return result;
	}

	async Task LoadIconAsync(ImpellerSwipeView.Item item, IImageSource source)
	{
		var (image, _) = await ImpellerImages.LoadAsync(source);
		item.Icon = image;
		PlatformView.Invalidate();
	}
}
