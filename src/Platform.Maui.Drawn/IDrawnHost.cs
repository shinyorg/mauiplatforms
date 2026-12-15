using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Drawn;

/// <summary>
/// The backend side of a drawn control: what a <see cref="DrawnDecorator"/> or <see cref="DrawnRenderer"/> can ask
/// of the node that draws it. Each backend adapter implements it once.
/// </summary>
public interface IDrawnHost
{
	/// <summary>The backend's name: "Skia", "Impeller", "Maui.Graphics" or "Native".</summary>
	string Backend { get; }

	/// <summary>Repaints the control on the next frame.</summary>
	void Invalidate();

	/// <summary>Asks the layout to measure the control again (its natural size changed).</summary>
	void InvalidateMeasure();

	/// <summary>Calls <paramref name="callback"/> before the next frame, with the frame's time; ask again for the one after.</summary>
	void RequestAnimationFrame(Action<TimeSpan> callback);

	/// <summary>The window's pixels per device-independent unit.</summary>
	double DisplayScale { get; }

	/// <summary>True while the control has the keyboard focus.</summary>
	bool IsFocused { get; }

	/// <summary>Moves the keyboard focus to the control. False where the backend can't (the native GraphicsView).</summary>
	bool Focus();

	/// <summary>The control's size, as last arranged.</summary>
	Size Size { get; }

	/// <summary>The control's window, where it can go full screen; null elsewhere (or before the control is in a window).</summary>
	IDrawnFullScreenWindow? FullScreenWindow => null;
}
