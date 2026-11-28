namespace Microsoft.Maui.Platform.Web.Tests;

public class WebHistoryRouteTests
{
	[Theory]
	[InlineData("//main/controls/button", "#/main/controls/button")]
	[InlineData("//settings", "#/settings")]
	public void ShellLocationsBecomeHashes(string location, string hash)
		=> Assert.Equal(hash, WebHistory.ShellRouteToHash(location));

	[Theory]
	[InlineData("#/main/controls/button", "//main/controls/button")]
	[InlineData("#/caf%C3%A9", "//café")]
	public void HashesBecomeShellLocations(string hash, string route)
		=> Assert.Equal(route, WebHistory.HashToShellRoute(hash));

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("#")]
	[InlineData("#/")]
	[InlineData("#section")]
	public void OtherHashesAreLeftAlone(string? hash) => Assert.Null(WebHistory.HashToShellRoute(hash));
}
