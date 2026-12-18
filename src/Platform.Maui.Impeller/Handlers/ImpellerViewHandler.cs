using Microsoft.Maui.Dispatching;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Layouts;
using MauiControls = Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Measure;

namespace Microsoft.Maui.Platform.Impeller.Handlers;

/// <summary>Implemented by every Impeller handler so shared mappers can reach the node.</summary>
public interface IImpellerViewHandler : IViewHandler
{
	ImpellerView? Node { get; }

	/// <summary>Discards cached measurements after a change that affects natural size.</summary>
	void InvalidateNativeMeasure();
}

/// <summary>Mappers shared by all Impeller handlers for the common <see cref="IView"/> properties.</summary>
public static class ImpellerViewHandler
{
	/// <summary>
	/// Narrows measure constraints to a view's explicit size and maximum, so wrapping content measures against the
	/// size it will get (as Android's measure specs do).
	/// </summary>
	public static (double Width, double Height) ConstrainToView(IView view, double widthConstraint, double heightConstraint)
	{
		var width = Primitives.Dimension.IsExplicitSet(view.Width) ? Math.Min(view.Width, widthConstraint) : widthConstraint;
		var height = Primitives.Dimension.IsExplicitSet(view.Height) ? Math.Min(view.Height, heightConstraint) : heightConstraint;
		return (Math.Min(width, view.MaximumWidth), Math.Min(height, view.MaximumHeight));
	}

	public static IPropertyMapper<IView, IViewHandler> ViewMapper = new PropertyMapper<IView, IViewHandler>(ViewHandler.ViewMapper)
	{
		[nameof(IView.Background)] = MapBackground,
		[nameof(IView.Opacity)] = MapOpacity,
		[nameof(IView.Visibility)] = MapVisibility,
		[nameof(IView.IsEnabled)] = MapIsEnabled,
		[nameof(IView.Semantics)] = MapSemantics,
		// The older AutomationProperties (attached properties: Controls raises them by name).
		["Name"] = MapSemantics,
		["HelpText"] = MapSemantics,
		["LabeledBy"] = MapSemantics,
		["IsInAccessibleTree"] = MapSemantics,
		["ExcludedWithChildren"] = MapSemantics,
		// The backend's own accessibility attached properties (ImpellerSemanticProperties).
		["ImpellerLiveSetting"] = MapSemantics,
		["ImpellerLandmark"] = MapSemantics,
		["ImpellerSemanticRole"] = MapSemantics,
		["ImpellerIsExpanded"] = MapSemantics,
		["ImpellerIsRequired"] = MapSemantics,
		["ImpellerErrorText"] = MapSemantics,
		// Keyboard Tab order (ImpellerSemanticProperties.TabIndex / IsTabStop: MAUI 11 has no TabIndex of its own).
		["ImpellerTabIndex"] = MapTabOrder,
		["ImpellerIsTabStop"] = MapTabOrder,
		// The drawn frame of a text field or picker (ImpellerViewProperties.ShowFrame).
		["ImpellerShowFrame"] = MapShowFrame,
		// Overscroll of a ScrollView or an items view (CollectionView, CarouselView) (ImpellerViewProperties.Bounces).
		["ImpellerBounces"] = MapBounces,
		[nameof(IView.AutomationId)] = MapAutomationId,
		[nameof(IView.Shadow)] = MapShadow,
		[nameof(IView.InputTransparent)] = MapInputTransparent,
		[nameof(IView.Clip)] = MapClip,
		[nameof(IView.FlowDirection)] = MapFlowDirection,
		[nameof(IView.ZIndex)] = MapZIndex,
		[nameof(IView.TranslationX)] = MapTransform,
		[nameof(IView.TranslationY)] = MapTransform,
		[nameof(IView.Scale)] = MapTransform,
		[nameof(IView.ScaleX)] = MapTransform,
		[nameof(IView.ScaleY)] = MapTransform,
		[nameof(IView.Rotation)] = MapTransform,
		[nameof(IView.RotationX)] = MapTransform,
		[nameof(IView.RotationY)] = MapTransform,
		[nameof(IView.AnchorX)] = MapTransform,
		[nameof(IView.AnchorY)] = MapTransform,
		[nameof(IContextFlyoutElement.ContextFlyout)] = MapPointerExtras,
		[nameof(IToolTipElement.ToolTip)] = MapPointerExtras,
		// Sizes are resolved by the cross-platform layout; nothing to push to the node.
		[nameof(IView.Width)] = MapSize,
		[nameof(IView.Height)] = MapSize,
		[nameof(IView.MinimumWidth)] = MapSize,
		[nameof(IView.MinimumHeight)] = MapSize,
		[nameof(IView.MaximumWidth)] = MapSize,
		[nameof(IView.MaximumHeight)] = MapSize,
	};

