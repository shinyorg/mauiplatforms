using Microsoft.Maui.Platform.Skia;

namespace Platform.Maui.Skia.Tests.Text;

public class SystemFontNameTests
{
	[Theory]
	[InlineData(".SFUI-SemiBold", 600)]
	[InlineData(".SFUI-Bold", 700)]
	[InlineData(".SFUIText-Medium", 500)]
	[InlineData(".SFUI-Regular", 400)]
	public void AppleSystemFontNamesResolveToTheUiFontAtTheirWeight(string name, int weight)
		=> Assert.Same(SkiaFonts.Resolve(SkiaFonts.DefaultFamily, weight, false), SkiaFonts.Resolve(name, 400, false));

	[Fact]
	public void BoldAttributeWinsOverALighterNamedWeight()
		=> Assert.Same(SkiaFonts.Resolve(SkiaFonts.DefaultFamily, 700, false), SkiaFonts.Resolve(".SFUI-Medium", 700, false));
}
