using System.Runtime.InteropServices;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Win32;
using Microsoft.Maui.Platform.Impeller.Windows.Interop;
using Microsoft.Maui.Platform.Impeller.Windows.Rendering;

namespace Microsoft.Maui.Platform.Impeller.Windows;

/// <summary>
/// One MAUI window on Windows: a top-level HWND whose client area is one EGL surface on ANGLE (Direct3D 11) that
/// Impeller draws the whole UI into with its OpenGL ES backend (<see cref="WindowsImpellerRenderer"/>), and where Win32's pointer, wheel, keyboard and IME messages enter the scene.
/// The window is per-monitor DPI aware: sizes are pixels at the window's DPI, the scene works in 1/96-inch units.
/// </summary>
public sealed unsafe class WindowsImpellerWindowHost : IImpellerWindowHost, IImpellerPositionedWindowHost, IImpellerNativeMenuBar, IImpellerFullScreenWindowHost, IImpellerNativeViews, IWin32DropSink
{
	const uint Style = WinApi.WS_OVERLAPPEDWINDOW | WinApi.WS_CLIPCHILDREN;
	const uint ExStyle = 0;
	const double MinWidth = 320;
	const double MinHeight = 240;

	static readonly Dictionary<nint, WindowsImpellerWindowHost> s_windows = new();
	[ThreadStatic]
	static WindowsImpellerWindowHost? t_creating;

	readonly WindowsImpellerApplication _application;
	readonly WindowsMenuBar _menu;
	readonly WindowsTextInput _textInput;
	readonly IWindow _virtualWindow;
	nint _hwnd;
	ImpellerRoot? _root;
	WindowsImpellerRenderer? _renderer;
	Accessibility.WindowsAccessibility? _accessibility;
	bool _accessibilityOff;
	int _rendererFailures;
	double _scale = 1;
	int _pixelWidth;
	int _pixelHeight;
	nint _cursor;
	bool _destroyed;
	bool _suppressChar;
	char _highSurrogate;
	bool _trackingMouseLeave;
	Win32DropTarget? _drop;
	ImpellerExternalDrag? _externalDrag;
	ImpellerPointerButtons _mouseButtons;

	public WindowsImpellerWindowHost(WindowsImpellerApplication application, IWindow virtualWindow)
	{
		_application = application;
		_virtualWindow = virtualWindow;
		_cursor = User32.LoadCursorW(0, WinApi.IDC_ARROW);

		t_creating = this;
		try
		{
			_hwnd = User32.CreateWindowExW(ExStyle, WindowsPlatform.WindowClassName, TitleOrDefault((virtualWindow as ITitledElement)?.Title), Style,
				WinApi.CW_USEDEFAULT, WinApi.CW_USEDEFAULT, WinApi.CW_USEDEFAULT, WinApi.CW_USEDEFAULT, 0, 0, WindowsPlatform.Instance, 0);
		}
		finally
		{
			t_creating = null;
		}
		if (_hwnd == 0)
			throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
		s_windows[_hwnd] = this;

		_menu = new WindowsMenuBar(_hwnd);
		_textInput = new WindowsTextInput(_hwnd);
		_scale = WindowsUnits.Scale(User32.GetDpiForWindow(_hwnd));
		_textInput.Scale = _scale;
		// No text field has focus yet: keys go to the scene, not the IME.
		_textInput.Update(null);
		// Files and text dragged in from outside the app (Explorer, a browser): OLE, so the cursor shows whether the
		// view under it takes them.
		_drop = Win32DropTarget.Attach(_hwnd, this);

		// The requested size is the content's, in units, at the DPI of the monitor the window opened on.
		var width = virtualWindow.Width > 0 && double.IsFinite(virtualWindow.Width) ? virtualWindow.Width : 1024;
		var height = virtualWindow.Height > 0 && double.IsFinite(virtualWindow.Height) ? virtualWindow.Height : 720;
		var outer = OuterSize(WindowsUnits.ToPixels(width, _scale), WindowsUnits.ToPixels(height, _scale));
		User32.SetWindowPos(_hwnd, 0, 0, 0, outer.Width, outer.Height, WinApi.SWP_NOMOVE | WinApi.SWP_NOZORDER | WinApi.SWP_NOACTIVATE);
		ReadClientSize();
		ApplyTheme();
		ImpellerTheme.Changed += OnThemeChanged;

		_renderer = WindowsImpellerRenderer.TryCreate(_hwnd);
	}

