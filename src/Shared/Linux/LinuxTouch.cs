namespace Microsoft.Maui.Platform.LinuxHost;

/// <summary>
/// Every finger on a touchscreen as its own pointer. GTK's GtkGestureDrag follows one touch sequence only; this reads
/// the raw touch events (a GtkEventControllerLegacy in the capture phase, so the drag gesture never sees touches) and
/// gives each sequence a pointer id of its own, so the scene's recognizers see two fingers for a pinch, as on the
/// touch platforms. A touchpad pinch (GDK_TOUCHPAD_PINCH, what GtkGestureZoom reads) becomes Ctrl+wheel steps, which is
/// how the scene's pinch recognizers already take a desktop zoom gesture (and how browsers report a trackpad pinch).
/// </summary>
sealed class LinuxTouchTracker
{
	public enum Phase
	{
		Began,
		Moved,
		Ended,
		Canceled,
	}

	// First touch pointer id: mice use 1, the drag gesture's touch 2.
	const long FirstId = 100;

	// SkiaGestureManager turns a Ctrl+wheel delta d into the scale exp(-d / 200); this inverts it.
	const double WheelPerScaleLog = 200;

	// GdkTouchpadGesturePhase
	const int PhaseBegin = 0;
	const int PhaseEnd = 2;

	readonly Dictionary<nint, long> _ids = new();
	long _next = FirstId;
	double _pinchScale = 1;

	/// <summary>
	/// Reads <paramref name="e"/>: true (handled) for a touch event, reported through <paramref name="report"/> with its
	/// position in <paramref name="target"/>'s coordinates, or a touchpad pinch, reported through
	/// <paramref name="pinch"/> as a vertical Ctrl+wheel delta at its position; false for anything else.
	/// </summary>
	public bool Handle(Gdk.Event e, Gtk.Widget window, Gtk.Widget target, Action<Phase, long, double, double, Gdk.ModifierType> report, Action<double, double, double, Gdk.ModifierType> pinch)
	{
		var type = e.GetEventType();
		if (type == Gdk.EventType.TouchpadPinch)
			return HandlePinch(e, window, target, pinch);
		Phase phase;
		switch (type)
		{
			case Gdk.EventType.TouchBegin:
				phase = Phase.Began;
				break;
			case Gdk.EventType.TouchUpdate:
				phase = Phase.Moved;
				break;
			case Gdk.EventType.TouchEnd:
				phase = Phase.Ended;
				break;
			case Gdk.EventType.TouchCancel:
				phase = Phase.Canceled;
				break;
			default:
				return false;
		}
		var key = SequenceKey(e);
		if (!_ids.TryGetValue(key, out var id))
		{
			// An update or end for a sequence that began elsewhere (over a web view): not ours.
			if (phase != Phase.Began)
				return true;
			id = _next++;
			_ids[key] = id;
		}
		if (phase is Phase.Ended or Phase.Canceled)
		{
			_ids.Remove(key);
			if (_ids.Count == 0)
				_next = FirstId;
		}
		e.GetPosition(out var x, out var y);
		GtkCoordinates.SurfaceToWidget(window.Handle.DangerousGetHandle(), target.Handle.DangerousGetHandle(), x, y, out var wx, out var wy);
		report(phase, id, wx, wy, e.GetModifierState());
		return true;
	}

	bool HandlePinch(Gdk.Event e, Gtk.Widget window, Gtk.Widget target, Action<double, double, double, Gdk.ModifierType> pinch)
	{
		var handle = e.Handle;
		var phase = GtkNative.TouchpadGesturePhase(handle);
		// The event's scale is relative to the gesture's start; each wheel step carries the change since the last one.
		var scale = phase == PhaseBegin ? 1 : GtkNative.TouchpadPinchScale(handle);
		if (phase == PhaseBegin)
			_pinchScale = 1;
		if (scale > 0 && _pinchScale > 0 && scale != _pinchScale)
		{
			e.GetPosition(out var x, out var y);
			GtkCoordinates.SurfaceToWidget(window.Handle.DangerousGetHandle(), target.Handle.DangerousGetHandle(), x, y, out var wx, out var wy);
			pinch(wx, wy, -WheelPerScaleLog * Math.Log(scale / _pinchScale), e.GetModifierState());
			_pinchScale = scale;
		}
		if (phase >= PhaseEnd)
			_pinchScale = 1;
		return true;
	}

	static nint SequenceKey(Gdk.Event e) => e.GetEventSequence() is { } sequence ? sequence.Handle.DangerousGetHandle() : 0;
}
