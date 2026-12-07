using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// What a platform gives one window of the Skia backend: a GPU surface the size of the window, input, and a few
/// services drawn UI can't provide itself (the on-screen keyboard and input method, the clipboard, cursors).
/// Each host (browser canvas, NSView, UIView, Android SurfaceView, GTK, Win32) implements it.
/// </summary>
public interface ISkiaWindowHost
{
	/// <summary>Connects the window's scene: the host forwards input to it and calls <see cref="SkiaRoot.RenderFrame"/>.</summary>
	void Attach(SkiaRoot root);

	/// <summary>Size of the drawable area in device-independent units.</summary>
	Size Size { get; }

	/// <summary>Device pixels per device-independent unit.</summary>
	double Scale { get; }

	/// <summary>Asks for <see cref="SkiaRoot.RenderFrame"/> to be called at the next display refresh.</summary>
	void RequestFrame();

	void SetCursor(SkiaCursor cursor);

	void SetTitle(string? title);

	/// <summary>
	/// A text field gained focus (show the on-screen keyboard and route the input method to it), moved its caret, or
	/// lost focus (<paramref name="state"/> is null: hide the keyboard).
	/// </summary>
	void UpdateTextInput(SkiaTextInputState? state);

	ISkiaClipboard Clipboard { get; }

	/// <summary>Closes the platform window.</summary>
	void Close();
}

/// <summary>
/// Implemented by hosts with a system menu bar (macOS): a page's MenuBarItems go there instead of the bar the backend
/// draws along the top of the window.
/// </summary>
public interface ISkiaNativeMenuBar
{
	void SetMenuBar(IReadOnlyList<IMenuBarItem> items);
}

/// <summary>Implemented by hosts whose windows can be placed: Window.X/Y/Width/Height move and resize them.</summary>
public interface ISkiaPositionedWindowHost
{
	/// <summary>Where the window's content is, in the host's coordinates (the screen, or the page for framed windows).</summary>
	Rect WindowFrame { get; }

	void SetWindowFrame(Rect frame);
}

/// <summary>The focused text field, as the host's input method sees it.</summary>
public sealed record SkiaTextInputState(Rect CaretBounds, Keyboard? Keyboard, bool IsMultiline, bool IsPassword, string Text, int SelectionStart, int SelectionLength);

public interface ISkiaClipboard
{
	Task<string?> GetTextAsync();

	Task SetTextAsync(string? text);
}

/// <summary>A clipboard that lives only in this process, for hosts without one.</summary>
public sealed class InProcessClipboard : ISkiaClipboard
{
	string? _text;

	public Task<string?> GetTextAsync() => Task.FromResult(_text);

	public Task SetTextAsync(string? text)
	{
		_text = text;
		return Task.CompletedTask;
	}
}
