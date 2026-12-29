using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// <see cref="IAppInfo"/> for the browser. Lives in the core package because Controls reads
/// <c>AppInfo.Current.RequestedTheme</c> even when Essentials is not referenced.
/// Identity comes from ApplicationId, ApplicationTitle, ApplicationDisplayVersion and ApplicationVersion, passed
/// through runtimeconfig.json by buildTransitive/Platform.Maui.Web.targets (AppContext.GetData: no reflection).
/// </summary>
public class WebAppInfo : IAppInfo
{
	static string? Setting(string name)
		=> AppContext.GetData("Platform.Maui.Web." + name) as string is { Length: > 0 } value && !string.IsNullOrWhiteSpace(value) ? value : null;

	public string PackageName => Setting("ApplicationId") ?? Setting("AssemblyName") ?? "app";

	public string Name => Setting("ApplicationTitle") ?? Setting("AssemblyName") ?? "App";

	public string VersionString => Setting("ApplicationDisplayVersion") ?? Version.ToString();

	public Version Version => Version.TryParse(Setting("ApplicationDisplayVersion"), out var v) ? v : new Version(1, 0);

	public string BuildString => Setting("ApplicationVersion") ?? Version.Build.ToString();

	public AppTheme RequestedTheme => WebTheme.SystemTheme;

	public AppPackagingModel PackagingModel => AppPackagingModel.Unpackaged;

	public LayoutDirection RequestedLayoutDirection
		=> Dom.GetPropString(Dom.GetBody(), "dir") == "rtl" ? LayoutDirection.RightToLeft : LayoutDirection.LeftToRight;

	/// <summary>Browsers expose no app settings page.</summary>
	public void ShowSettingsUI()
	{
	}
}
