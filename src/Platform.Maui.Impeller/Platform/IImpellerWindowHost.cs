using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// What a platform gives one window of the Impeller backend: a GPU surface the size of the window, input, and a few
/// services drawn UI can't provide itself (the on-screen keyboard and input method, the clipboard, cursors).
/// Each host (browser canvas, NSView, UIView, Android SurfaceView, GTK, Win32) implements it.
/// </summary>
public interface IImpellerWindowHost
{
	/// <summary>Connects the window's scene: the host forwards input to it and calls <see cref="ImpellerRoot.RenderFrame"/>.</summary>
	void Attach(ImpellerRoot root);

	/// <summary>Size of the drawable area in device-independent units.</summary>
	Size Size { get; }

	/// <summary>
	/// How far the system's UI reaches into the drawable area from each edge, in device-independent units: the status
	/// bar, notch or camera cutout, home indicator, navigation bar or side rail of a phone. The scene covers the whole
	/// area and pads pages and layouts by these as .NET MAUI's SafeAreaEdges ask (<see cref="ImpellerSafeArea"/>). Zero
	/// for windows with nothing over them (the desktop hosts, the browser).
	/// </summary>
	Thickness SafeAreaInsets => default;

	/// <summary>Device pixels per device-independent unit.</summary>
	double Scale { get; }

	/// <summary>Asks for <see cref="ImpellerRoot.RenderFrame"/> to be called at the next display refresh.</summary>
	void RequestFrame();

	void SetCursor(ImpellerCursor cursor);

	void SetTitle(string? title);

	/// <summary>
	/// A text field gained focus (show the on-screen keyboard and route the input method to it), moved its caret, or
	/// lost focus (<paramref name="state"/> is null: hide the keyboard).
	/// </summary>
	void UpdateTextInput(ImpellerTextInputState? state);

	IImpellerClipboard Clipboard { get; }

	/// <summary>Closes the platform window.</summary>
	void Close();
}

/// <summary>
/// Implemented by hosts with a system menu bar (macOS): a page's MenuBarItems go there instead of the bar the backend
/// draws along the top of the window.
/// </summary>
public interface IImpellerNativeMenuBar
{
	void SetMenuBar(IReadOnlyList<IMenuBarItem> items);
}

/// <summary>Implemented by hosts whose windows can be placed: Window.X/Y/Width/Height move and resize them.</summary>
public interface IImpellerPositionedWindowHost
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
public interface IImpellerFullScreenWindowHost
{
	/// <summary>Whether the window is fullscreen now (however it got there: the user can leave it from the system's UI).</summary>
	bool IsFullScreen { get; }

	/// <summary>Asks for the window to enter or leave fullscreen. It may happen later (an animation) or not at all.</summary>
	void SetFullScreen(bool fullScreen);

	/// <summary><see cref="IsFullScreen"/> changed, on the UI thread.</summary>
	event EventHandler? FullScreenChanged;
}

/// <summary>The focused text field, as the host's input method sees it.</summary>
public sealed record ImpellerTextInputState(Rect CaretBounds, Keyboard? Keyboard, bool IsMultiline, bool IsPassword, string Text, int SelectionStart, int SelectionLength)
{
	/// <summary>Whether the input method may suggest and autocorrect words (MAUI's IsTextPredictionEnabled).</summary>
	public bool IsTextPredictionEnabled { get; init; } = true;

	/// <summary>Whether the input method may mark misspelled words (MAUI's IsSpellCheckEnabled).</summary>
	public bool IsSpellCheckEnabled { get; init; } = true;

	/// <summary>What the field holds as the platform's password AutoFill sees it (set by the root from the fields around it).</summary>
	public ImpellerTextContentKind ContentKind { get; init; }

	/// <summary>The return key the field asks for (MAUI's ReturnType); Default lets the host pick (Done for a single line).</summary>
	public ReturnType ReturnType { get; init; }
}

/// <summary>
/// What a single-line text field holds, for the platform's password AutoFill: a login form's username and password,
/// told apart by the fields around them (a field just before a password field is its username, two password fields
/// in a row are a new password and its confirmation).
/// </summary>
public enum ImpellerTextContentKind
{
	Text,
	Username,
	Password,
	NewPassword,
}

/// <summary>
/// The focused text field as an input method that reads and rewrites the text around the caret sees it (iOS's
/// UITextInput: autocorrection, dictation, marked text). Offsets are UTF-16 indexes into the editing document: the
/// field's text with the input method's composition (marked text) in place of the selection it replaces. While there
/// is no composition the document is the field's text. A password field's document is bullets of the text's length.
/// </summary>
public interface IImpellerTextEditingClient
{
	/// <summary>The editing document.</summary>
	string EditingText { get; }

	/// <summary>The selection in the document (the caret when its length is 0); inside the marked range while composing.</summary>
	(int Start, int Length) EditingSelection { get; }

	/// <summary>Where the composition is in the document; null when there is none.</summary>
	(int Start, int Length)? EditingMarkedRange { get; }

	/// <summary>Selects a range of the document. A selection outside the marked range commits the composition first.</summary>
	void SetEditingSelection(int start, int length);

	/// <summary>Replaces a range of the document with committed text (a correction, dictation), committing any composition first.</summary>
	void ReplaceEditingText(int start, int length, string text);

	/// <summary>
	/// Sets the composition: it replaces the current composition, or the selection when there is none. The selection
	/// is placed inside it (offsets relative to its start). Empty text ends the composition without committing.
	/// </summary>
	void SetEditingMarkedText(string text, int selectionStart, int selectionLength);

	/// <summary>Commits the composition as typed text.</summary>
	void UnmarkEditingText();

	/// <summary>
	/// The rectangles a range of the document covers, one per line piece, in window coordinates; for an empty range,
	/// the caret's rectangle at that offset. Empty when the field isn't laid out.
	/// </summary>
	Rect[] GetEditingRangeRects(int start, int length);

	/// <summary>The document offset nearest a point in window coordinates; -1 when the field isn't laid out.</summary>
	int GetEditingOffsetAt(Point windowPoint);
}

public interface IImpellerClipboard
{
	Task<string?> GetTextAsync();

	Task SetTextAsync(string? text);
}

/// <summary>A clipboard that lives only in this process, for hosts without one.</summary>
public sealed class InProcessClipboard : IImpellerClipboard
{
	string? _text;

	public Task<string?> GetTextAsync() => Task.FromResult(_text);

	public Task SetTextAsync(string? text)
	{
		_text = text;
		return Task.CompletedTask;
	}
}