	public static CommandMapper<IView, IViewHandler> ViewCommandMapper = new(ViewHandler.ViewCommandMapper)
	{
		[nameof(IView.InvalidateMeasure)] = MapInvalidateMeasure,
		[nameof(IView.Focus)] = MapFocus,
		[nameof(IView.Unfocus)] = MapUnfocus,
		// Not raised by MAUI today (its SetSemanticFocus wants a native view); here for a handler-based path.
		["SetSemanticFocus"] = MapSetSemanticFocus,
	};

	public static void MapSetSemanticFocus(IViewHandler handler, IView view, object? args)
	{
		if (Node(handler) is { Root: { } root } node)
			root.RequestSemanticFocus(node);
	}

	public static void MapTabOrder(IViewHandler handler, IView view)
	{
		if (Node(handler) is not { } node || view is not BindableObject bindable)
			return;
		node.TabIndex = ImpellerSemanticProperties.GetTabIndex(bindable);
		node.IsTabStop = ImpellerSemanticProperties.GetIsTabStop(bindable);
	}

	public static void MapShowFrame(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node && view is MauiControls.BindableObject bindable)
			ImpellerViewProperties.ApplyShowFrame(bindable, node);
	}

	public static void MapBounces(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node && view is MauiControls.BindableObject bindable)
			ImpellerViewProperties.ApplyBounces(bindable, node);
	}

	// A handler of another type (a library's own, implementing an interface its control casts its Handler to) hosts
	// one of this backend's nodes as its platform view: see ConnectNode.
	static ImpellerView? Node(IViewHandler handler) => (handler as IImpellerViewHandler)?.Node ?? handler.PlatformView as ImpellerView;

	/// <summary>
	/// Wires <paramref name="node"/> to <paramref name="view"/> as this backend's own handlers do (the node's view, focus,
	/// gesture recognizers), for a handler that isn't one of them but hosts one of its nodes as its platform view and
	/// chains <see cref="ViewMapper"/>. Dispose the result when the handler disconnects.
	/// </summary>
	public static IDisposable ConnectNode(IView view, ImpellerView node)
	{
		node.VirtualView = view;
		return new NodeConnection(view, node);
	}

	sealed class NodeConnection : IDisposable
	{
		readonly IView _view;
		readonly ImpellerView _node;
		ImpellerGestureManager? _gestures;

		public NodeConnection(IView view, ImpellerView node)
		{
			_view = view;
			_node = node;
			if (view is MauiControls.VisualElement)
				node.FocusChanged += OnFocusChanged;
			if (view is MauiControls.View controlsView)
				_gestures = new ImpellerGestureManager(controlsView, node);
		}

		void OnFocusChanged(object? sender, bool focused)
		{
			if (_view.IsFocused != focused)
				_view.IsFocused = focused;
		}

		public void Dispose()
		{
			_node.FocusChanged -= OnFocusChanged;
			_gestures?.Dispose();
			_gestures = null;
			_node.VirtualView = null;
		}
	}

	public static void MapBackground(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node)
			node.Background = view.Background;
	}

	public static void MapOpacity(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node)
			node.Opacity = Math.Clamp(view.Opacity, 0, 1);
	}

	public static void MapVisibility(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node)
			node.IsVisible = view.Visibility == Visibility.Visible;
	}

	public static void MapIsEnabled(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node)
			node.IsEnabled = view.IsEnabled;
	}

	public static void MapSemantics(IViewHandler handler, IView view)
	{
		if (Node(handler) is not { } node)
			return;
		var semantics = node.Semantics;
		semantics.Description = view.Semantics?.Description;
		semantics.Hint = view.Semantics?.Hint;
		semantics.HeadingLevel = (int)(view.Semantics?.HeadingLevel ?? SemanticHeadingLevel.None);
		semantics.IsHidden = false;
		semantics.IsExcluded = false;
		semantics.LabeledBy = null;
		if (view is not Microsoft.Maui.Controls.BindableObject bindable)
			return;
#pragma warning disable CS0618 // Name, HelpText and LabeledBy are obsolete but still honored on every MAUI platform.
		semantics.Description ??= Microsoft.Maui.Controls.AutomationProperties.GetName(bindable);
		semantics.Hint ??= Microsoft.Maui.Controls.AutomationProperties.GetHelpText(bindable);
		var labeledBy = Microsoft.Maui.Controls.AutomationProperties.GetLabeledBy(bindable);
#pragma warning restore CS0618
		if (labeledBy is not null)
			semantics.LabeledBy = () => labeledBy.Handler?.PlatformView as ImpellerView;
		semantics.IsHidden = Microsoft.Maui.Controls.AutomationProperties.GetIsInAccessibleTree(bindable) == false;
		semantics.IsExcluded = Microsoft.Maui.Controls.AutomationProperties.GetExcludedWithChildren(bindable) == true;
		semantics.LiveSetting = ImpellerSemanticProperties.GetLiveSetting(bindable);
		semantics.Landmark = ImpellerSemanticProperties.GetLandmark(bindable) is var landmark && landmark != ImpellerLandmark.None ? landmark : semantics.Landmark;
		semantics.RoleOverride = ImpellerSemanticProperties.GetRole(bindable);
		semantics.Expanded = ImpellerSemanticProperties.GetIsExpanded(bindable);
		semantics.IsRequired = ImpellerSemanticProperties.GetIsRequired(bindable);
		semantics.ErrorText = ImpellerSemanticProperties.GetErrorText(bindable);
	}

	public static void MapAutomationId(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node)
			node.AutomationId = view.AutomationId;
	}

	public static void MapShadow(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node)
			node.Shadow = view.Shadow;
	}

	public static void MapInputTransparent(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node)
			node.InputTransparent = view.InputTransparent;
	}

	public static void MapClip(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node)
			node.Clip = view.Clip;
	}

	public static void MapFlowDirection(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node)
			node.FlowDirection = view.FlowDirection;
	}

	public static void MapZIndex(IViewHandler handler, IView view)
	{
		if (Node(handler) is { } node)
			node.ZIndex = view.ZIndex;
	}

	public static void MapTransform(IViewHandler handler, IView view)
	{
		if (Node(handler) is not { } node)
			return;
		node.TranslationX = view.TranslationX;
		node.TranslationY = view.TranslationY;
		node.ScaleX = view.Scale * view.ScaleX;
		node.ScaleY = view.Scale * view.ScaleY;
		node.Rotation = view.Rotation;
		node.AnchorX = view.AnchorX;
		node.AnchorY = view.AnchorY;
	}

	static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ImpellerView, ImpellerPointerExtras> Extras = new();

	/// <summary>FlyoutBase.ContextFlyout (right click or long press) and ToolTipProperties.Text (hover).</summary>
	public static void MapPointerExtras(IViewHandler handler, IView view)
	{
		if (Node(handler) is not { } node)
			return;
		var menu = (view as IContextFlyoutElement)?.ContextFlyout as IMenuFlyout;
		var tip = (view as IToolTipElement)?.ToolTip?.Content?.ToString();
		node.Semantics.HasContextMenu = menu is not null;
		// The menu's entries are custom actions too (VoiceOver's Actions rotor, TalkBack's actions menu, UIA).
		node.Semantics.ContextActions = menu is null ? [] : menu.OfType<IMenuFlyoutItem>()
			.Where(i => i.IsEnabled && i is not IMenuFlyoutSubItem && !string.IsNullOrEmpty(i.Text))
			.Select(i => (i.Text, (Action)i.Clicked))
			.ToArray();
		if (menu is null && string.IsNullOrEmpty(tip))
		{
			if (Extras.TryGetValue(node, out var existing))
			{
				existing.Dispose();
				Extras.Remove(node);
			}
			return;
		}
		var extras = Extras.GetValue(node, static n => new ImpellerPointerExtras(n));
		extras.Menu = menu;
		extras.ToolTip = tip;
	}

	static void MapSize(IViewHandler handler, IView view) => (handler as IImpellerViewHandler)?.InvalidateNativeMeasure();

	public static void MapInvalidateMeasure(IViewHandler handler, IView view, object? args)
	{
		(handler as IImpellerViewHandler)?.InvalidateNativeMeasure();
		Node(handler)?.InvalidateLayout();
	}

	public static void MapFocus(IViewHandler handler, IView view, object? args)
	{
		var node = Node(handler);
		node?.Root?.Focus(node);
		if (args is FocusRequest request)
			request.TrySetResult(node?.IsFocused ?? false);
	}

	public static void MapUnfocus(IViewHandler handler, IView view, object? args)
	{
		if (Node(handler) is { IsFocused: true } node)
			node.Root?.Focus(null);
	}
}