	/// <summary>The window's handle.</summary>
	public nint Hwnd => _hwnd;

	internal ImpellerRoot? Root => _root;

	public void Attach(ImpellerRoot root)
	{
		_root = root;
		// Shown once the application has finished opening the window (its handler connected, Created raised), so the
		// first WM_PAINT has a laid-out scene and WM_ACTIVATE doesn't run ahead of MAUI's lifecycle.
		WindowsPlatform.Post(() =>
		{
			if (_destroyed)
				return;
			User32.ShowWindow(_hwnd, WinApi.SW_SHOWNORMAL);
			User32.SetForegroundWindow(_hwnd);
		});
	}

	public Size Size => WindowsUnits.SizeToDips(_pixelWidth, _pixelHeight, _scale);

	public double Scale => _scale;

	public void RequestFrame()
	{
		if (!_destroyed)
			User32.InvalidateRect(_hwnd, null, 0);
	}

	/// <summary>A WebView2 control over the canvas, or null (a placeholder) when the WebView2 runtime or its loader is missing.</summary>
	public IImpellerWebView? CreateWebView()
		=> Microsoft.Maui.Platform.Win32.WindowsWebView2.TryCreate(_hwnd) is { } web ? new WindowsWebView(web, () => _scale) : null;

	public IImpellerHybridWebView? CreateHybridWebView()
		=> Microsoft.Maui.Platform.Win32.WindowsWebView2.TryCreate(_hwnd) is { } web ? new WindowsHybridWebView(web, () => _scale) : null;

	/// <summary>An HWND of the app's own (boxed as <see cref="nint"/>) over the canvas, or null for anything else.</summary>
	public IImpellerNativeView? CreatePlatformView(object platformView)
		=> platformView is nint child && child != 0 ? new WindowsChildWindowView(_hwnd, child, () => _scale) : null;

	/// <summary>A press on the canvas takes the keyboard back from a web view over it, so a drawn field clicked into hears typing.</summary>
	void TakeFocusBack()
	{
		if (User32.GetFocus() != _hwnd)
			User32.SetFocus(_hwnd);
	}

	public void SetCursor(ImpellerCursor cursor)
	{
		_cursor = User32.LoadCursorW(0, cursor switch
		{
			ImpellerCursor.Hand => WinApi.IDC_HAND,
			ImpellerCursor.IBeam => WinApi.IDC_IBEAM,
			ImpellerCursor.Move => WinApi.IDC_SIZEALL,
			ImpellerCursor.ResizeHorizontal => WinApi.IDC_SIZEWE,
			ImpellerCursor.ResizeVertical => WinApi.IDC_SIZENS,
			ImpellerCursor.NotAllowed => WinApi.IDC_NO,
			_ => WinApi.IDC_ARROW,
		});
		User32.SetCursor(_cursor);
	}

	public void SetTitle(string? title)
	{
		if (!_destroyed)
			User32.SetWindowTextW(_hwnd, TitleOrDefault(title));
	}

	static string TitleOrDefault(string? title) => string.IsNullOrEmpty(title) ? WindowsAppInfo.Setting("ApplicationTitle") ?? WindowsAppInfo.ProcessName : title;

	public void UpdateTextInput(ImpellerTextInputState? state) => _textInput.Update(state);

	public IImpellerClipboard Clipboard => _clipboard ??= new WindowsClipboard(_hwnd);
	IImpellerClipboard? _clipboard;

	public void Close()
	{
		if (!_destroyed)
			User32.DestroyWindow(_hwnd);
	}

	// ── Menu bar (IImpellerNativeMenuBar) ───────────────────────────────────────

	public void SetMenuBar(IReadOnlyList<IMenuBarItem> items)
	{
		if (_destroyed)
			return;
		var hadMenu = _menu.HasMenu;
		var (width, height) = (_pixelWidth, _pixelHeight);
		_menu.Set(items);
		if (_fullScreen)
		{
			_menu.SetVisible(false);
			return;
		}
		// The menu bar is part of the frame: grow (or shrink) the window so the content keeps its size.
		if (hadMenu != _menu.HasMenu && User32.IsZoomed(_hwnd) == 0 && width > 0 && height > 0)
		{
			var outer = OuterSize(width, height);
			User32.SetWindowPos(_hwnd, 0, 0, 0, outer.Width, outer.Height, WinApi.SWP_NOMOVE | WinApi.SWP_NOZORDER | WinApi.SWP_NOACTIVATE);
		}
	}

