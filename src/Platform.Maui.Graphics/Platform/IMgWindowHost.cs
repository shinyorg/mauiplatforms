using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>
/// What a platform gives one window of the Mg backend: a GPU surface the size of the window, input, and a few
/// services drawn UI can't provide itself (the on-screen keyboard and input method, the clipboard, cursors).
/// Each host (browser canvas, NSView, UIView, Android SurfaceView, GTK, Win32) implements it.
/// </summary>
public interface IMgWindowHost
{
	/// <summary>Connects the window's scene: the host forwards input to it and calls <see cref="MgRoot.RenderFrame"/>.</summary>
	void Attach(MgRoot root);

	/// <summary>Size of the drawable area in device-independent units.</summary>
	Size Size { get; }

	/// <summary>
	/// How far the system's UI reaches into the drawable area from each edge, in device-independent units: the status
	/// bar, notch or camera cutout, home indicator, navigation bar or side rail of a phone. The scene covers the whole
	/// area and pads pages and layouts by these as .NET MAUI's SafeAreaEdges ask (<see cref="MgSafeArea"/>). Zero
	/// for windows with nothing over them (the desktop hosts, the browser).
	/// </summary>
	Thickness SafeAreaInsets => default;

	/// <summary>Device pixels per device-independent unit.</summary>
	double Scale { get; }

	/// <summary>Asks for <see cref="MgRoot.RenderFrame"/> to be called at the next display refresh.</summary>
	void RequestFrame();

	void SetCursor(MgCursor cursor);

	void SetTitle(string? title);

	/// <summary>
	/// A text field gained focus (show the on-screen keyboard and route the input method to it), moved its caret, or
	/// lost focus (<paramref name="state"/> is null: hide the keyboard).
	/// </summary>
	void UpdateTextInput(MgTextInputState? state);

	IMgClipboard Clipboard { get; }

	/// <summary>Closes the platform window.</summary>
	void Close();
}

/// <summary>
/// Implemented by hosts with a system menu bar (macOS): a page's MenuBarItems go there instead of the bar the backend
/// draws along the top of the window.
/// </summary>
public interface IMgNativeMenuBar
{
	void SetMenuBar(IReadOnlyList<IMenuBarItem> items);
}

/// <summary>Implemented by hosts whose windows can be placed: Window.X/Y/Width/Height move and resize them.</summary>
public interface IMgPositionedWindowHost
{
	/// <summary>Where the window's content is, in the host's coordinates (the screen, or the page for framed windows).</summary>
	Rect WindowFrame { get; }

	void SetWindowFrame(Rect frame);
}

/// <summary>
/// Implemented by hosts that can show a window fullscreen: macOS (the window's own full-screen space), iOS (the status
/// bar and home indicator hidden) and the web (the Fullscreen API on the page's host element). Controls with a drawn
/// fullscreen mode (MediaElement's modal page) call it as they enter and leave that mode.
/// </summary>
public interface IMgFullScreenWindowHost
{
	/// <summary>Whether the window is fullscreen now (however it got there: the user can leave it from the system's UI).</summary>
	bool IsFullScreen { get; }

	/// <summary>Asks for the window to enter or leave fullscreen. It may happen later (an animation) or not at all.</summary>
	void SetFullScreen(bool fullScreen);

	/// <summary><see cref="IsFullScreen"/> changed, on the UI thread.</summary>
	event EventHandler? FullScreenChanged;
}

/// <summary>The focused text field, as the host's input method sees it.</summary>
public sealed record MgTextInputState(Rect CaretBounds, Keyboard? Keyboard, bool IsMultiline, bool IsPassword, string Text, int SelectionStart, int SelectionLength)
{
	/// <summary>Whether the input method may suggest and autocorrect words (MAUI's IsTextPredictionEnabled).</summary>
	public bool IsTextPredictionEnabled { get; init; } = true;

	/// <summary>Whether the input method may mark misspelled words (MAUI's IsSpellCheckEnabled).</summary>
	public bool IsSpellCheckEnabled { get; init; } = true;

	/// <summary>What the field holds as the platform's password AutoFill sees it (set by the root from the fields around it).</summary>
	public MgTextContentKind ContentKind { get; init; }

	/// <summary>The return key the field asks for (MAUI's ReturnType); Default lets the host pick (Done for a single line).</summary>
	public ReturnType ReturnType { get; init; }
}

/// <summary>
/// What a single-line text field holds, for the platform's password AutoFill: a login form's username and password,
/// told apart by the fields around them (a field just before a password field is its username, two password fields
/// in a row are a new password and its confirmation).
/// </summary>
public enum MgTextContentKind
{
	Text,
	Username,
	Password,
	NewPassword,
}

public interface IMgClipboard
{
	Task<string?> GetTextAsync();

	Task SetTextAsync(string? text);
}

/// <summary>A clipboard that lives only in this process, for hosts without one.</summary>
public sealed class InProcessClipboard : IMgClipboard
{
	string? _text;

	public Task<string?> GetTextAsync() => Task.FromResult(_text);

	public Task SetTextAsync(string? text)
	{
		_text = text;
		return Task.CompletedTask;
	}
}