/// <summary>
/// Base class for handlers whose platform view is a <see cref="ImpellerView"/>. MAUI's cross-platform layout computes
/// every frame; this class measures the node's natural content and applies frames.
/// </summary>
public abstract class ImpellerViewHandler<TVirtualView, TPlatformView> : ViewHandler<TVirtualView, TPlatformView>, IImpellerViewHandler
	where TVirtualView : class, IView
	where TPlatformView : ImpellerView
{
	readonly (double W, double H, Size Size)[] _measureCache = new (double, double, Size)[2];
	int _measureCacheCount;
	int _fontGeneration = -1;
	ImpellerGestureManager? _gestures;
	readonly IPropertyMapper _propertyMapper;

	protected ImpellerViewHandler(IPropertyMapper mapper, CommandMapper? commandMapper = null)
		: base(mapper, commandMapper ?? ImpellerViewHandler.ViewCommandMapper)
	{
		_propertyMapper = mapper;
	}

	public ImpellerView? Node => ((IElementHandler)this).PlatformView as ImpellerView;

	/// <summary>The virtual view, or null once the handler has been disconnected.</summary>
	protected TVirtualView? CurrentView => ((IElementHandler)this).VirtualView as TVirtualView;

	public override void SetVirtualView(IView view)
	{
		InvalidateNativeMeasure();
		base.SetVirtualView(view);
	}

	public override void UpdateValue(string property)
	{
		InvalidateNativeMeasure();
		base.UpdateValue(property);
		// Mapped properties often land in plain node properties that don't invalidate (colors, strokes): repaint the
		// node so a partial frame shows the change. Properties nothing maps (IsPointerOver, IsFocused) damage nothing.
		if (_propertyMapper.GetProperty(property) is not null)
			(PlatformView as ImpellerView)?.Invalidate();
	}

	public void InvalidateNativeMeasure() => _measureCacheCount = 0;

	protected override void ConnectHandler(TPlatformView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.VirtualView = VirtualView;
		if (VirtualView is MauiControls.VisualElement)
			platformView.FocusChanged += OnNodeFocusChanged;
		// The PointerOver visual state comes through the view's gesture manager: MAUI's own PointerGestureRecognizer
		// for it sets VisualElement.IsPointerOver and changes the state, keeping Selected, Disabled and Focused right.
		if (VirtualView is MauiControls.View view)
			_gestures = new ImpellerGestureManager(view, platformView);
	}

	protected override void DisconnectHandler(TPlatformView platformView)
	{
		platformView.FocusChanged -= OnNodeFocusChanged;
		_gestures?.Dispose();
		_gestures = null;
		platformView.VirtualView = null;
		base.DisconnectHandler(platformView);
	}

	void OnNodeFocusChanged(object? sender, bool focused)
	{
		if (CurrentView is { } view && view.IsFocused != focused)
			view.IsFocused = focused;
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		var view = VirtualView;
		if (view is null || Node is null)
			return Size.Zero;

		var (wc, hc) = ImpellerViewHandler.ConstrainToView(view, widthConstraint, heightConstraint);
		var native = MeasureCached(wc, hc);

		return new Size(
			HandlerSize.Resolve(widthConstraint, view.Width, native.Width, view.MinimumWidth, view.MaximumWidth),
			HandlerSize.Resolve(heightConstraint, view.Height, native.Height, view.MinimumHeight, view.MaximumHeight));
	}

	Size MeasureCached(double widthConstraint, double heightConstraint)
	{
		if (_fontGeneration != ImpellerFonts.Generation)
		{
			_fontGeneration = ImpellerFonts.Generation;
			_measureCacheCount = 0;
		}

		for (var i = 0; i < _measureCacheCount; i++)
		{
			var entry = _measureCache[i];
			if (entry.W.Equals(widthConstraint) && entry.H.Equals(heightConstraint))
				return entry.Size;
		}

		var size = MeasureNative(widthConstraint, heightConstraint);
		_measureCache[1] = _measureCache[0];
		_measureCache[0] = (widthConstraint, heightConstraint, size);
		_measureCacheCount = Math.Min(_measureCacheCount + 1, _measureCache.Length);
		return size;
	}

	/// <summary>The node's natural size. Override for controls with a fixed or computed size.</summary>
	protected virtual Size MeasureNative(double widthConstraint, double heightConstraint)
		=> PlatformView.Measure(widthConstraint, heightConstraint);

	public override void PlatformArrange(Rect frame)
	{
		ArrangedFrame = frame;
		PlatformView.Frame = frame;
	}

	/// <summary>The last frame applied by <see cref="PlatformArrange"/>.</summary>
	protected Rect ArrangedFrame { get; private set; }

	/// <summary>Converts a child view to its node.</summary>
	protected ImpellerView ToPlatform(IElement view)
	{
		_ = MauiContext ?? throw new InvalidOperationException("MauiContext not set.");
		return (ImpellerView)Microsoft.Maui.Platform.ElementExtensions.ToPlatform(view, MauiContext);
	}

	/// <summary>The font manager, for sizes the app leaves unset.</summary>
	protected IFontManager? FontManager => MauiContext?.Services.GetService<IFontManager>();
}