	// ── Placement (IImpellerPositionedWindowHost): the client area in screen units at this window's scale ──

	public Rect WindowFrame
	{
		get
		{
			RECT client;
			User32.GetClientRect(_hwnd, &client);
			var origin = new POINT();
			User32.ClientToScreen(_hwnd, &origin);
			return new Rect(origin.X / _scale, origin.Y / _scale, client.Width / _scale, client.Height / _scale);
		}
	}

	public void SetWindowFrame(Rect frame)
	{
		var rect = new RECT
		{
			Left = (int)Math.Round(frame.X * _scale),
			Top = (int)Math.Round(frame.Y * _scale),
		};
		rect.Right = rect.Left + WindowsUnits.ToPixels(frame.Width, _scale);
		rect.Bottom = rect.Top + WindowsUnits.ToPixels(frame.Height, _scale);
		User32.AdjustWindowRectExForDpi(&rect, Style, _menu.HasMenu ? 1 : 0, ExStyle, Dpi);
		User32.SetWindowPos(_hwnd, 0, rect.Left, rect.Top, rect.Width, rect.Height, WinApi.SWP_NOZORDER | WinApi.SWP_NOACTIVATE);
	}

	uint Dpi => (uint)Math.Round(_scale * WindowsUnits.BaseDpi);

	/// <summary>The window size whose client area is <paramref name="width"/> by <paramref name="height"/> pixels.</summary>
	(int Width, int Height) OuterSize(int width, int height)
	{
		var rect = new RECT { Right = width, Bottom = height };
		User32.AdjustWindowRectExForDpi(&rect, Style, _menu.HasMenu ? 1 : 0, ExStyle, Dpi);
		return (rect.Width, rect.Height);
	}

	void ReadClientSize()
	{
		RECT client;
		User32.GetClientRect(_hwnd, &client);
		_pixelWidth = client.Width;
		_pixelHeight = client.Height;
	}

	// ── Fullscreen (IImpellerFullScreenWindowHost): borderless over the window's monitor ──

	bool _fullScreen;
	int _savedStyle;
	WINDOWPLACEMENT _savedPlacement;

	public bool IsFullScreen => _fullScreen;

	public event EventHandler? FullScreenChanged;

	public void SetFullScreen(bool fullScreen)
	{
		if (fullScreen == _fullScreen || _destroyed)
			return;
		if (fullScreen)
		{
			var monitorInfo = new MONITORINFO { Size = (uint)sizeof(MONITORINFO) };
			var placement = new WINDOWPLACEMENT { Length = (uint)sizeof(WINDOWPLACEMENT) };
			if (User32.GetWindowPlacement(_hwnd, &placement) == 0 || User32.GetMonitorInfoW(User32.MonitorFromWindow(_hwnd, WinApi.MONITOR_DEFAULTTONEAREST), &monitorInfo) == 0)
				return;
			_savedPlacement = placement;
			_savedStyle = User32.GetWindowLongW(_hwnd, WinApi.GWL_STYLE);
			_fullScreen = true;
			_menu.SetVisible(false);
			User32.SetWindowLongW(_hwnd, WinApi.GWL_STYLE, _savedStyle & ~(int)WinApi.WS_OVERLAPPEDWINDOW);
			var m = monitorInfo.Monitor;
			User32.SetWindowPos(_hwnd, 0, m.Left, m.Top, m.Width, m.Height, WinApi.SWP_NOOWNERZORDER | WinApi.SWP_FRAMECHANGED);
		}
		else
		{
			_fullScreen = false;
			User32.SetWindowLongW(_hwnd, WinApi.GWL_STYLE, _savedStyle);
			_menu.SetVisible(true);
			var placement = _savedPlacement;
			User32.SetWindowPlacement(_hwnd, &placement);
			User32.SetWindowPos(_hwnd, 0, 0, 0, 0, 0, WinApi.SWP_NOMOVE | WinApi.SWP_NOSIZE | WinApi.SWP_NOZORDER | WinApi.SWP_NOOWNERZORDER | WinApi.SWP_FRAMECHANGED);
		}
		FullScreenChanged?.Invoke(this, EventArgs.Empty);
	}

	// ── Theme: the dark title bar follows the app's effective theme ─────────

	void OnThemeChanged(object? sender, EventArgs e) => ApplyTheme();

