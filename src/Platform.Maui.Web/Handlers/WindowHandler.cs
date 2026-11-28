using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform.Web.Interop;
using Microsoft.Maui.Platform.Web;

namespace Microsoft.Maui.Platform.Web.Handlers;

public class WindowHandler : ElementHandler<IWindow, WebWindow>
{
	public static IPropertyMapper<IWindow, WindowHandler> Mapper =
		new PropertyMapper<IWindow, WindowHandler>(ElementMapper)
		{
			[nameof(IWindow.Title)] = MapTitle,
			[nameof(IWindow.Content)] = MapContent,
			[nameof(IWindow.FlowDirection)] = MapFlowDirection,
			[nameof(IWindow.X)] = MapFrame,
			[nameof(IWindow.Y)] = MapFrame,
			[nameof(IWindow.Width)] = MapFrame,
			[nameof(IWindow.Height)] = MapFrame,
			[nameof(IWindow.MinimumWidth)] = MapFrame,
			[nameof(IWindow.MinimumHeight)] = MapFrame,
			[nameof(IWindow.MaximumWidth)] = MapFrame,
			[nameof(IWindow.MaximumHeight)] = MapFrame,
			[nameof(IMenuBarElement.MenuBar)] = MapMenuBar,
		};

	public static CommandMapper<IWindow, WindowHandler> CommandMapper = new(ElementCommandMapper)
	{
	};

	public WindowHandler() : base(Mapper, CommandMapper)
	{
	}

	protected override WebWindow CreatePlatformElement()
		=> MauiContext?.Services.GetService(typeof(WebWindow)) as WebWindow
			?? throw new InvalidOperationException("The window scope has no WebWindow.");

	protected override void ConnectHandler(WebWindow platformView)
	{
		base.ConnectHandler(platformView);
		platformView.VirtualWindow = VirtualView;
		if (VirtualView is Window window)
		{
			window.ModalPushed += OnModalPushed;
			window.ModalPopped += OnModalPopped;
			WebHistory.Attach(window);
		}
	}

	protected override void DisconnectHandler(WebWindow platformView)
	{
		if (VirtualView is Window window)
		{
			window.ModalPushed -= OnModalPushed;
			window.ModalPopped -= OnModalPopped;
			WebHistory.Detach(window);
		}
		platformView.VirtualWindow = null;
		base.DisconnectHandler(platformView);
	}

	void OnModalPushed(object? sender, ModalPushedEventArgs e)
	{
		if (MauiContext is null)
			return;
		var platformPage = (WebElement)Microsoft.Maui.Platform.ElementExtensions.ToPlatform(e.Modal, MauiContext);
		PlatformView.PushModal(e.Modal, platformPage);
		WebHistory.Invalidate();
	}

	void OnModalPopped(object? sender, ModalPoppedEventArgs e)
	{
		PlatformView.PopModal(e.Modal);
		WebHistory.Invalidate();
	}

	// The page's window owns the document title (an unset title keeps index.html's <title>); a framed window shows its
	// title in its frame.
	public static void MapTitle(WindowHandler handler, IWindow window)
	{
		if (handler.PlatformView.Frame is { } frame)
			frame.UpdateTitle();
		else if (!string.IsNullOrEmpty(window.Title))
			Dom.SetDocumentTitle(window.Title);
	}

	// The page's menus (Page.MenuBarItems, merged with the Shell's by .NET MAUI) in a strip along the top of the window.
	public static void MapMenuBar(WindowHandler handler, IWindow window)
	{
		var menuBar = (window as IMenuBarElement)?.MenuBar;
		if (menuBar is null && !handler.PlatformView.HasMenuBar)
			return;
		handler.PlatformView.MenuBar(handler.MauiContext?.Services.GetService(typeof(IFontManager)) as IFontManager).Update(menuBar);
	}

	// The page's window is the viewport; a framed window takes the position and size it asks for.
	public static void MapFrame(WindowHandler handler, IWindow window) => handler.PlatformView.Frame?.UpdateFrame();

	public static void MapContent(WindowHandler handler, IWindow window)
	{
		_ = handler.MauiContext ?? throw new InvalidOperationException("MauiContext not set.");

		var content = window.Content is null
			? null
			: (WebElement)Microsoft.Maui.Platform.ElementExtensions.ToPlatform(window.Content, handler.MauiContext);
		handler.PlatformView.SetContent(content);

		if (window is Window mauiWindow)
			WebAlertManager.Subscribe(mauiWindow);
		// A new root page (Window.Page = new Shell()) starts its own history depth.
		WebHistory.Invalidate();
	}

	public static void MapFlowDirection(WindowHandler handler, IWindow window)
		=> handler.PlatformView.Root.SetAttribute("dir", window.FlowDirection == FlowDirection.RightToLeft ? "rtl" : null);
}