/// <summary>A node's context menu and tooltip: right click (or a touch long press) opens the menu; hovering shows the tip.</summary>
internal sealed class ImpellerPointerExtras : IDisposable
{
	readonly ImpellerView _node;
	IDispatcherTimer? _timer;
	Point _pointer;
	bool _longPressArmed;
	int _pressGeneration;
	Controls.ImpellerToolTip? _shown;

	public ImpellerPointerExtras(ImpellerView node)
	{
		_node = node;
		node.HandlesInput = true;
		node.PointerPressed += OnPressed;
		node.PointerReleased += OnReleased;
		node.PointerMoved += OnMoved;
		node.PointerEntered += OnEntered;
		node.PointerExited += OnExited;
		node.PointerCanceled += OnCanceled;
	}

	public IMenuFlyout? Menu { get; set; }
	public string? ToolTip { get; set; }

	void OnPressed(object? sender, ImpellerPointerEventArgs e)
	{
		HideTip();
		if (Menu is null)
			return;
		if (e.Buttons.HasFlag(ImpellerPointerButtons.Secondary))
		{
			e.Handled = true;
			return;
		}
		if (e.Device == ImpellerPointerDevice.Touch)
		{
			_pointer = e.WindowPosition;
			_longPressArmed = true;
			// The press is seldom this view's own (the view under the finger, or an ancestor handling taps, captures
			// it), so its release, its cancel and a scroll view taking it over may never reach this view: the root
			// says when it ends, whoever has it, and the long press stands down then.
			var generation = ++_pressGeneration;
			_node.Root?.WatchPointerEnd(e.PointerId, () =>
			{
				if (generation != _pressGeneration || !_longPressArmed)
					return;
				_longPressArmed = false;
				_timer?.Stop();
			});
			Start(TimeSpan.FromMilliseconds(550), () =>
			{
				if (_longPressArmed)
					ShowMenu(_pointer);
			});
		}
	}