	void ApplyTheme()
	{
		if (_destroyed)
			return;
		var dark = ImpellerTheme.EffectiveTheme == AppTheme.Dark ? 1 : 0;
		Dwmapi.DwmSetWindowAttribute(_hwnd, WinApi.DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(int));
	}

	// ── The window procedure ────────────────────────────────────────────────

	[UnmanagedCallersOnly]
	internal static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
	{
		try
		{
			if (!s_windows.TryGetValue(hwnd, out var host))
			{
				// Messages sent while CreateWindowEx runs (WM_NCCREATE, WM_CREATE, the first WM_SIZE) come before the
				// constructor has the handle.
				host = t_creating;
				if (host is null)
					return User32.DefWindowProcW(hwnd, msg, wParam, lParam);
				host._hwnd = hwnd;
				s_windows[hwnd] = host;
			}
			return host.OnMessage(msg, wParam, lParam);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled($"window message 0x{msg:X4}", ex);
			return User32.DefWindowProcW(hwnd, msg, wParam, lParam);
		}
	}

	nint OnMessage(uint msg, nint wParam, nint lParam)
	{
		// Messages sent during CreateWindowEx, before the constructor has finished: the constructor sizes, themes and
		// reads the window itself once it has the handle.
		if (_menu is null || _textInput is null)
			return User32.DefWindowProcW(_hwnd, msg, wParam, lParam);
		if (_textInput.Handle(_root, msg, wParam, lParam, out var imeResult))
			return imeResult;

		switch (msg)
		{
			case WinApi.WM_PAINT:
				Paint();
				return 0;
			case WinApi.WM_ERASEBKGND:
				// The renderer covers the whole client area; erasing first would flash the class background.
				return 1;
			case WinApi.WM_SIZE:
				OnSize((int)wParam);
				return 0;
			case WinApi.WM_MOVE:
				_root?.OnHostResized();
				return 0;
			case WinApi.WM_DPICHANGED:
				OnDpiChanged(WinApi.LoWord(wParam), (RECT*)lParam);
				return 0;
			case WinApi.WM_GETMINMAXINFO:
				OnGetMinMaxInfo((MINMAXINFO*)lParam);
				return 0;
			case WinApi.WM_SETCURSOR when WinApi.LoWord(lParam) == WinApi.HTCLIENT:
				User32.SetCursor(_cursor);
				return 1;
			case WinApi.WM_ACTIVATE:
				OnActivate(WinApi.LoWord(wParam) != WinApi.WA_INACTIVE);
				break;
			case WinApi.WM_SETTINGCHANGE:
				WindowsPlatform.OnSettingChange(lParam);
				break;
			case WinApi.WM_COMMAND when WinApi.HiWord(wParam) == 0 && _menu.OnCommand(WinApi.LoWord(wParam)):
				return 0;
			// Tapping Alt (or F10) enters menu mode for the menu bar; with no menu bar it would select the system menu
			// and swallow the next key. Alt+Space (the system menu, lParam ' ') still goes through.
			case WinApi.WM_SYSCOMMAND when ((long)wParam & 0xFFF0) == WinApi.SC_KEYMENU && lParam == 0 && !_menu.HasMenu:
				return 0;
			case WinApi.WM_CLOSE:
				User32.DestroyWindow(_hwnd);
				return 0;
			case OleDropAbi.WM_DROPFILES:
				_drop?.OnDropFiles(wParam);
				return 0;
			case WinApi.WM_DESTROY:
				OnDestroy();
				return 0;
			case WinApi.WM_GETOBJECT when Accessibility() is { } accessibility && accessibility.TryGetObject(wParam, lParam, out var provider):
				return provider;

			case WinApi.WM_POINTERDOWN or WinApi.WM_POINTERUP or WinApi.WM_POINTERUPDATE or WinApi.WM_POINTERLEAVE or WinApi.WM_POINTERCAPTURECHANGED:
				if (OnPointer(msg, wParam))
					return 0;
				break;
			case WinApi.WM_POINTERWHEEL or WinApi.WM_MOUSEWHEEL:
				OnWheel(wParam, lParam, horizontal: false);
				return 0;
			case WinApi.WM_POINTERHWHEEL or WinApi.WM_MOUSEHWHEEL:
				OnWheel(wParam, lParam, horizontal: true);
				return 0;
			case WinApi.WM_MOUSEMOVE or WinApi.WM_LBUTTONDOWN or WinApi.WM_LBUTTONUP or WinApi.WM_RBUTTONDOWN or WinApi.WM_RBUTTONUP
				or WinApi.WM_MBUTTONDOWN or WinApi.WM_MBUTTONUP or WinApi.WM_MOUSELEAVE:
				OnLegacyMouse(msg, lParam);
				return 0;

			case WinApi.WM_KEYDOWN or WinApi.WM_SYSKEYDOWN:
				if (OnKeyDown((int)wParam, lParam))
					return 0;
				break;
			case WinApi.WM_KEYUP or WinApi.WM_SYSKEYUP:
				if (OnKeyUp((int)wParam, lParam))
					return 0;
				break;
			case WinApi.WM_CHAR:
				OnChar((char)wParam);
				return 0;
		}
		// WM_SYSCHAR and unhandled system keys go on to Windows: Alt+F4, Alt+Space, F10 and menu mnemonics.
		return User32.DefWindowProcW(_hwnd, msg, wParam, lParam);
	}

