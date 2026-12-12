using System.Windows.Input;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// The TV guide (EPG): channels down the side, time across the top, built for the Siri Remote.
/// <list type="bullet">
/// <item>Left/Right move the guide exactly one time slot (half an hour), whatever the programmes' lengths, and focus
/// what airs at the left edge then.</item>
/// <item>Up/Down keep to the same time: they land on what airs then in the next row, so focus never drifts along the
/// timeline.</item>
/// <item>The channel column, the time ruler, the day and a "now" line stay pinned while it scrolls; a programme that
/// started off screen keeps its title readable at the channel column.</item>
/// <item>Rows load on demand: <see cref="ChannelsNeeded"/> asks for the rows near the viewport.</item>
/// </list>
/// Rendered natively (a UICollectionView with a custom layout) because a guide is a 2D virtualized surface the focus
/// engine has to move around freely.
/// </summary>
public class ProgramGuide : View
{
    IProgramGuidePlatform? platform;

    public IReadOnlyList<GuideChannel> Channels { get; private set; } = [];
    public DateTimeOffset WindowStart { get; private set; }
    public DateTimeOffset WindowEnd { get; private set; }

    /// <summary>The clock "now" comes from (the now-line, airing highlights, following now). Set it before the guide is shown.</summary>
    public TimeProvider Time { get; set; } = TimeProvider.System;

    /// <summary>Rows in view (plus look-ahead) with no programmes loaded yet.</summary>
    public event EventHandler<GuideChannelsNeededEventArgs>? ChannelsNeeded;

    /// <summary>The remote moved onto another programme.</summary>
    public event EventHandler<GuideFocus>? FocusChanged;

    /// <summary>Select on a programme.</summary>
    public event EventHandler<GuideFocus>? ProgramSelected;

    /// <summary>Select held on a programme (0.6 s): for a context menu (record, favourite, remind).</summary>
    public event EventHandler<GuideFocus>? ProgramLongPressed;

    // ── Bindable properties ─────────────────────────────────────────────

    public static readonly BindableProperty ProgramSelectedCommandProperty = BindableProperty.Create(nameof(ProgramSelectedCommand), typeof(ICommand), typeof(ProgramGuide));
    public static readonly BindableProperty FocusedProgramProperty = BindableProperty.Create(nameof(FocusedProgram), typeof(GuideFocus), typeof(ProgramGuide), defaultBindingMode: BindingMode.OneWayToSource);
    public static readonly BindableProperty FollowNowProperty = BindableProperty.Create(nameof(FollowNow), typeof(bool), typeof(ProgramGuide), true);
    public static readonly BindableProperty ShowChannelNamesProperty = BindableProperty.Create(nameof(ShowChannelNames), typeof(bool), typeof(ProgramGuide), false);
    public static readonly BindableProperty ShowChannelNumbersProperty = BindableProperty.Create(nameof(ShowChannelNumbers), typeof(bool), typeof(ProgramGuide), true);
    public static readonly BindableProperty NoInformationTextProperty = BindableProperty.Create(nameof(NoInformationText), typeof(string), typeof(ProgramGuide), "No information");

    public static readonly BindableProperty ChannelColumnWidthProperty = BindableProperty.Create(nameof(ChannelColumnWidth), typeof(double), typeof(ProgramGuide), 240d);
    public static readonly BindableProperty RowHeightProperty = BindableProperty.Create(nameof(RowHeight), typeof(double), typeof(ProgramGuide), 96d);
    public static readonly BindableProperty RulerHeightProperty = BindableProperty.Create(nameof(RulerHeight), typeof(double), typeof(ProgramGuide), 56d);
    public static readonly BindableProperty PointsPerMinuteProperty = BindableProperty.Create(nameof(PointsPerMinute), typeof(double), typeof(ProgramGuide), 9d);
    public static readonly BindableProperty SlotMinutesProperty = BindableProperty.Create(nameof(SlotMinutes), typeof(int), typeof(ProgramGuide), 30);

