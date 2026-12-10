using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery.Guide;

/// <summary>Made-up channels and listings for the guide demos: deterministic, so snapshots are stable.</summary>
public static class GuideDemoData
{
    static readonly string[] Names =
    [
        "Shiny One", "Orbit", "Northwind", "Tidewater", "Cinema Max", "Kitchen+", "Paw Patrol HQ", "Science Now",
        "World News 24", "Sport Central", "Retro TV", "Nature Earth", "Docs Unlimited", "Laugh Factory", "Crime+Justice",
        "Music Hits", "Travel Escapes", "Kids Zone", "History Hour", "Tech Today", "Home & Garden", "Cooking Lab",
        "Arena Sports 2", "Mystery Theatre", "Anime Spark", "Classic Movies", "Wild Planet", "Motor World",
        "Comedy Gold", "Indie Films", "Reality Max", "Business Daily", "Weather Live", "Faith & Family", "Fitness Flow",
        "Gaming Arena", "Art House", "Space Channel", "Ocean Deep", "Late Night",
    ];

    static readonly string[] Shows =
    [
        "Orbital", "Night Market", "Tidewater", "Big Little Kitchen", "The Long Road Home", "Deep Field",
        "Morning Briefing", "The Last Lighthouse", "Rally Point", "Paper Planes", "Glasshouse", "Signal Fire",
        "Under the Ice", "City of Echoes", "Fast Lane", "The Inventors", "Quiet Hours", "Northern Lights",
        "Kitchen Nightmares Live", "Small Wonders", "Midnight Diner", "Saltwater", "Atlas", "Wildfire",
        "Evening News", "Match of the Day", "Garden Rescue", "Space Race", "Detective Hale", "Ridge Runners",
    ];

    static readonly string[] Episodes =
    [
        "Pilot", "The Return", "Low Tide", "Breaking Point", "New Moon", "Homecoming", "Live", "Season Finale",
        "The Storm", "Crossroads", null!, null!, null!,
    ];

    public static List<GuideChannel> Channels(int count = 40) =>
        Enumerable.Range(0, Math.Min(count, Names.Length))
            .Select(i => new GuideChannel(Names[i])
            {
                Number = (101 + i).ToString(),
                IsFavorite = i is 0 or 3 or 9,
                Tag = i,
            })
            .ToList();

    /// <summary>A day or so of programmes around <paramref name="windowStart"/> for channel <paramref name="index"/>.</summary>
    public static IReadOnlyList<IGuideProgram> Programs(int index, DateTimeOffset windowStart, DateTimeOffset windowEnd)
    {
        var random = new Random(index * 7919 + 17);
        int[] lengths = [30, 30, 60, 60, 60, 90, 120];
        var list = new List<IGuideProgram>();

        // start before the window on an hour, so the first programme is clipped like a real feed
        var t = windowStart.AddMinutes(-random.Next(0, 4) * 30);
        while (t < windowEnd)
        {
            var minutes = lengths[random.Next(lengths.Length)];
            var title = Shows[random.Next(Shows.Length)];
            var episode = Episodes[random.Next(Episodes.Length)];
            list.Add(new GuideProgram(t, t.AddMinutes(minutes), title, episode)
            {
                Description = $"{title}: a made-up programme on {Names[index % Names.Length]} for the Shiny TV guide demo.",
                Category = index % 3 == 0 ? "Movies" : index % 3 == 1 ? "Series" : "News",
            });

            // the odd gap in the listings becomes a "No information" filler
            t = t.AddMinutes(minutes + (random.Next(12) == 0 ? 90 : 0));
        }
        return list;
    }

    public static string ArtFor(string title) => $"https://picsum.photos/seed/{title.Replace(" ", "").ToLowerInvariant()}-wide/1280/720";
}
