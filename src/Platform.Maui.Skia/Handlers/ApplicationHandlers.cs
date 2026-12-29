using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Platform.Skia.Handlers;

public class ApplicationHandler : ElementHandler<IApplication, SkiaMauiApplication>
{
	public static IPropertyMapper<IApplication, ApplicationHandler> Mapper =
		new PropertyMapper<IApplication, ApplicationHandler>(ElementMapper)
		{
			[nameof(IApplication.UserAppTheme)] = MapAppTheme,
		};

	public static CommandMapper<IApplication, ApplicationHandler> CommandMapper = new(ElementCommandMapper)
	{
		[nameof(IApplication.OpenWindow)] = MapOpenWindow,
		[nameof(IApplication.CloseWindow)] = MapCloseWindow,
		[nameof(IApplication.ActivateWindow)] = MapActivateWindow,
	};

	public ApplicationHandler() : base(Mapper, CommandMapper)
	{
	}

	protected override SkiaMauiApplication CreatePlatformElement() => SkiaMauiApplication.Current;

	public static void MapAppTheme(ApplicationHandler handler, IApplication application)
	{
		if (SkiaTheme.UserTheme == application.UserAppTheme)
			return;
		SkiaTheme.UserTheme = application.UserAppTheme;
		SkiaTheme.RaiseChanged();
		application.ThemeChanged();
	}

	public static void MapOpenWindow(ApplicationHandler handler, IApplication application, object? args)
		=> handler.PlatformView.RequestOpenWindow(args as OpenWindowRequest);

	public static void MapCloseWindow(ApplicationHandler handler, IApplication application, object? args)
	{
		if (args is IWindow window)
			handler.PlatformView.CloseWindow(window);
	}

	public static void MapActivateWindow(ApplicationHandler handler, IApplication application, object? args)
	{
		if (args is IWindow window)
			handler.PlatformView.ActivateWindow(window);
	}
}

/// <summary>A MAUI window: its content and modal pages drawn in a <see cref="SkiaRoot"/>.</summary>
public class WindowHandler : ElementHandler<IWindow, SkiaRoot>
{
	public static IPropertyMapper<IWindow, WindowHandler> Mapper =
		new PropertyMapper<IWindow, WindowHandler>(ElementMapper)
		{
			[nameof(IWindow.Title)] = MapTitle,
			[nameof(IWindow.Content)] = MapContent,
			[nameof(IWindow.FlowDirection)] = MapFlowDirection,
			[nameof(IMenuBarElement.MenuBar)] = MapMenuBar,
			[nameof(IWindow.X)] = MapFrame,
			[nameof(IWindow.Y)] = MapFrame,
			[nameof(IWindow.Width)] = MapFrame,
			[nameof(IWindow.Height)] = MapFrame,
		};

	public static CommandMapper<IWindow, WindowHandler> CommandMapper = new(ElementCommandMapper);

	public WindowHandler() : base(Mapper, CommandMapper)
	{
	}

	protected override SkiaRoot CreatePlatformElement()
		=> MauiContext?.Services.GetService<SkiaRoot>()
			?? throw new InvalidOperationException("The window scope has no SkiaRoot.");

	readonly Dictionary<Page, SkiaView> _modals = new();
	readonly Dictionary<Page, SkiaView> _modalBackdrops = new();

	protected override void ConnectHandler(SkiaRoot platformView)
	{
		base.ConnectHandler(platformView);
		if (VirtualView is Window window)
		{
			window.ModalPushed += OnModalPushed;
			window.ModalPopped += OnModalPopped;
		}
	}

	protected override void DisconnectHandler(SkiaRoot platformView)
	{
		if (VirtualView is Window window)
		{
			window.ModalPushed -= OnModalPushed;
			window.ModalPopped -= OnModalPopped;
		}
		base.DisconnectHandler(platformView);
	}