	void OnReleased(object? sender, ImpellerPointerEventArgs e)
	{
		_longPressArmed = false;
		_timer?.Stop();
		if (Menu is not null && e.Buttons.HasFlag(ImpellerPointerButtons.Secondary))
		{
			e.Handled = true;
			ShowMenu(e.WindowPosition);
		}
	}

	void OnMoved(object? sender, ImpellerPointerEventArgs e)
	{
		if (_longPressArmed && Math.Abs(e.WindowPosition.X - _pointer.X) + Math.Abs(e.WindowPosition.Y - _pointer.Y) > 10)
		{
			_longPressArmed = false;
			_timer?.Stop();
		}
		if (!_longPressArmed)
			_pointer = e.WindowPosition;
	}

	void OnCanceled(object? sender, ImpellerPointerEventArgs e)
	{
		_longPressArmed = false;
		_timer?.Stop();
	}

	void OnEntered(object? sender, ImpellerPointerEventArgs e)
	{
		_pointer = e.WindowPosition;
		if (!string.IsNullOrEmpty(ToolTip) && e.Device == ImpellerPointerDevice.Mouse)
			Start(TimeSpan.FromMilliseconds(600), ShowTip);
	}

	void OnExited(object? sender, ImpellerPointerEventArgs e)
	{
		_timer?.Stop();
		HideTip();
	}