	// ── Drawing ─────────────────────────────────────────────────────────────

	void Paint()
	{
		PAINTSTRUCT paint;
		User32.BeginPaint(_hwnd, &paint);
		try
		{
			if (_root is { } root && _renderer is { } renderer && !renderer.Render(root, _pixelWidth, _pixelHeight))
			{
				// The surface stopped working (the Direct3D device was lost or reset): a new surface, a few times at most.
				renderer.Dispose();
				_renderer = ++_rendererFailures <= 3 ? WindowsImpellerRenderer.TryCreate(_hwnd) : null;
				if (_renderer is null)
					WindowsRenderers.Log("The window's EGL surface stopped working and couldn't be made again: it isn't drawn any more.");
				else
					User32.InvalidateRect(_hwnd, null, 0);
			}
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("frame", ex);
		}
		finally
		{
			User32.EndPaint(_hwnd, &paint);
		}
	}

	void OnSize(int kind)
	{
		// A minimized window keeps its size: the scene isn't laid out at 0 x 0.
		if (kind == WinApi.SIZE_MINIMIZED)
			return;
		ReadClientSize();
		if (_pixelWidth > 0 && _pixelHeight > 0)
			_renderer?.Resize(_pixelWidth, _pixelHeight);
		_root?.OnHostResized();
		RequestFrame();
	}

	void OnDpiChanged(int dpi, RECT* suggested)
	{
		_scale = WindowsUnits.Scale((uint)dpi);
		_textInput.Scale = _scale;
		// Windows suggests the same physical size at the new DPI; taking it resizes the window (WM_SIZE follows).
		User32.SetWindowPos(_hwnd, 0, suggested->Left, suggested->Top, suggested->Width, suggested->Height, WinApi.SWP_NOZORDER | WinApi.SWP_NOACTIVATE);
		ReadClientSize();
		_root?.OnHostResized();
		_textInput.Update(_textInput.State);
		RequestFrame();
	}

	void OnGetMinMaxInfo(MINMAXINFO* info)
	{
		// Window.MinimumWidth/Height and MaximumWidth/Height, in units of the content area.
		var window = _virtualWindow;
		var minWidth = window.MinimumWidth > 0 && double.IsFinite(window.MinimumWidth) ? window.MinimumWidth : MinWidth;
		var minHeight = window.MinimumHeight > 0 && double.IsFinite(window.MinimumHeight) ? window.MinimumHeight : MinHeight;
		var min = OuterSize(WindowsUnits.ToPixels(minWidth, _scale), WindowsUnits.ToPixels(minHeight, _scale));
		info->MinTrackSize = new POINT { X = min.Width, Y = min.Height };
		var hasMaxWidth = window.MaximumWidth > 0 && double.IsFinite(window.MaximumWidth);
		var hasMaxHeight = window.MaximumHeight > 0 && double.IsFinite(window.MaximumHeight);
		if (hasMaxWidth || hasMaxHeight)
		{
			var max = OuterSize(WindowsUnits.ToPixels(hasMaxWidth ? window.MaximumWidth : 0, _scale), WindowsUnits.ToPixels(hasMaxHeight ? window.MaximumHeight : 0, _scale));
			info->MaxTrackSize = new POINT
			{
				X = hasMaxWidth ? Math.Max(max.Width, min.Width) : info->MaxTrackSize.X,
				Y = hasMaxHeight ? Math.Max(max.Height, min.Height) : info->MaxTrackSize.Y,
			};
		}
	}