    public static readonly BindableProperty AccentColorProperty = BindableProperty.Create(nameof(AccentColor), typeof(Color), typeof(ProgramGuide));
    public static readonly BindableProperty CellColorProperty = BindableProperty.Create(nameof(CellColor), typeof(Color), typeof(ProgramGuide), Color.FromArgb("#23252C"));
    public static readonly BindableProperty AiringCellColorProperty = BindableProperty.Create(nameof(AiringCellColor), typeof(Color), typeof(ProgramGuide), Color.FromArgb("#2E3340"));
    public static readonly BindableProperty FillerCellColorProperty = BindableProperty.Create(nameof(FillerCellColor), typeof(Color), typeof(ProgramGuide), Color.FromArgb("#1A1B20"));
    public static readonly BindableProperty FocusedCellColorProperty = BindableProperty.Create(nameof(FocusedCellColor), typeof(Color), typeof(ProgramGuide));
    public static readonly BindableProperty FocusedTextColorProperty = BindableProperty.Create(nameof(FocusedTextColor), typeof(Color), typeof(ProgramGuide));
    public static readonly BindableProperty TextColorProperty = BindableProperty.Create(nameof(TextColor), typeof(Color), typeof(ProgramGuide));
    public static readonly BindableProperty SecondaryTextColorProperty = BindableProperty.Create(nameof(SecondaryTextColor), typeof(Color), typeof(ProgramGuide));
    public static readonly BindableProperty ChannelColorProperty = BindableProperty.Create(nameof(ChannelColor), typeof(Color), typeof(ProgramGuide), Color.FromArgb("#16171C"));
    public static readonly BindableProperty RulerColorProperty = BindableProperty.Create(nameof(RulerColor), typeof(Color), typeof(ProgramGuide), Color.FromArgb("#101115"));

    /// <summary>Runs on Select, with the <see cref="GuideFocus"/> as its parameter.</summary>
    public ICommand? ProgramSelectedCommand { get => (ICommand?)GetValue(ProgramSelectedCommandProperty); set => SetValue(ProgramSelectedCommandProperty, value); }

    /// <summary>Where the remote is (bind one way to source).</summary>
    public GuideFocus? FocusedProgram { get => (GuideFocus?)GetValue(FocusedProgramProperty); set => SetValue(FocusedProgramProperty, value); }

    /// <summary>While the guide shows the current slot and the remote hasn't moved it, it moves on to the next slot as it starts.</summary>
    public bool FollowNow { get => (bool)GetValue(FollowNowProperty); set => SetValue(FollowNowProperty, value); }

    /// <summary>The channel's name under its logo (a channel without a logo shows its name either way).</summary>
    public bool ShowChannelNames { get => (bool)GetValue(ShowChannelNamesProperty); set => SetValue(ShowChannelNamesProperty, value); }
    public bool ShowChannelNumbers { get => (bool)GetValue(ShowChannelNumbersProperty); set => SetValue(ShowChannelNumbersProperty, value); }
    public string NoInformationText { get => (string)GetValue(NoInformationTextProperty); set => SetValue(NoInformationTextProperty, value); }

    public double ChannelColumnWidth { get => (double)GetValue(ChannelColumnWidthProperty); set => SetValue(ChannelColumnWidthProperty, value); }
    public double RowHeight { get => (double)GetValue(RowHeightProperty); set => SetValue(RowHeightProperty, value); }
    public double RulerHeight { get => (double)GetValue(RulerHeightProperty); set => SetValue(RulerHeightProperty, value); }
    public double PointsPerMinute { get => (double)GetValue(PointsPerMinuteProperty); set => SetValue(PointsPerMinuteProperty, value); }

    /// <summary>The step Left/Right move by and the ruler's marks, in minutes (30 by default).</summary>
    public int SlotMinutes { get => (int)GetValue(SlotMinutesProperty); set => SetValue(SlotMinutesProperty, value); }

    /// <summary>The now-line and airing progress (the theme's accent by default).</summary>
    public Color? AccentColor { get => (Color?)GetValue(AccentColorProperty); set => SetValue(AccentColorProperty, value); }
    public Color CellColor { get => (Color)GetValue(CellColorProperty); set => SetValue(CellColorProperty, value); }
    public Color AiringCellColor { get => (Color)GetValue(AiringCellColorProperty); set => SetValue(AiringCellColorProperty, value); }
    public Color FillerCellColor { get => (Color)GetValue(FillerCellColorProperty); set => SetValue(FillerCellColorProperty, value); }
    public Color? FocusedCellColor { get => (Color?)GetValue(FocusedCellColorProperty); set => SetValue(FocusedCellColorProperty, value); }
    public Color? FocusedTextColor { get => (Color?)GetValue(FocusedTextColorProperty); set => SetValue(FocusedTextColorProperty, value); }
    public Color? TextColor { get => (Color?)GetValue(TextColorProperty); set => SetValue(TextColorProperty, value); }
    public Color? SecondaryTextColor { get => (Color?)GetValue(SecondaryTextColorProperty); set => SetValue(SecondaryTextColorProperty, value); }
    public Color ChannelColor { get => (Color)GetValue(ChannelColorProperty); set => SetValue(ChannelColorProperty, value); }
    public Color RulerColor { get => (Color)GetValue(RulerColorProperty); set => SetValue(RulerColorProperty, value); }