	void Start(TimeSpan delay, Action action)
	{
		_timer?.Stop();
		_timer = Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()?.CreateTimer();
		if (_timer is null)
			return;
		_timer.Interval = delay;
		_timer.IsRepeating = false;
		_timer.Tick += (_, _) => action();
		_timer.Start();
	}

	void ShowMenu(Point at)
	{
		if (Menu is null || _node.Root is not { } root)
			return;
		Controls.ImpellerMenu.Show(root, Controls.ImpellerMenus.Entries(Menu.OfType<IMenuElement>()), at);
	}

	void ShowTip()
	{
		if (string.IsNullOrEmpty(ToolTip) || _node.Root is not { } root || !_node.IsPointerOver)
			return;
		HideTip();
		_shown = new Controls.ImpellerToolTip(ToolTip, _pointer, _node);
		root.ShowOverlay(_shown);
	}

	void HideTip()
	{
		// The tip's own root: the node may have left the window already.
		if (_shown is not null)
			_shown.Root?.HideOverlay(_shown);
		_shown = null;
	}

	public void Dispose()
	{
		_timer?.Stop();
		HideTip();
		_node.PointerPressed -= OnPressed;
		_node.PointerReleased -= OnReleased;
		_node.PointerMoved -= OnMoved;
		_node.PointerEntered -= OnEntered;
		_node.PointerExited -= OnExited;
		_node.PointerCanceled -= OnCanceled;
	}
}