	void OnActivate(bool active)
	{
		if (_root is not { } root)
			return;
		if (active)
			_application.OnWindowActivated(root);
		else
			_application.OnWindowDeactivated(root);
	}

	void OnDestroy()
	{
		if (_destroyed)
			return;
		_destroyed = true;
		_drop?.Detach();
		_drop = null;
		_externalDrag?.Leave();
		_externalDrag = null;
		ImpellerTheme.Changed -= OnThemeChanged;
		s_windows.Remove(_hwnd);
		_menu.Detach();
		_accessibility?.Dispose();
		_accessibility = null;
		_renderer?.Dispose();
		_renderer = null;
		if (_root is { } root)
			_application.OnWindowClosed(root);
	}

	/// <summary>The UI Automation bridge, made when a client first asks the window for its provider (WM_GETOBJECT).</summary>
	Accessibility.WindowsAccessibility? Accessibility()
	{
		if (_accessibility is null && !_accessibilityOff && !_destroyed && _root is { } root)
		{
			_accessibility = Platform.Impeller.Windows.Accessibility.WindowsAccessibility.TryCreate(_hwnd, root, () => _scale);
			_accessibilityOff = _accessibility is null;
		}
		return _accessibility;
	}

	// ── Pointer input: mouse, touch and pen as WM_POINTER (EnableMouseInPointer) ──

	Point ClientDips(POINT screen)
	{
		User32.ScreenToClient(_hwnd, &screen);
		return WindowsUnits.ToDips(screen.X, screen.Y, _scale);
	}

	static ImpellerKeyModifiers Modifiers()
	{
		var modifiers = ImpellerKeyModifiers.None;
		if (User32.GetKeyState(WinApi.VK_SHIFT) < 0) modifiers |= ImpellerKeyModifiers.Shift;
		if (User32.GetKeyState(WinApi.VK_CONTROL) < 0) modifiers |= ImpellerKeyModifiers.Control;
		if (User32.GetKeyState(WinApi.VK_MENU) < 0) modifiers |= ImpellerKeyModifiers.Alt;
		if (User32.GetKeyState(WinApi.VK_LWIN) < 0 || User32.GetKeyState(WinApi.VK_RWIN) < 0) modifiers |= ImpellerKeyModifiers.Meta;
		return modifiers;
	}

	static ImpellerPointerButtons HeldButtons(uint flags)
	{
		var buttons = ImpellerPointerButtons.None;
		if ((flags & WinApi.POINTER_FLAG_FIRSTBUTTON) != 0) buttons |= ImpellerPointerButtons.Primary;
		if ((flags & WinApi.POINTER_FLAG_SECONDBUTTON) != 0) buttons |= ImpellerPointerButtons.Secondary;
		if ((flags & WinApi.POINTER_FLAG_THIRDBUTTON) != 0) buttons |= ImpellerPointerButtons.Middle;
		return buttons;
	}

	/// <summary>POINTER_BUTTON_CHANGE_TYPE: which button went down (true) or up (false), if any.</summary>
	static (ImpellerPointerButtons Button, bool Down)? ButtonChange(int change) => change switch
	{
		1 => (ImpellerPointerButtons.Primary, true),
		2 => (ImpellerPointerButtons.Primary, false),
		3 => (ImpellerPointerButtons.Secondary, true),
		4 => (ImpellerPointerButtons.Secondary, false),
		5 => (ImpellerPointerButtons.Middle, true),
		6 => (ImpellerPointerButtons.Middle, false),
		_ => null,
	};

