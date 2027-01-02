using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.Drawn.Linux.AppModel;

/// <summary>Version tracking over the app's preferences (the same as the drawn macOS, Windows and web Essentials).</summary>
public class LinuxVersionTracking(IPreferences preferences, IAppInfo appInfo) : IVersionTracking
{
	const string SharedName = "Microsoft.Maui.Essentials.VersionTracking";
	const string VersionsKey = "VersionTracking.Versions";
	const string BuildsKey = "VersionTracking.Builds";

	State? _state;

	sealed record State(bool FirstEver, bool FirstForVersion, bool FirstForBuild, List<string> Versions, List<string> Builds);

	State Current => _state ??= Load();

	State Load()
	{
		var firstEver = !preferences.ContainsKey(VersionsKey, SharedName) || !preferences.ContainsKey(BuildsKey, SharedName);
		var versions = firstEver ? new List<string>() : Read(VersionsKey);
		var builds = firstEver ? new List<string>() : Read(BuildsKey);

		var firstForVersion = !versions.Contains(CurrentVersion);
		if (firstForVersion)
			versions.Add(CurrentVersion);
		var firstForBuild = !builds.Contains(CurrentBuild);
		if (firstForBuild)
			builds.Add(CurrentBuild);

		preferences.Set(VersionsKey, string.Join('|', versions), SharedName);
		preferences.Set(BuildsKey, string.Join('|', builds), SharedName);
		return new State(firstEver, firstForVersion, firstForBuild, versions, builds);
	}

	List<string> Read(string key)
		=> preferences.Get(key, string.Empty, SharedName).Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();

	public void Track() => _ = Current;

	public bool IsFirstLaunchEver => Current.FirstEver;

	public bool IsFirstLaunchForCurrentVersion => Current.FirstForVersion;

	public bool IsFirstLaunchForCurrentBuild => Current.FirstForBuild;

	public string CurrentVersion => appInfo.VersionString;

	public string CurrentBuild => appInfo.BuildString;

	public string? PreviousVersion => Previous(Current.Versions);

	public string? PreviousBuild => Previous(Current.Builds);

	public string? FirstInstalledVersion => Current.Versions.FirstOrDefault();

	public string? FirstInstalledBuild => Current.Builds.FirstOrDefault();

	public IReadOnlyList<string> VersionHistory => Current.Versions.ToArray();

	public IReadOnlyList<string> BuildHistory => Current.Builds.ToArray();

	public bool IsFirstLaunchForVersion(string version) => CurrentVersion == version && IsFirstLaunchForCurrentVersion;

	public bool IsFirstLaunchForBuild(string build) => CurrentBuild == build && IsFirstLaunchForCurrentBuild;

	static string? Previous(List<string> history) => history.Count >= 2 ? history[^2] : null;
}
