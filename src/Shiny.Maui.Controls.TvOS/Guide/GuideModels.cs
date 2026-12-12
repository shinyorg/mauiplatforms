namespace Shiny.Maui.Controls.TvOS;

/// <summary>A programme on a channel. Implement it on your own type, or use <see cref="GuideProgram"/>.</summary>
public interface IGuideProgram
{
    DateTimeOffset Start { get; }
    DateTimeOffset End { get; }
    string Title { get; }

    /// <summary>An episode name or short line under the title, shown in the cell when there's room.</summary>
    string? Subtitle { get; }
}

/// <summary>A ready-made <see cref="IGuideProgram"/>.</summary>
public record GuideProgram(DateTimeOffset Start, DateTimeOffset End, string Title, string? Subtitle = null) : IGuideProgram
{
    public string? Description { get; init; }
    public string? Category { get; init; }

    /// <summary>Anything of yours to carry along (an id, the source record).</summary>
    public object? Tag { get; init; }
}

/// <summary>
/// A guide row. <see cref="Programs"/> stays null until loaded: the guide asks for the rows near what's on screen
/// through <see cref="ProgramGuide.ChannelsNeeded"/>, and you call <see cref="ProgramGuide.ChannelsUpdated"/> once
/// they're set.
/// </summary>
public class GuideChannel(string name)
{
    public string Name { get; set; } = name;

    /// <summary>The channel number, shown above the name or logo when <see cref="ProgramGuide.ShowChannelNumbers"/> is on.</summary>
    public string? Number { get; set; }

    /// <summary>A URL, file path or bundle image name for the logo (loaded through <see cref="ITvImageLoader"/>).</summary>
    public string? Logo { get; set; }

    /// <summary>
    /// Fills the logo space with <see cref="Logo"/>, cropping it, for a picture rather than a logo (a still of the
    /// channel, say). Off: the logo fits inside the space.
    /// </summary>
    public bool FillLogo { get; set; }

    /// <summary>Marks the row with a star.</summary>
    public bool IsFavorite { get; set; }

    /// <summary>Anything of yours to carry along (an id, the source record).</summary>
    public object? Tag { get; set; }

    public IReadOnlyList<IGuideProgram>? Programs { get; set; }

    internal IReadOnlyList<GuideSegment>? Segments { get; set; }
}

/// <summary>Where the remote is in the guide: a channel, and the programme (null on a "no information" gap).</summary>
public sealed record GuideFocus(GuideChannel Channel, int ChannelIndex, IGuideProgram? Program, DateTimeOffset Start, DateTimeOffset End);

/// <summary>Rows that came into view with no programmes loaded: load <see cref="First"/>..<see cref="Last"/> (inclusive).</summary>
public sealed class GuideChannelsNeededEventArgs(int first, int last) : EventArgs
{
    public int First { get; } = first;
    public int Last { get; } = last;
}

/// <summary>A cell on a guide row: a programme, or a "no information" filler for a gap.</summary>
public sealed record GuideSegment(long StartUtc, long StopUtc, IGuideProgram? Program)
{
    public bool IsAiring(long nowUtc) => StartUtc <= nowUtc && StopUtc > nowUtc;
}

/// <summary>Builds a row's cells from its programmes.</summary>
public static class GuideSegments
{
    /// <summary>The length of a "no information" filler: fillers end on these boundaries so neighbouring rows' gaps line up.</summary>
    public const long FillerSeconds = 2 * 60 * 60;

    /// <summary>
    /// Programmes clipped to [start, end), overlaps resolved in start order, and gaps filled with clock-aligned
    /// fillers, so every part of a row is focusable.
    /// </summary>
    public static IReadOnlyList<GuideSegment> Build(IReadOnlyList<IGuideProgram>? programs, long start, long end)
    {
        var segments = new List<GuideSegment>();
        var cursor = start;
        var inWindow = (programs ?? [])
            .Select(p => (Program: p, Start: p.Start.ToUnixTimeSeconds(), Stop: p.End.ToUnixTimeSeconds()))
            .Where(p => p.Stop > start && p.Start < end)
            .OrderBy(p => p.Start);

        foreach (var p in inWindow)
        {
            var pStart = Math.Max(p.Start, cursor);
            AddFillers(segments, cursor, pStart);
            if (p.Stop > pStart)
            {
                segments.Add(new GuideSegment(pStart, Math.Min(p.Stop, end), p.Program));
                cursor = Math.Min(p.Stop, end);
            }
        }
        AddFillers(segments, cursor, end);
        return segments;
    }

    static void AddFillers(List<GuideSegment> segments, long from, long to)
    {
        var t = from;
        while (t < to)
        {
            var next = Math.Min(to, (t / FillerSeconds + 1) * FillerSeconds);
            segments.Add(new GuideSegment(t, next, null));
            t = next;
        }
    }
}