	bool OnPointer(uint msg, nint wParam)
	{
		if (_root is not { } root)
			return false;
		var id = (uint)WinApi.LoWord(wParam);
		POINTER_INFO info;
		if (User32.GetPointerInfo(id, &info) == 0)
			return false;
		var device = info.PointerType switch
		{
			WinApi.PT_TOUCH => ImpellerPointerDevice.Touch,
			WinApi.PT_PEN => ImpellerPointerDevice.Pen,
			_ => ImpellerPointerDevice.Mouse,
		};

		if (msg == WinApi.WM_POINTERLEAVE)
		{
			if (device != ImpellerPointerDevice.Touch)
				root.OnPointerExitedWindow();
			return true;
		}
		// Touch and pen pointers captured by another window; a mouse capture change is the window's own doing.
		if (msg == WinApi.WM_POINTERCAPTURECHANGED || (info.PointerFlags & WinApi.POINTER_FLAG_CANCELED) != 0)
		{
			if (device != ImpellerPointerDevice.Mouse || (info.PointerFlags & WinApi.POINTER_FLAG_CANCELED) != 0)
				root.OnPointerCanceled(id);
			return true;
		}

		// WM_MOUSELEAVE as well as WM_POINTERLEAVE: hover must end however the mouse leaves.
		if (device == ImpellerPointerDevice.Mouse)
			TrackMouseLeave();
		var position = ClientDips(info.PixelLocation);
		var modifiers = Modifiers();
		var change = ButtonChange(info.ButtonChangeType);
		if (change is { Down: true } down)
		{
			TakeFocusBack();
			if (device == ImpellerPointerDevice.Mouse)
				User32.SetCapture(_hwnd);
			root.OnPointerPressed(id, position, device, down.Button, modifiers);
		}
		else if (change is { Down: false } up)
		{
			root.OnPointerReleased(id, position, device, up.Button, modifiers);
			if (device == ImpellerPointerDevice.Mouse && HeldButtons(info.PointerFlags) == ImpellerPointerButtons.None && User32.GetCapture() == _hwnd)
				User32.ReleaseCapture();
		}
		else
		{
			root.OnPointerMoved(id, position, device, HeldButtons(info.PointerFlags), modifiers);
		}
		return true;
	}

	void OnWheel(nint wParam, nint lParam, bool horizontal)
	{
		if (_root is not { } root)
			return;
		var screen = new POINT { X = WinApi.SignedLoWord(lParam), Y = WinApi.SignedHiWord(lParam) };
		uint lines = 3;
		User32.SystemParametersInfoW(horizontal ? WinApi.SPI_GETWHEELSCROLLCHARS : WinApi.SPI_GETWHEELSCROLLLINES, 0, &lines, 0);
		var raw = WinApi.SignedHiWord(wParam);
		var delta = WindowsUnits.WheelDelta(raw, horizontal, lines == uint.MaxValue ? -1 : (int)lines, horizontal ? Size.Width : Size.Height);
		root.OnPointerWheel(ClientDips(screen), delta, Modifiers(), WindowsUnits.IsPreciseWheel(raw));
	}

	/// <summary>Asks for one WM_MOUSELEAVE when the mouse next leaves the client area.</summary>
	void TrackMouseLeave()
	{
		if (_trackingMouseLeave)
			return;
		var track = new TRACKMOUSEEVENT { Size = (uint)sizeof(TRACKMOUSEEVENT), Flags = WinApi.TME_LEAVE, HwndTrack = _hwnd };
		_trackingMouseLeave = User32.TrackMouseEvent(&track) != 0;
	}

	/// <summary>
	/// The classic mouse messages, which arrive when EnableMouseInPointer isn't available (or a WM_POINTER message
	/// couldn't be read and went on to DefWindowProc), and WM_MOUSELEAVE.
	/// </summary>
	void OnLegacyMouse(uint msg, nint lParam)
	{
		if (_root is not { } root)
			return;
		if (msg == WinApi.WM_MOUSELEAVE)
		{
			_trackingMouseLeave = false;
			root.OnPointerExitedWindow();
			return;
		}
		TrackMouseLeave();
		var position = WindowsUnits.ToDips(WinApi.SignedLoWord(lParam), WinApi.SignedHiWord(lParam), _scale);
		var modifiers = Modifiers();
		var (button, down) = msg switch
		{
			WinApi.WM_LBUTTONDOWN => (ImpellerPointerButtons.Primary, (bool?)true),
			WinApi.WM_LBUTTONUP => (ImpellerPointerButtons.Primary, false),
			WinApi.WM_RBUTTONDOWN => (ImpellerPointerButtons.Secondary, true),
			WinApi.WM_RBUTTONUP => (ImpellerPointerButtons.Secondary, false),
			WinApi.WM_MBUTTONDOWN => (ImpellerPointerButtons.Middle, true),
			WinApi.WM_MBUTTONUP => (ImpellerPointerButtons.Middle, false),
			_ => (ImpellerPointerButtons.None, (bool?)null),
		};
		if (down == true)
		{
			TakeFocusBack();
			_mouseButtons |= button;
			User32.SetCapture(_hwnd);
			root.OnPointerPressed(1, position, ImpellerPointerDevice.Mouse, button, modifiers);
		}
		else if (down == false)
		{
			_mouseButtons &= ~button;
			if (_mouseButtons == ImpellerPointerButtons.None)
				User32.ReleaseCapture();
			root.OnPointerReleased(1, position, ImpellerPointerDevice.Mouse, button, modifiers);
		}
		else
		{
			root.OnPointerMoved(1, position, ImpellerPointerDevice.Mouse, _mouseButtons, modifiers);
		}
	}

