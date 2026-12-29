using Microsoft.Maui.Platform.Web;

namespace Microsoft.Maui.Platform.Web.Tests;

public class WebImageSourceTests
{
	[Theory]
	[InlineData("https://example.com/a.png")]
	[InlineData("data:image/png;base64,AAAA")]
	[InlineData("/images/a.png")]
	public void AbsoluteSourcesAreUnchanged(string source) => Assert.Equal(source, WebImageSource.ResolveFile(source));

	[Fact]
	public void UnknownRasterNamesAreUnchanged() => Assert.Equal("photo.png", WebImageSource.ResolveFile("photo.png"));

	[Fact]
	public void EmptySourceResolvesToNull() => Assert.Null(WebImageSource.ResolveFile(" "));

	/// <summary>The build targets generate a module initializer that registers an assembly's SVG MauiImages (no reflection).</summary>
	[Fact]
	public void RegisteredVectorImagesResolveToTheirSvg()
	{
		WebImageSource.RegisterVectorImages("registered_logo");
		Assert.Equal("registered_logo.svg", WebImageSource.ResolveFile("registered_logo.png"));
		Assert.Equal("Images/registered_logo.svg", WebImageSource.ResolveFile("Images/registered_logo.png"));
	}
}
