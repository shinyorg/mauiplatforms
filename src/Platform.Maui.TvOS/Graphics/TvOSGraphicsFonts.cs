using System.Collections.Concurrent;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS;

/// <summary>
/// Maps Microsoft.Maui.Graphics fonts (<see cref="IFont"/>: a family name, a CSS-style weight and a style) to UIFonts
/// for <see cref="TvOSCanvas"/>. The default font (Microsoft.Maui.Graphics' "Arial", or no name), "System" and the
/// generic sans-serif names become the system font (SF Pro) at the requested weight; other names go through
/// <see cref="UIFont.FromName"/>, which knows the fonts in the bundle (UIAppFonts) and the ones tvOS ships.
/// </summary>
static class TvOSGraphicsFonts
{
    readonly record struct Key(string? Name, int Weight, FontStyleType Style, float Size);

    // Drawables ask for the same handful of fonts every frame: keep them rather than hit CoreText each time.
    static readonly ConcurrentDictionary<Key, UIFont> Cache = new();

    public static UIFont Get(IFont? font, float size)
    {
        if (size <= 0)
            size = TvOSCanvas.DefaultFontSize;
        var key = new Key(font?.Name, font?.Weight ?? FontWeights.Regular, font?.StyleType ?? FontStyleType.Normal, size);
        return Cache.GetOrAdd(key, Create);
    }

    static UIFont Create(Key key)
    {
        var size = (nfloat)key.Size;
        var font = (IsSystemName(key.Name) ? null : UIFont.FromName(key.Name!, size))
            ?? UIFont.SystemFontOfSize(size, Weight(key.Weight))
            ?? UIFont.SystemFontOfSize(size)!;

        if (key.Style is FontStyleType.Italic or FontStyleType.Oblique)
        {
            var descriptor = font.FontDescriptor.CreateWithTraits(font.FontDescriptor.SymbolicTraits | UIFontDescriptorSymbolicTraits.Italic);
            if (descriptor != null)
                font = UIFont.FromDescriptor(descriptor, size) ?? font;
        }
        return font;
    }

    static bool IsSystemName(string? name) =>
        string.IsNullOrEmpty(name)
        || name == Microsoft.Maui.Graphics.Font.Default.Name
        || string.Equals(name, "System", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "sans-serif", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "system-ui", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, ".SFUI", StringComparison.OrdinalIgnoreCase);

    /// <summary>A CSS weight (100 thin ... 900 black) as the nearest UIFont weight.</summary>
    static UIFontWeight Weight(int weight) => weight switch
    {
        <= 150 => UIFontWeight.UltraLight,
        <= 250 => UIFontWeight.Thin,
        <= 350 => UIFontWeight.Light,
        <= 450 => UIFontWeight.Regular,
        <= 550 => UIFontWeight.Medium,
        <= 650 => UIFontWeight.Semibold,
        <= 750 => UIFontWeight.Bold,
        <= 850 => UIFontWeight.Heavy,
        _ => UIFontWeight.Black,
    };
}
