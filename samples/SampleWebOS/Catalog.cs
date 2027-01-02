namespace SampleWebOS;

/// <summary>A title in the catalogue (the titles, people and artwork are made up for the sample).</summary>
public sealed record Show(string Title, string Art, string Genre, int Year, int Minutes, string Rating, string Description, string Credit)
{
	public string Meta => $"{Year}  ·  {Genre}  ·  {Minutes} min";

	/// <summary>The artwork at card size (768x432): a TV draws a small image much faster than a full-screen one.</summary>
	public string Thumbnail => "thumb_" + Art["art_".Length..];
}

/// <summary>The catalogue and the rows of the home screen.</summary>
public static class Catalog
{
	public static readonly Show NorthernLights = new("Northern Lights", "art_northern_lights.jpg", "Documentary", 2026, 52, "TV-G",
		"Winter nights above the Arctic Circle, when the sky itself begins to move. A patient, hypnotic journey through the season of the aurora, from the first green flicker to the storms that light up the whole horizon.",
		"Narrated by Mara Lind");
	public static readonly Show BeyondTheRings = new("Beyond the Rings", "art_beyond_the_rings.jpg", "Space", 2025, 48, "TV-PG",
		"A probe's-eye tour of the outer planets: storms larger than worlds, moons with hidden oceans and rings made of ice.",
		"Narrated by Theo Albright");
	public static readonly Show Tides = new("Tides", "art_tides.jpg", "Ocean", 2026, 44, "TV-G",
		"The ocean breathes twice a day. Follow the creatures that live by its rhythm, from rock pools to the open sea.",
		"Narrated by Ines Carvalho");
	public static readonly Show CityOfLight = new("City of Light", "art_city_of_light.jpg", "Urban", 2024, 50, "TV-PG",
		"What a city does after dark: the night shifts, the markets, the wildlife that moves in when the streets go quiet.",
		"Directed by Sam Okafor");
	public static readonly Show HighPeaks = new("High Peaks", "art_high_peaks.jpg", "Adventure", 2025, 58, "TV-PG",
		"Four climbers, one winter and the last unclimbed ridge of the range. A story of weather, patience and trust.",
		"Directed by Lena Brandt");
	public static readonly Show SandSea = new("Sand Sea", "art_sand_sea.jpg", "Nature", 2024, 46, "TV-G",
		"Dunes that walk, rivers that appear for a single day, and the animals that make the desert home.",
		"Narrated by Yusuf Haddad");
	public static readonly Show QuietForest = new("The Quiet Forest", "art_quiet_forest.jpg", "Nature", 2026, 41, "TV-G",
		"An old-growth forest through one year, filmed from the canopy to the soil. Slow television at its most beautiful.",
		"Narrated by Aino Virtanen");
	public static readonly Show RiversRun = new("Rivers Run", "art_rivers_run.jpg", "Nature", 2025, 39, "TV-G",
		"From a mountain spring to the delta: the life of a river and everything that depends on it.",
		"Narrated by Tom Reyes");
	public static readonly Show ReefLife = new("Reef Life", "art_reef_life.jpg", "Ocean", 2026, 47, "TV-G",
		"A single coral reef, the thousands of species that share it, and the scientists racing to understand it.",
		"Narrated by Kai Nakamura");
	public static readonly Show FireMountain = new("Fire Mountain", "art_fire_mountain.jpg", "Science", 2025, 45, "TV-PG",
		"Inside the year a sleeping volcano woke up, told by the people who watched it, measured it and lived beside it.",
		"Directed by Elena Ruiz");
	public static readonly Show PolarIce = new("Polar Ice", "art_polar_ice.jpg", "Nature", 2024, 53, "TV-G",
		"The frozen ocean at the top of the world, and the animals that follow the ice as it grows and melts.",
		"Narrated by Nils Berg");
	public static readonly Show Nebula = new("Nebula", "art_nebula.jpg", "Space", 2026, 42, "TV-G",
		"Where stars are born: a journey into the clouds of gas and dust that make every sun, planet and person.",
		"Narrated by Priya Raman");
	public static readonly Show Savanna = new("Savanna", "art_savanna.jpg", "Wildlife", 2025, 55, "TV-PG",
		"The long dry season on the grasslands, when every waterhole is a stage and every sunset a new chapter.",
		"Narrated by Amara Diallo");
	public static readonly Show Moonrise = new("Moonrise", "art_moonrise.jpg", "Space", 2024, 49, "TV-G",
		"The Moon as you have never seen it: its history, its craters, and the plans to go back and stay.",
		"Narrated by Oscar Lindqvist");

	public static readonly Show[] All =
		[NorthernLights, BeyondTheRings, Tides, CityOfLight, HighPeaks, SandSea, QuietForest, RiversRun, ReefLife, FireMountain, PolarIce, Nebula, Savanna, Moonrise];

	/// <summary>How far into each title the viewer got.</summary>
	public static readonly Dictionary<Show, double> Progress = new()
	{
		[ReefLife] = 0.62,
		[CityOfLight] = 0.25,
		[Nebula] = 0.8,
		[HighPeaks] = 0.4,
	};

	public static readonly Show[] Trending = [FireMountain, Tides, Savanna, PolarIce, BeyondTheRings, SandSea, QuietForest];
	public static readonly Show[] NatureAndEarth = [QuietForest, RiversRun, SandSea, PolarIce, Savanna, HighPeaks, Tides];
	public static readonly Show[] AmongTheStars = [Nebula, Moonrise, BeyondTheRings, NorthernLights];

	/// <summary>The viewer's list (kept while the app runs).</summary>
	public static readonly List<Show> MyList = [];

	/// <summary>Goes up each time <see cref="MyList"/> changes.</summary>
	public static int MyListVersion { get; private set; }

	public static void ToggleMyList(Show show)
	{
		if (!MyList.Remove(show))
			MyList.Insert(0, show);
		MyListVersion++;
	}

	public static IEnumerable<Show> Similar(Show show)
		=> All.Where(s => s != show && s.Genre == show.Genre).Concat(All.Where(s => s != show && s.Genre != show.Genre)).Take(6);
}
