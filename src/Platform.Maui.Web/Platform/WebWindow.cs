using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// The platform window: a full-viewport element hosting a MAUI window's content and modal stack.
/// </summary>
public class WebWindow
{
	readonly List<Modal> _modals = new();
	readonly List<(IView View, WebElement Layer)> _overlays = new();

	sealed record Modal(IView Page, WebElement Layer, WebElement? Panel, IDisposable? BackdropClick)
	{
		public WebPageTransition? Transition { get; set; }
	}

	// Modals sliding out: no longer on the stack, still in the DOM until their animation ends.
	readonly List<Modal> _leaving = new();
	readonly IDisposable _resize;
	WebElement? _content;
	WebMenuBar? _menuBar;

	public WebWindow(WebElement host)
	{
		Root = new WebElement("div", "maui-window");
		host.Append(Root);
		_resize = Root.OnResize(OnResized);
		WebLayoutScheduler.Register(this);
	}

	public WebElement Root { get; }

	public IWindow? VirtualWindow { get; internal set; }

	/// <summary>The floating frame of a window opened with <c>Application.OpenWindow</c>; null for the page's first window.</summary>
	internal WebWindowFrame? Frame { get; set; }

	public Size Size { get; private set; }

	internal event Action<Size>? SizeChanged;

	/// <summary>The menu bar along the top of the window; content is laid out below it while it has menus.</summary>
	internal WebMenuBar MenuBar(IFontManager? fonts)
	{
		if (_menuBar is null)
		{
			_menuBar = new WebMenuBar(fonts);
			_menuBar.VisibilityChanged += WebLayoutScheduler.Request;
			Root.Append(_menuBar.Element);
		}
		return _menuBar;
	}

	internal bool HasMenuBar => _menuBar is not null;

	// Phones have no menu bar; on a phone-sized viewport the menus stay reachable through their shortcuts only.
	const double MenuBarMinimumWidth = 600;

	bool ShowsMenuBar => _menuBar is { IsVisible: true } && Size.Width >= MenuBarMinimumWidth;

	double ContentTop => ShowsMenuBar ? WebMenuBar.Height : 0;

	public void SetContent(WebElement? content)
	{
		if (_content == content)
			return;
		if (_content is not null)
			Root.Remove(_content);
		_content = content;
		if (content is not null)
			Root.Insert(0, content);
		WebLayoutScheduler.Request();
	}

	public void PushModal(IView page, WebElement platformPage) => PushModalAsync(page, platformPage, true).FireAndForget("Modal push");

	/// <summary>
	/// Shows <paramref name="page"/> over the window: a full-window modal slides up from the bottom, a dialog fades in
	/// over its backdrop. Completes once it is in place.
	/// </summary>
	public Task PushModalAsync(IView page, WebElement platformPage, bool animated)
	{
		var bindable = page as Microsoft.Maui.Controls.BindableObject;
		Modal modal;
		if (bindable is null || WebPage.GetModalPresentationStyle(bindable) == WebModalPresentationStyle.FullWindow)
		{
			var layer = new WebElement("div", "maui-modal-layer");
			layer.Append(platformPage);
			Root.Append(layer);
			modal = new Modal(page, layer, null, null);
		}
		else
		{
			var backdrop = new WebElement("div", "maui-modal-backdrop");
			var panel = new WebElement("div", "maui-view maui-modal-dialog");
			panel.SetAttribute("role", "dialog");
			panel.SetAttribute("aria-modal", "true");
			panel.Append(platformPage);
			backdrop.Append(panel);
			Root.Append(backdrop);
			// Only clicks on the backdrop itself dismiss; the panel stops propagation.
			var stop = panel.OnStopped("click", () => { });
			var click = backdrop.On("click", () =>
			{
				if (WebPage.GetModalDismissOnBackdrop(bindable) && _modals.Count > 0 && _modals[^1].Page == page &&
					VirtualWindow is Microsoft.Maui.Controls.Window window)
					window.Navigation.PopModalAsync().FireAndForget("Dismiss modal");
			});
			modal = new Modal(page, backdrop, panel, new Subscriptions(stop, click));
		}
		_modals.Add(modal);
		// The page needs its frame before it slides in.
		WebLayoutScheduler.Request();
		WebLayoutScheduler.Flush();
		modal.Transition = WebPageTransition.Start(
			modal.Panel is null ? WebPageTransitionKind.ModalPush : WebPageTransitionKind.DialogPush,
			modal.Layer, null, animated, null);
		return modal.Transition?.Completion ?? Task.CompletedTask;
	}

