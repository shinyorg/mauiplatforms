using Microsoft.Maui.Platform.Web;

namespace Microsoft.Maui.Platform.Web.Tests;

public class WebFontsTests
{
	/// <summary>An embedded font reaches the backend as the stream its library hands over (no assembly reading).</summary>
	[Fact]
	public void AnEmbeddedFontIsReadFromTheStreamItsLibraryGives()
	{
		byte[] font = [1, 2, 3, 4];
		WebFonts.AddEmbeddedFont("WebFontsTests-A.ttf", () => new MemoryStream(font));

		var bytes = WebFonts.ReadEmbeddedFont("webfontstests-a.ttf");

		Assert.NotNull(bytes);
		Assert.Equal(font, bytes.Value.ToArray());
	}

	[Fact]
	public void AFontNoLibraryGaveIsNotEmbedded() => Assert.Null(WebFonts.ReadEmbeddedFont("WebFontsTests-Missing.ttf"));

	[Fact]
	public void AFontWhoseStreamIsMissingIsNotEmbedded()
	{
		WebFonts.AddEmbeddedFont("WebFontsTests-Null.ttf", static () => null);
		Assert.Null(WebFonts.ReadEmbeddedFont("WebFontsTests-Null.ttf"));
	}
}