	void OnModalPushed(object? sender, ModalPushedEventArgs e)
	{
		if (MauiContext is null)
			return;
		var page = e.Modal;
		var view = (SkiaView)Microsoft.Maui.Platform.ElementExtensions.ToPlatform(page, MauiContext);

		if (SkiaPage.GetModalPresentationStyle(page) == SkiaModalPresentationStyle.Dialog)
		{
			var host = new SkiaModalDialogHost(page, view);
			host.BackdropTapped += (_, _) =>
			{
				if (SkiaPage.GetModalDismissOnBackdrop(page) && page.Navigation.ModalStack.LastOrDefault() == page)
					_ = page.Navigation.PopModalAsync();
			};
			_modals[page] = host;
			PlatformView.PushModal(host, page, host.Layout);
		}
		else
		{
			// A full-window modal page covers what's under it, in the theme's background where the page sets none. A
			// layer of its own under the page, so the page's own Background mapping (which can run again at any time)
			// never uncovers the page below. A see-through page (a popup that dims the page under it) gets none.
			if (!ShowsPageBelow(page))
			{
				var backdrop = new SkiaThemeBackdrop();
				_modalBackdrops[page] = backdrop;
				PlatformView.PushModal(backdrop, null);
			}
			_modals[page] = view;
			PlatformView.PushModal(view, page);
		}
	}

	/// <summary>
	/// Whether a full-window modal page shows the page under it, as MAUI's native backends do: iOS's
	/// <c>ModalPresentationStyle</c> OverFullScreen (the platform-specific is read on every host,
	/// as apps set it for their see-through popups), or a transparent or translucent page background (Android, Windows).
	/// </summary>
	internal static bool ShowsPageBelow(Page page)
	{
		var style = (Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UIModalPresentationStyle)page.GetValue(
			Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Page.ModalPresentationStyleProperty);
		if (style == Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UIModalPresentationStyle.OverFullScreen)
			return true;

		// The background the page's handler draws: Background, else BackgroundColor. Read through IView, as MAUI 11's
		// Page.Background is never null (an empty brush stands for "not set"), so it can't tell whether one was set.
		return ((IView)page).Background switch
		{
			SolidPaint solid => solid.Color is { Alpha: < 1 },
			GradientPaint gradient => gradient.GradientStops.Any(static stop => stop.Color is { Alpha: < 1 }),
			_ => false,
		};
	}

	void OnModalPopped(object? sender, ModalPoppedEventArgs e)
	{
		if (_modals.Remove(e.Modal, out var view))
			PlatformView.PopModal(view);
		if (_modalBackdrops.Remove(e.Modal, out var backdrop))
			PlatformView.PopModal(backdrop);
	}

	public static void MapTitle(WindowHandler handler, IWindow window) => handler.PlatformView.Host.SetTitle(window.Title);

	public static void MapContent(WindowHandler handler, IWindow window)
	{
		_ = handler.MauiContext ?? throw new InvalidOperationException("MauiContext not set.");
		var content = window.Content is null
			? null
			: (SkiaView)Microsoft.Maui.Platform.ElementExtensions.ToPlatform(window.Content, handler.MauiContext);
		handler.PlatformView.SetContent(content, window.Content);
	}

	// The page's menus (Page.MenuBarItems, merged with the Shell's by .NET MAUI) in a strip along the top of the window.
	public static void MapMenuBar(WindowHandler handler, IWindow window)
	{
		IReadOnlyList<IMenuBarItem> items = (window as IMenuBarElement)?.MenuBar?.ToList() ?? [];
		// A host with a system menu bar shows the items there, and the drawn bar stays hidden.
		if (handler.PlatformView.Host is ISkiaNativeMenuBar native)
		{
			native.SetMenuBar(items);
			items = [];
		}
		handler.PlatformView.MenuBar.Items = items;
		handler.PlatformView.InvalidateLayout();
	}

	// Window.X/Y/Width/Height move and resize the platform window, where the host can (not the browser's page window).
	public static void MapFrame(WindowHandler handler, IWindow window)
	{
		if (handler.PlatformView.Host is not ISkiaPositionedWindowHost host)
			return;
		var current = host.WindowFrame;
		var frame = new Microsoft.Maui.Graphics.Rect(
			double.IsFinite(window.X) && window.X >= 0 ? window.X : current.X,
			double.IsFinite(window.Y) && window.Y >= 0 ? window.Y : current.Y,
			double.IsFinite(window.Width) && window.Width > 0 ? window.Width : current.Width,
			double.IsFinite(window.Height) && window.Height > 0 ? window.Height : current.Height);
		if (frame != current)
			host.SetWindowFrame(frame);
	}