	public void PopModal(IView page) => PopModalAsync(page, false).FireAndForget("Modal pop");

	/// <summary>
	/// Removes <paramref name="page"/>, shown with <see cref="PushModalAsync"/>: a full-window modal slides down out of
	/// the window, a dialog fades out. Completes once it is gone; does nothing for a page that isn't shown.
	/// </summary>
	public Task PopModalAsync(IView page, bool animated)
	{
		var index = _modals.FindLastIndex(m => m.Page == page);
		if (index < 0)
			return Task.CompletedTask;
		var modal = _modals[index];
		// A pop while the page is still sliding in starts from where the push ends.
		modal.Transition?.Finish();
		modal.BackdropClick?.Dispose();
		_modals.RemoveAt(index);
		_leaving.Add(modal);
		WebLayoutScheduler.Request();
		modal.Transition = WebPageTransition.Start(
			modal.Panel is null ? WebPageTransitionKind.ModalPop : WebPageTransitionKind.DialogPop,
			null, modal.Layer, animated, () =>
			{
				_leaving.Remove(modal);
				Root.Remove(modal.Layer);
			});
		return modal.Transition?.Completion ?? Task.CompletedTask;
	}

	/// <summary>Ends the modals' running transitions at once, leaving each where its animation would.</summary>
	internal void FinishModalTransitions()
	{
		foreach (var modal in _modals.Concat(_leaving).ToArray())
			modal.Transition?.Finish();
	}

	/// <summary>
	/// Shows a view over the whole window, above the content and any modal pages, for popup
	/// libraries that draw their own backdrop. The view is measured and arranged to the window
	/// in every layout pass until <see cref="RemoveOverlay"/>.
	/// </summary>
	public WebElement AddOverlay(IView view, WebElement platformView)
	{
		var layer = new WebElement("div", "maui-overlay-layer");
		layer.Append(platformView);
		Root.Append(layer);
		_overlays.Add((view, layer));
		WebLayoutScheduler.Request();
		return layer;
	}

	/// <summary>
	/// Shows a view behind the window's content, for app-wide backdrops (an animated or image
	/// background that pages with a transparent or translucent Background let through). It takes no
	/// input, and is measured and arranged to the window in every layout pass until
	/// <see cref="RemoveOverlay"/>.
	/// </summary>
	public WebElement AddUnderlay(IView view, WebElement platformView)
	{
		var layer = new WebElement("div", "maui-underlay-layer");
		layer.Append(platformView);
		Root.Insert(0, layer);
		_overlays.Add((view, layer));
		WebLayoutScheduler.Request();
		return layer;
	}

	/// <summary>Removes a view shown with <see cref="AddOverlay"/> or <see cref="AddUnderlay"/>.</summary>
	public void RemoveOverlay(IView view)
	{
		var index = _overlays.FindLastIndex(o => o.View == view);
		if (index < 0)
			return;
		Root.Remove(_overlays[index].Layer);
		_overlays.RemoveAt(index);
		WebLayoutScheduler.Request();
	}

	sealed class Subscriptions(params IDisposable[] items) : IDisposable
	{
		public void Dispose()
		{
			foreach (var item in items)
				item.Dispose();
		}
	}

	public void Close()
	{
		FinishModalTransitions();
		_menuBar?.Dispose();
		_menuBar = null;
		_resize.Dispose();
		WebLayoutScheduler.Unregister(this);
		Root.Detach();
		Frame?.Dispose();
		Frame = null;
	}

	void OnResized(double width, double height)
	{
		Size = new Size(width, height);
		// A framed window's frame reports its own position and size.
		if (Frame is null)
			VirtualWindow?.FrameChanged(new Rect(0, 0, width, height));
		SizeChanged?.Invoke(Size);
		WebLayoutScheduler.Request();
	}

