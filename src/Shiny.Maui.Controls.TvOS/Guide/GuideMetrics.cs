using CoreGraphics;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>The guide's geometry, read from the view's properties: positions are content coordinates.</summary>
sealed class GuideMetrics
{
    public nfloat HeaderWidth = 240;
    public nfloat RowHeight = 96;
    public nfloat RulerHeight = 56;
    public nfloat PointsPerMinute = 9;
    public int SlotMinutes = 30;
    public nfloat Gap = 6;

    /// <summary>One slot across: the step the guide scrolls sideways in.</summary>
    public nfloat SlotWidth => SlotMinutes * PointsPerMinute;
    public long SlotSeconds => SlotMinutes * 60L;

    public static GuideMetrics From(ProgramGuide guide) => new()
    {
        HeaderWidth = (nfloat)guide.ChannelColumnWidth,
        RowHeight = (nfloat)guide.RowHeight,
        RulerHeight = (nfloat)guide.RulerHeight,
        PointsPerMinute = (nfloat)guide.PointsPerMinute,
        SlotMinutes = Math.Max(5, guide.SlotMinutes),
    };

    /// <summary>A content offset on the slot at or before <paramref name="x"/> (the window starts on one; the half point absorbs rounding).</summary>
    public nfloat SnapBack(nfloat x) => (nfloat)(Math.Max(0, Math.Floor((x + 0.5) / SlotWidth)) * SlotWidth);

    public nfloat X(long unix, long start) => HeaderWidth + (unix - start) / 60f * PointsPerMinute;

    /// <summary>The time at x (a content position right of the channel column).</summary>
    public long UnixAt(nfloat x, long start) => start + (long)((x - HeaderWidth) / PointsPerMinute * 60);
}

/// <summary>The guide's colours, resolved from the view's properties and the theme.</summary>
sealed class GuideColors
{
    public UIColor Cell = UIColor.DarkGray;
    public UIColor CellAiring = UIColor.DarkGray;
    public UIColor Filler = UIColor.Black;
    public UIColor Focused = UIColor.White;
    public UIColor FocusedText = UIColor.Black;
    public UIColor FocusedSecondary = UIColor.DarkGray;
    public UIColor Accent = UIColor.SystemBlue;
    public UIColor Primary = UIColor.White;
    public UIColor Secondary = UIColor.LightGray;
    public UIColor Channel = UIColor.Black;
    public UIColor Ruler = UIColor.Black;
    public string NoInformation = "No information";

    public static GuideColors From(ProgramGuide guide)
    {
        var theme = TvTheme.Current;
        var focusedText = guide.FocusedTextColor ?? theme.OnFocused;
        return new GuideColors
        {
            Cell = TvTheme.ToUI(guide.CellColor),
            CellAiring = TvTheme.ToUI(guide.AiringCellColor),
            Filler = TvTheme.ToUI(guide.FillerCellColor),
            Focused = TvTheme.ToUI(guide.FocusedCellColor ?? theme.Focused),
            FocusedText = TvTheme.ToUI(focusedText),
            FocusedSecondary = TvTheme.ToUI(focusedText.WithAlpha(0.65f)),
            Accent = TvTheme.ToUI(guide.AccentColor ?? theme.Accent),
            Primary = TvTheme.ToUI(guide.TextColor ?? theme.TextPrimary),
            Secondary = TvTheme.ToUI(guide.SecondaryTextColor ?? theme.TextSecondary),
            Channel = TvTheme.ToUI(guide.ChannelColor),
            Ruler = TvTheme.ToUI(guide.RulerColor),
            NoInformation = guide.NoInformationText,
        };
    }
}
