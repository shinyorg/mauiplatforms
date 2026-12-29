using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller.Windows;

/// <summary>
/// DPI and wheel arithmetic for the Win32 host. Platform-neutral (unit-tested off Windows): Windows reports pixels
/// and a DPI per monitor, the scene works in device-independent units (1/96 inch, as MAUI's WinUI backend does).
/// </summary>
public static class WindowsUnits
{
	/// <summary>The DPI Windows treats as 100% scale.</summary>
	public const int BaseDpi = 96;

	/// <summary>Device pixels per device-independent unit at <paramref name="dpi"/> (1.5 at 144 DPI).</summary>
	public static double Scale(uint dpi) => dpi == 0 ? 1 : dpi / (double)BaseDpi;

	/// <summary>Device-independent units to whole pixels (rounded, never below zero).</summary>
	public static int ToPixels(double dips, double scale) => (int)Math.Max(0, Math.Round(dips * scale, MidpointRounding.AwayFromZero));

	/// <summary>A pixel position (client or screen) in device-independent units.</summary>
	public static Point ToDips(int x, int y, double scale) => new(x / scale, y / scale);

	/// <summary>A pixel size in device-independent units.</summary>
	public static Size SizeToDips(int width, int height, double scale) => new(width / scale, height / scale);

	/// <summary>
	/// How far one wheel line scrolls, in device-independent units: with Windows' default of 3 lines per notch a notch
	/// scrolls 100 units, as browsers on Windows do.
	/// </summary>
	public const double WheelLine = 100.0 / 3.0;

	/// <summary>
	/// A WM_MOUSEWHEEL / WM_MOUSEHWHEEL delta (multiples of 120 per notch, finer on precision touchpads) as the scene's
	/// wheel delta: positive Y reveals what is below (Windows' positive vertical delta is a scroll up, so it flips),
	/// positive X reveals what is to the right (as Windows' horizontal delta already does).
	/// <paramref name="linesPerNotch"/> is SPI_GETWHEELSCROLLLINES (or SPI_GETWHEELSCROLLCHARS horizontally); -1
	/// (WHEEL_PAGESCROLL) scrolls a page, taken as <paramref name="pageSize"/>.
	/// </summary>
	/// <summary>
	/// A precision touchpad's (or a smooth-scrolling wheel's) message: a delta that isn't whole notches of 120. Such
	/// scrolls may overscroll; a notched wheel's never do.
	/// </summary>
	public static bool IsPreciseWheel(int wheelDelta) => wheelDelta % 120 != 0;

	public static Vector2 WheelDelta(int wheelDelta, bool horizontal, int linesPerNotch, double pageSize)
	{
		var notches = wheelDelta / 120.0;
		var distance = linesPerNotch < 0 ? notches * pageSize : notches * Math.Max(1, linesPerNotch) * WheelLine;
		return horizontal ? new Vector2(distance, 0) : new Vector2(0, -distance);
	}

	/// <summary>
	/// Settings › Accessibility › Text size as a text scale: the TextScaleFactor percentage (100–225) over 100, 1 when
	/// it's unset or out of range.
	/// </summary>
	public static double TextScale(int? textScaleFactor) => textScaleFactor is >= 100 and <= 225 ? textScaleFactor.Value / 100.0 : 1;
}