	public static void MapFlowDirection(WindowHandler handler, IWindow window)
		=> handler.PlatformView.FlowDirection = window.FlowDirection;
}

/// <summary>A dialog-style modal: a dimmed backdrop with the page in a centered, rounded card.</summary>
public sealed class SkiaModalDialogHost : SkiaView
{
	const double DefaultWidth = 560;
	const double DefaultHeight = 420;
	readonly Page _page;
	readonly SkiaView _card = new() { ClipsToBounds = true };
	Microsoft.Maui.Graphics.Rect _cardRect;

	public SkiaModalDialogHost(Page page, SkiaView pageView)
	{
		_page = page;
		HandlesInput = true;
		_card.Clip = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 };
		_card.Add(pageView);
		Add(_card);
	}

	public event EventHandler? BackdropTapped;

	/// <summary>Sizes the card (explicit size, content size or the default, within the window and the minimums) and lays the page out in it.</summary>
	public void Layout(Microsoft.Maui.Graphics.Rect bounds)
	{
		var maxWidth = Math.Max(0, bounds.Width - 32);
		var maxHeight = Math.Max(0, bounds.Height - 32);
		var minWidth = Math.Max(0, SkiaPage.GetModalMinWidth(_page));
		var minHeight = Math.Max(0, SkiaPage.GetModalMinHeight(_page));
		var width = SkiaPage.GetModalWidth(_page);
		var height = SkiaPage.GetModalHeight(_page);
		IView page = _page;
		if (SkiaPage.GetModalSizesToContent(_page))
		{
			var content = _page is ContentPage { Content: IView inner } ? inner.Measure(maxWidth, double.PositiveInfinity) : page.Measure(maxWidth, maxHeight);
			var padding = _page.Padding;
			width = width > 0 ? width : content.Width + padding.HorizontalThickness;
			height = height > 0 ? height : content.Height + padding.VerticalThickness;
		}
		width = Math.Min(Math.Max(width > 0 ? width : DefaultWidth, minWidth), maxWidth);
		height = Math.Min(Math.Max(height > 0 ? height : DefaultHeight, minHeight), maxHeight);
		_cardRect = new Microsoft.Maui.Graphics.Rect((bounds.Width - width) / 2, (bounds.Height - height) / 2, width, height);
		_card.Frame = _cardRect;
		page.Measure(width, height);
		page.Arrange(new Microsoft.Maui.Graphics.Rect(0, 0, width, height));
	}

	protected override bool HitTestSelf(Microsoft.Maui.Graphics.Point point) => true;

	protected override void OnDraw(SkiaSharp.SKCanvas canvas)
	{
		using var scrim = new SkiaSharp.SKPaint { Color = SkiaTheme.Current.Scrim };
		canvas.DrawRect(Bounds.ToSKRect(), scrim);
		using var shadow = new SkiaSharp.SKPaint { IsAntialias = true, ImageFilter = SkiaSharp.SKImageFilter.CreateDropShadowOnly(0, 8, 16, 16, new SkiaSharp.SKColor(0, 0, 0, 0x50)) };
		using var card = SkiaPaints.RoundRect(_cardRect, 16);
		canvas.DrawRoundRect(card, shadow);
	}

	protected override void OnPointerPressed(SkiaPointerEventArgs e) => e.Handled = true;

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		if (!_cardRect.Contains(e.Position))
			BackdropTapped?.Invoke(this, EventArgs.Empty);
	}
}

/// <summary>The window's theme background, under a full-window modal page: it hides the page below and takes its input.</summary>
internal sealed class SkiaThemeBackdrop : SkiaView
{
	public SkiaThemeBackdrop() => HandlesInput = true;

	// Opaque unless the theme's background is translucent: the pages under it are hidden, so they aren't drawn.
	internal override bool CoversWindow => IsVisible && Opacity >= 1 && SkiaTheme.Current.Background.Alpha == 255;

	protected override bool HitTestSelf(Point point) => true;

	protected override void OnDraw(SkiaSharp.SKCanvas canvas)
	{
		using var paint = new SkiaSharp.SKPaint { Color = SkiaTheme.Current.Background };
		canvas.DrawRect(Bounds.ToSKRect(), paint);
	}
}
