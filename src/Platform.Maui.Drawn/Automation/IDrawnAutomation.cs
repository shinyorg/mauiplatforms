namespace Microsoft.Maui.Platform.Drawn.Automation;

/// <summary>
/// Test and tooling access to a drawn backend's windows (<see cref="IDrawnPlatform.Automation"/>): where a view is,
/// what the window looks like, and input sent straight into the scene. Input goes through the backend's own pointer,
/// gesture, focus and keyboard handling, exactly as the host's events do, but never through the operating system: it
/// moves no real pointer and needs no window focus, so it works headless. Call everything on the UI thread.
/// </summary>
public interface IDrawnAutomation
{
	/// <summary>The window that draws <paramref name="view"/>, or null when the view isn't in a drawn window.</summary>
	IDrawnAutomationWindow? WindowOf(IView view);
}

/// <summary>One drawn window (a backend root). Coordinates are the window's own, in device-independent units.</summary>
public interface IDrawnAutomationWindow
{
	/// <summary>The window's size.</summary>
	Size Size { get; }

	/// <summary>Device pixels per unit.</summary>
	double Scale { get; }

	/// <summary>The view's bounds in the window (the box around them when the view is transformed), or null when the view isn't in this window.</summary>
	Rect? BoundsOf(IView view);

	/// <summary>
	/// Whether input at <paramref name="point"/> reaches <paramref name="view"/>: the node the window hits there is the
	/// view's own node or one of its descendants (nothing above it, such as a popup, takes the input).
	/// </summary>
	bool Reaches(IView view, Point point);

	/// <summary>The window drawn into a PNG at its scale, cropped to <paramref name="crop"/> when given; null when the backend can't draw off screen here.</summary>
	byte[]? SnapshotPng(Rect? crop = null);

	/// <summary>A pointer pressed at <paramref name="point"/>. Returns whether the scene handled it.</summary>
	bool PointerPressed(long id, Point point, DrawnPointerDevice device, DrawnPointerButtons button = DrawnPointerButtons.Primary, DrawnKeyModifiers modifiers = DrawnKeyModifiers.None);

	/// <summary>A pointer moved to <paramref name="point"/> (with <paramref name="buttons"/> held).</summary>
	bool PointerMoved(long id, Point point, DrawnPointerDevice device, DrawnPointerButtons buttons, DrawnKeyModifiers modifiers = DrawnKeyModifiers.None);

	/// <summary>A pointer released at <paramref name="point"/>.</summary>
	bool PointerReleased(long id, Point point, DrawnPointerDevice device, DrawnPointerButtons button = DrawnPointerButtons.Primary, DrawnKeyModifiers modifiers = DrawnKeyModifiers.None);

	/// <summary>A pointer gesture cancelled (the host lost it).</summary>
	void PointerCanceled(long id);

	/// <summary>A scroll wheel or trackpad delta at <paramref name="point"/>, in units; positive Y scrolls the content up (towards its end).</summary>
	bool Wheel(Point point, double deltaX, double deltaY, DrawnKeyModifiers modifiers = DrawnKeyModifiers.None);

	/// <summary>A key pressed: a DOM-style key name ("Enter", "ArrowDown", "a").</summary>
	bool KeyDown(string key, DrawnKeyModifiers modifiers = DrawnKeyModifiers.None, string? code = null);

	/// <summary>A key released.</summary>
	bool KeyUp(string key, DrawnKeyModifiers modifiers = DrawnKeyModifiers.None, string? code = null);

	/// <summary>Text typed into the focused text field.</summary>
	void TextInput(string text);

	/// <summary>Gives <paramref name="view"/>'s node the keyboard focus; returns whether it took it.</summary>
	bool Focus(IView view);

	/// <summary>Asks for the next frame and runs <paramref name="callback"/> before it is drawn.</summary>
	void RequestAnimationFrame(Action<TimeSpan> callback);
}
