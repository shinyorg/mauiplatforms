using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Shiny.Maui.Controls.Themes;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Shiny's own theme tokens (the ones every Shiny control reads through dynamic resources) retuned for a television:
/// the <see cref="TvTheme"/> palette, roughly double the type sizes, roomier spacing and rounder corners. Built on
/// Shiny's basic dark theme, so a token this doesn't set keeps its dark default. A TV is always dark: light and dark
/// are the same dictionary.
/// </summary>
/// <remarks>
/// <c>UseShinyTvControls()</c> installs it when the app is still on Shiny's default theme. Pick another with
/// <c>ShinyThemeManager.SetTheme(...)</c>.
/// </remarks>
public sealed class TvShinyTheme : IShinyTheme
{
    readonly ResourceDictionary dictionary;

    public TvShinyTheme(TvTheme? theme = null)
    {
        dictionary = Build(theme ?? TvTheme.Current);
    }

    public string Name => "Apple TV";
    public ResourceDictionary Light => dictionary;
    public ResourceDictionary Dark => dictionary;

    static ResourceDictionary Build(TvTheme tv)
    {
        var rd = new ResourceDictionary();
        rd.MergedDictionaries.Add(new BasicTheme().Dark);

        void Color(string key, Color value)
        {
            rd[key] = value;
            // every colour token has a brush twin with the same name under Shiny.Brush
            rd[key.Replace("Shiny.Color.", "Shiny.Brush.")] = new SolidColorBrush(value);
        }

        // palette
        Color(ShinyThemeKeys.Color.Primary, tv.Accent);
        Color(ShinyThemeKeys.Color.OnPrimary, Colors.White);
        Color(ShinyThemeKeys.Color.PrimaryContainer, tv.Accent.WithAlpha(0.28f));
        Color(ShinyThemeKeys.Color.OnPrimaryContainer, tv.TextPrimary);
        Color(ShinyThemeKeys.Color.Secondary, tv.TextSecondary);
        Color(ShinyThemeKeys.Color.OnSecondary, tv.Background);
        // selected chips and tonal fills: a deep accent that still reads as "on" from across the room
        Color(ShinyThemeKeys.Color.SecondaryContainer, Microsoft.Maui.Graphics.Color.FromArgb("#2A4A86"));
        Color(ShinyThemeKeys.Color.OnSecondaryContainer, tv.TextPrimary);
        Color(ShinyThemeKeys.Color.Background, tv.Background);
        Color(ShinyThemeKeys.Color.OnBackground, tv.TextPrimary);
        Color(ShinyThemeKeys.Color.Surface, tv.Surface);
        Color(ShinyThemeKeys.Color.OnSurface, tv.TextPrimary);
        Color(ShinyThemeKeys.Color.SurfaceVariant, tv.SurfaceRaised);
        Color(ShinyThemeKeys.Color.OnSurfaceVariant, tv.TextSecondary);
        Color(ShinyThemeKeys.Color.SurfaceContainerLowest, tv.Background);
        Color(ShinyThemeKeys.Color.SurfaceContainerLow, tv.Surface);
        Color(ShinyThemeKeys.Color.SurfaceContainer, tv.Surface);
        Color(ShinyThemeKeys.Color.SurfaceContainerHigh, tv.SurfaceRaised);
        Color(ShinyThemeKeys.Color.SurfaceContainerHighest, tv.Hairline);
        Color(ShinyThemeKeys.Color.Outline, tv.TextMuted);
        Color(ShinyThemeKeys.Color.OutlineVariant, tv.Hairline);
        Color(ShinyThemeKeys.Color.Scrim, Colors.Black);
        // Shiny puts snackbars on the inverse surface and the loading overlay's text on the scrim in the inverse-on
        // colour: on a TV both read best as a raised dark panel with white text
        Color(ShinyThemeKeys.Color.InverseSurface, tv.Hairline);
        Color(ShinyThemeKeys.Color.InverseOnSurface, tv.TextPrimary);
        Color(ShinyThemeKeys.Color.InversePrimary, Microsoft.Maui.Graphics.Color.FromArgb("#9CC0FF"));
        Color(ShinyThemeKeys.Color.Success, tv.Success);
        Color(ShinyThemeKeys.Color.OnSuccess, tv.Background);
        Color(ShinyThemeKeys.Color.Warning, tv.Warning);
        Color(ShinyThemeKeys.Color.OnWarning, tv.Background);
        Color(ShinyThemeKeys.Color.Error, tv.Live);
        Color(ShinyThemeKeys.Color.OnError, Colors.White);
        Color(ShinyThemeKeys.Color.Info, tv.Accent);
        Color(ShinyThemeKeys.Color.OnInfo, Colors.White);

        // 10-foot type: about twice the phone sizes
        void Size(string key, double value) => rd[key] = value;
        Size(ShinyThemeKeys.Type.DisplayLargeSize, 96);
        Size(ShinyThemeKeys.Type.DisplayMediumSize, 76);
        Size(ShinyThemeKeys.Type.DisplaySmallSize, 64);
        Size(ShinyThemeKeys.Type.HeadlineLargeSize, 56);
        Size(ShinyThemeKeys.Type.HeadlineMediumSize, tv.HeadlineSize);
        Size(ShinyThemeKeys.Type.HeadlineSmallSize, 42);
        Size(ShinyThemeKeys.Type.TitleLargeSize, tv.SubtitleSize);
        Size(ShinyThemeKeys.Type.TitleMediumSize, 32);
        Size(ShinyThemeKeys.Type.TitleSmallSize, tv.BodySize);
        Size(ShinyThemeKeys.Type.BodyLargeSize, 31);
        Size(ShinyThemeKeys.Type.BodyMediumSize, tv.BodySize);
        Size(ShinyThemeKeys.Type.BodySmallSize, 25);
        Size(ShinyThemeKeys.Type.LabelLargeSize, 27);
        Size(ShinyThemeKeys.Type.LabelMediumSize, tv.CaptionSize);
        Size(ShinyThemeKeys.Type.LabelSmallSize, 21);

        // roomier controls and spacing
        Size(ShinyThemeKeys.Density.ControlHeight, 72);
        Size(ShinyThemeKeys.Density.ControlHeightSmall, 56);
        Size(ShinyThemeKeys.Density.RowHeight, 84);
        Size(ShinyThemeKeys.Density.TouchTarget, 72);
        Size(ShinyThemeKeys.Spacing.Space1, 6);
        Size(ShinyThemeKeys.Spacing.Space2, 12);
        Size(ShinyThemeKeys.Spacing.Space3, 18);
        Size(ShinyThemeKeys.Spacing.Space4, 24);
        Size(ShinyThemeKeys.Spacing.Space5, 36);
        Size(ShinyThemeKeys.Spacing.Space6, 48);
        Size(ShinyThemeKeys.Spacing.Space7, 64);
        Size(ShinyThemeKeys.Spacing.Space8, 80);

        void Corner(string key, double radius) => rd[key] = new CornerRadius(radius);
        Corner(ShinyThemeKeys.Shape.CornerExtraSmallRadius, 8);
        Corner(ShinyThemeKeys.Shape.CornerSmallRadius, 12);
        Corner(ShinyThemeKeys.Shape.CornerMediumRadius, tv.CornerRadius);
        Corner(ShinyThemeKeys.Shape.CornerLargeRadius, 24);
        Corner(ShinyThemeKeys.Shape.CornerExtraLargeRadius, 36);
        return rd;
    }
}
