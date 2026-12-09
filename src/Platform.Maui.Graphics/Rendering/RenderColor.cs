using System.Globalization;

namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>An unpremultiplied 32-bit ARGB color (8 bits per channel), as the drawn backend passes colors to renderers.</summary>
public readonly struct RenderColor : IEquatable<RenderColor>
{
	public static readonly RenderColor Empty;

	readonly uint _argb;

	public RenderColor(uint argb) => _argb = argb;

	public RenderColor(byte red, byte green, byte blue, byte alpha) => _argb = (uint)(alpha << 24 | red << 16 | green << 8 | blue);

	public RenderColor(byte red, byte green, byte blue) : this(red, green, blue, 255)
	{
	}

	public byte Alpha => (byte)(_argb >> 24);
	public byte Red => (byte)(_argb >> 16);
	public byte Green => (byte)(_argb >> 8);
	public byte Blue => (byte)_argb;

	public RenderColor WithAlpha(byte alpha) => new(Red, Green, Blue, alpha);
	public RenderColor WithRed(byte red) => new(red, Green, Blue, Alpha);
	public RenderColor WithGreen(byte green) => new(Red, green, Blue, Alpha);
	public RenderColor WithBlue(byte blue) => new(Red, Green, blue, Alpha);

	/// <summary>Parses #RGB, #ARGB, #RRGGBB or #AARRGGBB (the # is optional).</summary>
	public static RenderColor Parse(string hexString)
	{
		if (!TryParse(hexString, out var color))
			throw new ArgumentException($"Invalid hexadecimal color string: {hexString}", nameof(hexString));
		return color;
	}

	public static bool TryParse(string? hexString, out RenderColor color)
	{
		color = Empty;
		if (string.IsNullOrWhiteSpace(hexString))
			return false;
		var hex = hexString.AsSpan().Trim();
		if (hex.Length > 0 && hex[0] == '#')
			hex = hex[1..];
		if (!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
			return false;
		switch (hex.Length)
		{
			case 3:
			{
				var r = (byte)((value >> 8) & 0xF);
				var g = (byte)((value >> 4) & 0xF);
				var b = (byte)(value & 0xF);
				color = new RenderColor((byte)(r << 4 | r), (byte)(g << 4 | g), (byte)(b << 4 | b));
				return true;
			}
			case 4:
			{
				var a = (byte)((value >> 12) & 0xF);
				var r = (byte)((value >> 8) & 0xF);
				var g = (byte)((value >> 4) & 0xF);
				var b = (byte)(value & 0xF);
				color = new RenderColor((byte)(r << 4 | r), (byte)(g << 4 | g), (byte)(b << 4 | b), (byte)(a << 4 | a));
				return true;
			}
			case 6:
				color = new RenderColor(0xFF000000u | value);
				return true;
			case 8:
				color = new RenderColor(value);
				return true;
			default:
				return false;
		}
	}

	public static explicit operator uint(RenderColor color) => color._argb;
	public static explicit operator RenderColor(uint argb) => new(argb);
	public static bool operator ==(RenderColor a, RenderColor b) => a._argb == b._argb;
	public static bool operator !=(RenderColor a, RenderColor b) => a._argb != b._argb;

	public bool Equals(RenderColor other) => _argb == other._argb;
	public override bool Equals(object? obj) => obj is RenderColor c && c._argb == _argb;
	public override int GetHashCode() => (int)_argb;
	public override string ToString() => $"#{Alpha:x2}{Red:x2}{Green:x2}{Blue:x2}";
}

/// <summary>Named colors the backend uses.</summary>
public static class RenderColors
{
	public static readonly RenderColor Empty = new(0x00000000);
	public static readonly RenderColor Transparent = new(0x00FFFFFF);
	public static readonly RenderColor Black = new(0xFF000000);
	public static readonly RenderColor White = new(0xFFFFFFFF);
	public static readonly RenderColor Gray = new(0xFF808080);
	public static readonly RenderColor Red = new(0xFFFF0000);
	public static readonly RenderColor Green = new(0xFF008000);
	public static readonly RenderColor Blue = new(0xFF0000FF);
}