	// ── Drags from outside the app (IWin32DropSink): points are client pixels, the scene's are DIPs ──

	void IWin32DropSink.DragEnter(string? text, IReadOnlyList<string> paths)
	{
		_externalDrag?.Leave();
		_externalDrag = _root is { } root ? new ImpellerExternalDrag(root, text, Files(paths)) : null;
	}

	DataPackageOperation IWin32DropSink.DragOver(int x, int y)
		=> _externalDrag?.Over(WindowsUnits.ToDips(x, y, _scale)) ?? DataPackageOperation.None;

	void IWin32DropSink.DragLeave()
	{
		_externalDrag?.Leave();
		_externalDrag = null;
	}

	void IWin32DropSink.Drop(int x, int y, string? text, IReadOnlyList<string> paths, bool accept)
	{
		var drag = _externalDrag;
		_externalDrag = null;
		if (drag is null)
			return;
		if (!accept)
		{
			drag.Leave();
			return;
		}
		drag.Drop(WindowsUnits.ToDips(x, y, _scale), text, Files(paths)).ContinueWith(
			t => ImpellerDiagnostics.ReportUnhandled("drop", t.Exception!), CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
	}

	static List<ImpellerDroppedFile> Files(IReadOnlyList<string> paths) => paths.Select(path => ImpellerDroppedFile.FromPath(path)).ToList();

	// ── Keyboard ────────────────────────────────────────────────────────────

	/// <summary>The key's KeyboardEvent.key name: a named key, or what the layout types for it with Ctrl and Alt up.</summary>
	static string KeyName(int virtualKey, int scanCode)
	{
		if (WindowsKeys.NamedKey(virtualKey) is { } named)
			return named;
		var state = stackalloc byte[256];
		User32.GetKeyboardState(state);
		// Ctrl+A names "a", as on the web; AltGr (Ctrl+Alt together) keeps both, since it picks the character.
		var altGr = (state[WinApi.VK_CONTROL] & 0x80) != 0 && (state[WinApi.VK_MENU] & 0x80) != 0;
		if (!altGr)
		{
			state[WinApi.VK_CONTROL] = state[0xA2] = state[0xA3] = 0;
			state[WinApi.VK_MENU] = state[0xA4] = state[0xA5] = 0;
		}
		var buffer = stackalloc char[8];
		// Flag 4: don't change the keyboard's dead-key state (Windows 10 1607+), so the WM_CHAR that follows still composes.
		var count = User32.ToUnicodeEx((uint)virtualKey, (uint)scanCode, state, buffer, 8, 4, User32.GetKeyboardLayout(0));
		return WindowsKeys.KeyName(virtualKey, count > 0 ? new string(buffer, 0, count) : null, isDeadKey: count < 0);
	}

	bool OnKeyDown(int virtualKey, nint lParam)
	{
		_suppressChar = false;
		if (_root is not { } root)
			return false;
		var (scanCode, extended) = WindowsKeys.ScanCode(lParam);
		var name = KeyName(virtualKey, scanCode);
		if (name.Length == 0)
			return false;
		var modifiers = Modifiers();
		var code = WindowsKeys.Code(scanCode, extended);
		// The scene first (focused view, shortcuts, the drawn menus), then the native menu bar's accelerators.
		var handled = root.OnKeyDown(name, modifiers, WindowsKeys.IsRepeat(lParam), code) || _menu.TryAccelerator(name, modifiers, code);
		// A key the scene took doesn't also type (its WM_CHAR follows from TranslateMessage).
		_suppressChar = handled;
		return handled;
	}

	bool OnKeyUp(int virtualKey, nint lParam)
	{
		if (_root is not { } root)
			return false;
		var (scanCode, extended) = WindowsKeys.ScanCode(lParam);
		var name = KeyName(virtualKey, scanCode);
		return name.Length > 0 && root.OnKeyUp(name, Modifiers(), WindowsKeys.Code(scanCode, extended));
	}

	void OnChar(char c)
	{
		if (_suppressChar || _root is not { } root)
			return;
		var text = WindowsKeys.AppendChar(ref _highSurrogate, c);
		if (text is not null && root.IsTextInputFocused)
			root.OnTextInput(text);
	}
}