    // ── Data ────────────────────────────────────────────────────────────

    /// <summary>
    /// Shows <paramref name="channels"/> over [<paramref name="windowStart"/>, <paramref name="windowEnd"/>). Start the
    /// window on a slot boundary of the local clock (<see cref="SlotStart"/>) so the ruler reads 7:00, 7:30...
    /// </summary>
    public void SetChannels(IReadOnlyList<GuideChannel> channels, DateTimeOffset windowStart, DateTimeOffset windowEnd)
    {
        Channels = channels;
        WindowStart = windowStart;
        WindowEnd = windowEnd;
        foreach (var channel in channels)
            channel.Segments = null;
        platform?.ReloadAll();
    }

    /// <summary>Call after setting <see cref="GuideChannel.Programs"/> on some rows.</summary>
    public void ChannelsUpdated(IReadOnlyCollection<int> indexes)
    {
        foreach (var i in indexes.Where(i => i >= 0 && i < Channels.Count))
            Channels[i].Segments = null;
        platform?.ReloadRows(indexes);
    }

    /// <summary>Call when loading some rows failed, so they're asked for again when next in view.</summary>
    public void ChannelsFailed(IReadOnlyCollection<int> indexes) => platform?.ForgetRequested(indexes);

    /// <summary>The time at the left edge of what's shown (just right of the channel column); <see cref="WindowStart"/> until it's on screen.</summary>
    public DateTimeOffset VisibleStart => platform?.VisibleStart ?? WindowStart;

    /// <summary>Scrolls row <paramref name="index"/> into view (a third of the way down).</summary>
    public void ScrollToChannel(int index) => platform?.ScrollToRow(index);

    /// <summary>Moves the focus onto the first row's programme at the left edge (what's on now, after a load).</summary>
    public void FocusFirstProgram() => platform?.FocusFirstProgram();

    /// <summary>The current slot at the left edge and the focus on what's on now in row <paramref name="index"/>.</summary>
    public void ShowNowOn(int index) => platform?.ShowNowOn(index);

    /// <summary>Moves the now-line and airing highlights along. The guide does it every 30 seconds itself; call it after changing <see cref="Time"/>.</summary>
    public void RefreshNow() => platform?.RefreshNow();

    /// <summary>The slot boundary on the local clock at or before <paramref name="now"/>, as a UTC time: a good window start.</summary>
    public static DateTimeOffset SlotStart(DateTimeOffset now, TimeProvider? time = null, int slotMinutes = 30)
    {
        var utc = now.ToUniversalTime();
        var zone = (time ?? TimeProvider.System).LocalTimeZone;
        var local = utc.ToOffset(zone.GetUtcOffset(utc));
        return utc.AddTicks(-(local.Ticks % TimeSpan.TicksPerMinute)).AddMinutes(-(local.Minute % slotMinutes));
    }

    // ── Platform bridge ─────────────────────────────────────────────────

    internal void Attach(IProgramGuidePlatform? p) => platform = p;

    internal void RaiseChannelsNeeded(int first, int last) => ChannelsNeeded?.Invoke(this, new GuideChannelsNeededEventArgs(first, last));

    internal void RaiseFocus(GuideFocus focus)
    {
        FocusedProgram = focus;
        FocusChanged?.Invoke(this, focus);
    }

    internal void RaiseSelected(GuideFocus focus)
    {
        ProgramSelected?.Invoke(this, focus);
        if (ProgramSelectedCommand?.CanExecute(focus) == true)
            ProgramSelectedCommand.Execute(focus);
    }

    internal void RaiseLongPressed(GuideFocus focus) => ProgramLongPressed?.Invoke(this, focus);

    internal IReadOnlyList<GuideSegment> GetSegments(int rowIndex)
    {
        var row = Channels[rowIndex];
        return row.Segments ??= GuideSegments.Build(row.Programs, WindowStart.ToUnixTimeSeconds(), WindowEnd.ToUnixTimeSeconds());
    }
}

interface IProgramGuidePlatform
{
    DateTimeOffset VisibleStart { get; }
    void ReloadAll();
    void ReloadRows(IReadOnlyCollection<int> indexes);
    void ScrollToRow(int index);
    void FocusFirstProgram();
    void RefreshNow();
    void ShowNowOn(int index);
    void ForgetRequested(IReadOnlyCollection<int> indexes);
}
