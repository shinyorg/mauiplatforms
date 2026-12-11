using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// The look of the tvOS controls: a dark, cinematic palette sized for a television seen from across the room
/// (1920×1080 points). Set it with <c>UseShinyTvControls(configure: o => o.Theme = ...)</c> or change
/// <see cref="Current"/> before pages are built.
/// </summary>
public sealed class TvTheme
{
    public static TvTheme Current { get; set; } = new();

    // Surfaces
    public Color Background { get; set; } = Color.FromArgb("#0A0B12");
    public Color Surface { get; set; } = Color.FromArgb("#161926");
    public Color SurfaceRaised { get; set; } = Color.FromArgb("#1F2333");
    public Color Hairline { get; set; } = Color.FromArgb("#2A2F42");

    /// <summary>What a focused surface turns to (Apple's near-white), with <see cref="OnFocused"/> text on it.</summary>
    public Color Focused { get; set; } = Color.FromArgb("#F2F2F7");
    public Color OnFocused { get; set; } = Color.FromArgb("#0A0B12");

    // Text
    public Color TextPrimary { get; set; } = Colors.White;
    public Color TextSecondary { get; set; } = Color.FromArgb("#A3A8BC");
    public Color TextMuted { get; set; } = Color.FromArgb("#6B7088");

    /// <summary>The brand colour: progress, the guide's now-line, selection.</summary>
    public Color Accent { get; set; } = Color.FromArgb("#4C8DFF");
    public Color Live { get; set; } = Color.FromArgb("#FF3B5C");
    public Color Success { get; set; } = Color.FromArgb("#34D399");
    public Color Warning { get; set; } = Color.FromArgb("#FBBF24");

    // Metrics
    /// <summary>Horizontal page margin, inside the TV's title-safe area.</summary>
    public double Gutter { get; set; } = 80;
    /// <summary>Vertical page margin, inside the title-safe area.</summary>
    public double TopGutter { get; set; } = 60;
    public double Spacing { get; set; } = 40;
    public double CornerRadius { get; set; } = 16;
    public double FocusScale { get; set; } = 1.06;

    // Type ramp (points, tuned for 10-foot reading)
    public double TitleSize { get; set; } = 76;
    public double HeadlineSize { get; set; } = 48;
    public double SubtitleSize { get; set; } = 38;
    public double BodySize { get; set; } = 29;
    public double CaptionSize { get; set; } = 23;

    /// <summary>Card sizes for each <see cref="CardShape"/>, in points.</summary>
    public Size CardSize(CardShape shape) => shape switch
    {
        CardShape.Poster => new Size(250, 375),
        CardShape.Landscape => new Size(548, 308),
        CardShape.Square => new Size(308, 308),
        CardShape.Circle => new Size(220, 220),
        CardShape.Wide => new Size(860, 380),
        _ => new Size(250, 375),
    };

    /// <summary>A vertical fade to the background, laid over artwork so text on it stays readable.</summary>
    public Brush BottomScrim => new LinearGradientBrush(
        [
            new GradientStop(Colors.Transparent, 0f),
            new GradientStop(Background.WithAlpha(0.6f), 0.55f),
            new GradientStop(Background, 1f),
        ],
        new Point(0, 0), new Point(0, 1));

    /// <summary>A horizontal fade from the background on the left, for hero text over artwork.</summary>
    public Brush LeadingScrim => new LinearGradientBrush(
        [
            new GradientStop(Background.WithAlpha(0.95f), 0f),
            new GradientStop(Background.WithAlpha(0.55f), 0.45f),
            new GradientStop(Colors.Transparent, 0.8f),
        ],
        new Point(0, 0), new Point(1, 0));

    internal static UIColor ToUI(Color color) => UIColor.FromRGBA((nfloat)color.Red, (nfloat)color.Green, (nfloat)color.Blue, (nfloat)color.Alpha);
}

/// <summary>The artwork shapes tvOS uses for cards.</summary>
public enum CardShape
{
    /// <summary>2:3 movie / series poster.</summary>
    Poster,
    /// <summary>16:9 episode, channel or video still.</summary>
    Landscape,
    /// <summary>1:1 album, app or category art.</summary>
    Square,
    /// <summary>Round: people, profiles, cast.</summary>
    Circle,
    /// <summary>Wide 9:4 feature art.</summary>
    Wide,
}
