using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.Drawn.Windows;

/// <summary>Opens URIs with their registered handler (ShellExecute "open").</summary>
sealed class LauncherImplementation : ILauncher
{
	// Any absolute URI can be handed to the shell; whether a handler is registered is only known by trying.
	public Task<bool> CanOpenAsync(Uri uri) => Task.FromResult(uri.IsAbsoluteUri);

	public Task<bool> OpenAsync(Uri uri) => Task.FromResult(EssentialsInterop.ShellOpen(uri.AbsoluteUri));

	public Task<bool> OpenAsync(OpenFileRequest request)
		=> Task.FromResult(request.File?.FullPath is { Length: > 0 } path && EssentialsInterop.ShellOpen(path));

	public Task<bool> TryOpenAsync(Uri uri) => Task.FromResult(uri.IsAbsoluteUri && EssentialsInterop.ShellOpen(uri.AbsoluteUri));
}

/// <summary>The default browser (there is no in-app browser on this host).</summary>
sealed class BrowserImplementation : IBrowser
{
	public Task<bool> OpenAsync(Uri uri, BrowserLaunchOptions options) => Task.FromResult(EssentialsInterop.ShellOpen(uri.AbsoluteUri));
}

/// <summary>Maps through Windows' bingmaps: protocol (the Maps app), as .NET MAUI's WinUI implementation does.</summary>
sealed class MapImplementation : IMap
{
	public Task OpenAsync(double latitude, double longitude, MapLaunchOptions options)
		=> TryOpenAsync(latitude, longitude, options);

	public Task OpenAsync(Placemark placemark, MapLaunchOptions options)
		=> TryOpenAsync(placemark, options);

	public Task<bool> TryOpenAsync(double latitude, double longitude, MapLaunchOptions options)
	{
		var uri = FormattableString.Invariant($"bingmaps:?collection=point.{latitude}_{longitude}_{Uri.EscapeDataString(options.Name ?? string.Empty)}");
		return Task.FromResult(EssentialsInterop.ShellOpen(uri));
	}

	public Task<bool> TryOpenAsync(Placemark placemark, MapLaunchOptions options)
	{
		var parts = new[] { placemark.Thoroughfare, placemark.Locality, placemark.AdminArea, placemark.PostalCode, placemark.CountryName }
			.Where(p => !string.IsNullOrEmpty(p));
		var uri = "bingmaps:?where=" + Uri.EscapeDataString(string.Join(" ", parts));
		return Task.FromResult(EssentialsInterop.ShellOpen(uri));
	}
}

/// <summary>Composes mail in the default mail app through a mailto: URI.</summary>
sealed class EmailImplementation : IEmail
{
	public bool IsComposeSupported => true;

	public Task ComposeAsync(EmailMessage? message)
	{
		EssentialsInterop.ShellOpen(MailTo(message));
		return Task.CompletedTask;
	}

	internal static string MailTo(EmailMessage? message)
	{
		if (message is null)
			return "mailto:";
		var uri = "mailto:" + string.Join(",", (message.To ?? []).Select(Uri.EscapeDataString));
		var parameters = new List<string>();
		if (!string.IsNullOrWhiteSpace(message.Subject))
			parameters.Add("subject=" + Uri.EscapeDataString(message.Subject));
		if (!string.IsNullOrWhiteSpace(message.Body))
			parameters.Add("body=" + Uri.EscapeDataString(message.Body));
		if (message.Cc?.Count > 0)
			parameters.Add("cc=" + string.Join(",", message.Cc.Select(Uri.EscapeDataString)));
		if (message.Bcc?.Count > 0)
			parameters.Add("bcc=" + string.Join(",", message.Bcc.Select(Uri.EscapeDataString)));
		return parameters.Count > 0 ? uri + "?" + string.Join("&", parameters) : uri;
	}
}

/// <summary>tel: links, handled by Phone Link or a calling app when one is installed.</summary>
sealed class PhoneDialerImplementation : IPhoneDialer
{
	public bool IsSupported => true;

	public void Open(string number)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(number);
		EssentialsInterop.ShellOpen("tel:" + Uri.EscapeDataString(number));
	}
}

/// <summary>sms: links, handled by Phone Link when it is set up.</summary>
sealed class SmsImplementation : ISms
{
	public bool IsComposeSupported => true;

	public Task ComposeAsync(SmsMessage? message)
	{
		var recipients = string.Join(",", (message?.Recipients ?? []).Select(Uri.EscapeDataString));
		var uri = "sms:" + recipients + (string.IsNullOrEmpty(message?.Body) ? string.Empty : "?body=" + Uri.EscapeDataString(message.Body));
		EssentialsInterop.ShellOpen(uri);
		return Task.CompletedTask;
	}
}

/// <summary>Version tracking over the app's preferences (the same scheme as the macOS, Linux and web Essentials).</summary>
public sealed class WindowsVersionTracking(IPreferences preferences, IAppInfo appInfo) : IVersionTracking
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

/// <summary>
/// App actions would be the taskbar's jump list (ICustomDestinationList), which this host doesn't build yet: not
/// supported, and reading or setting them throws <see cref="FeatureNotSupportedException"/>, as .NET MAUI does where
/// app actions are unavailable.
/// </summary>
sealed class AppActionsImplementation : IAppActions
{
	public bool IsSupported => false;

	public event EventHandler<AppActionEventArgs>? AppActionActivated
	{
		add { }
		remove { }
	}

	public Task<IEnumerable<AppAction>> GetAsync()
		=> Task.FromException<IEnumerable<AppAction>>(new FeatureNotSupportedException("App actions aren't available on this Windows host."));

	public Task SetAsync(IEnumerable<AppAction> actions)
		=> Task.FromException(new FeatureNotSupportedException("App actions aren't available on this Windows host."));
}

/// <summary>
/// A desktop app has no access to the people on a Windows PC (the Windows Runtime contact store and picker need a
/// packaged app): both calls throw <see cref="FeatureNotSupportedException"/>.
/// </summary>
sealed class ContactsImplementation : IContacts
{
	public Task<Contact?> PickContactAsync()
		=> Task.FromException<Contact?>(new FeatureNotSupportedException("Contacts aren't available on this Windows host."));

	public Task<IEnumerable<Contact>> GetAllAsync(CancellationToken cancellationToken = default)
		=> Task.FromException<IEnumerable<Contact>>(new FeatureNotSupportedException("Contacts aren't available on this Windows host."));
}
