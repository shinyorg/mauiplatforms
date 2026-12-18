using Microsoft.Maui.Graphics;

namespace Platform.Maui.Themes;

/// <summary>Color arithmetic for building themes: mixing, WCAG contrast and the text color that reads on a fill.</summary>
public static class ThemeColors
{
	/// <summary><paramref name="from"/> moved <paramref name="amount"/> (0 to 1) of the way to <paramref name="to"/>, alpha included.</summary>
	public static Color Mix(Color from, Color to, double amount)
	{
		var t = (float)Math.Clamp(amount, 0, 1);
		return new Color(
			from.Red + (to.Red - from.Red) * t,
			from.Green + (to.Green - from.Green) * t,
			from.Blue + (to.Blue - from.Blue) * t,
			from.Alpha + (to.Alpha - from.Alpha) * t);
	}

	/// <summary>WCAG relative luminance, 0 (black) to 1 (white); alpha is ignored.</summary>
	public static double Luminance(Color color)
	{
		static double Channel(float c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
		return 0.2126 * Channel(color.Red) + 0.7152 * Channel(color.Green) + 0.0722 * Channel(color.Blue);
	}

	/// <summary>
	/// The WCAG contrast ratio of two colors, 1 to 21: 4.5 is the floor for body text, 3 for large text and for the edges
	/// of controls. A translucent <paramref name="foreground"/> is first laid over <paramref name="background"/>.
	/// </summary>
	public static double Contrast(Color foreground, Color background)
	{
		var shown = foreground.Alpha < 1 ? Mix(background, foreground.WithAlpha(1), foreground.Alpha) : foreground;
		var a = Luminance(shown);
		var b = Luminance(background);
		return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
	}

	/// <summary>White or near-black, whichever reads better on <paramref name="fill"/>.</summary>
	public static Color OnColor(Color fill)
	{
		var white = Colors.White;
		var black = Color.FromRgb(0x1C, 0x1B, 0x1F);
		return Contrast(white, fill) >= Contrast(black, fill) ? white : black;
	}

	/// <summary>
	/// <paramref name="color"/> lightened (on a dark <paramref name="background"/>) or darkened (on a light one) until
	/// it reaches <paramref name="ratio"/> against it, keeping its hue; unchanged if it already does.
	/// </summary>
	public static Color EnsureContrast(Color color, Color background, double ratio)
	{
		var toward = Luminance(background) < 0.5 ? Colors.White : Colors.Black;
		var result = color;
		for (var step = 1; step <= 20 && Contrast(result, background) < ratio; step++)
			result = Mix(color, toward, step / 20.0);
		return result;
	}
}