	/// <summary>
	/// Resolves a dialog's size from its WebPage properties: explicit size, its content's
	/// measured size, or a comfortable default; then minimums, then the viewport less a margin.
	/// </summary>
	static Size DialogSize(IView page, double viewportWidth, double viewportHeight)
	{
		const double Margin = 16;
		var bindable = (Microsoft.Maui.Controls.BindableObject)page;
		var maxWidth = Math.Max(0, viewportWidth - Margin * 2);
		var maxHeight = Math.Max(0, viewportHeight - Margin * 2);

		var width = WebPage.GetModalWidth(bindable);
		var height = WebPage.GetModalHeight(bindable);
		if (WebPage.GetModalSizesToContent(bindable) && page is Microsoft.Maui.Controls.ContentPage { Content: IView content } contentPage)
		{
			// A page always fills what it's given, so measure its content instead.
			var padding = contentPage.Padding;
			var measured = content.Measure(
				(width > 0 ? width : maxWidth) - padding.HorizontalThickness,
				(height > 0 ? height : maxHeight) - padding.VerticalThickness);
			if (width <= 0)
				width = measured.Width + padding.HorizontalThickness;
			if (height <= 0)
				height = measured.Height + padding.VerticalThickness;
		}
		if (width <= 0)
			width = Math.Min(640, maxWidth);
		if (height <= 0)
			height = Math.Min(Math.Max(320, maxHeight * 0.6), maxHeight);

		width = Math.Max(width, WebPage.GetModalMinWidth(bindable));
		height = Math.Max(height, WebPage.GetModalMinHeight(bindable));
		return new Size(Math.Min(width, maxWidth), Math.Min(height, maxHeight));
	}

	/// <summary>Measures and arranges the window's content and modal pages to the viewport.</summary>
	internal void Layout()
	{
		var (width, height) = (Size.Width, Size.Height);
		if (width <= 0 || height <= 0)
			return;

		var bounds = new Rect(0, 0, width, height);
		_menuBar?.Element.ToggleClass("narrow", !ShowsMenuBar);
		if (VirtualWindow?.Content is IView content && _content is not null)
		{
			var top = ContentTop;
			content.Measure(width, height - top);
			content.Arrange(new Rect(0, top, width, height - top));
		}

		foreach (var modal in _modals)
		{
			if (modal.Panel is null)
			{
				modal.Page.Measure(width, height);
				modal.Page.Arrange(bounds);
				continue;
			}

			var size = DialogSize(modal.Page, width, height);
			modal.Panel.SetFrame((width - size.Width) / 2, (height - size.Height) / 2, size.Width, size.Height);
			modal.Page.Measure(size.Width, size.Height);
			modal.Page.Arrange(new Rect(0, 0, size.Width, size.Height));
		}

		foreach (var (view, _) in _overlays.ToArray())
		{
			view.Measure(width, height);
			view.Arrange(bounds);
		}
	}
}

/// <summary>
/// Coalesces measure invalidations into one layout pass per animation frame.
/// </summary>
internal static class WebLayoutScheduler
{
	static readonly List<WebWindow> Windows = new();
	static bool _pending;
	static bool _running;

	internal static void Register(WebWindow window) => Windows.Add(window);

	internal static void Unregister(WebWindow window) => Windows.Remove(window);

	/// <summary>Requests a layout pass for all windows before the next paint.</summary>
	public static void Request()
	{
		if (_pending)
			return;
		_pending = true;
		Dom.RequestFrame(Run);
	}

	/// <summary>Runs any pending layout immediately (e.g. before reading native geometry).</summary>
	public static void Flush()
	{
		if (_pending && !_running)
			Run();
	}

	static void Run()
	{
		WebSynchronizationContext.Install();
		_pending = false;
		if (_running)
			return;

		_running = true;
		try
		{
			foreach (var window in Windows.ToArray())
				window.Layout();
		}
		catch (Exception ex)
		{
			Dom.Log($"Layout pass failed: {ex}");
		}
		finally
		{
			// Invalidations raised while arranging are picked up by the next frame.
			_running = false;
		}
	}
}
