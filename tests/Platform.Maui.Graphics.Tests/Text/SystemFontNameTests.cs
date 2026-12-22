using Microsoft.Maui.Platform.MauiGraphics;

namespace Platform.Maui.Graphics.Tests.Text;

public class SystemFontNameTests
{
	[Theory]
	[InlineData(".SFUI-SemiBold", 600)]
	[InlineData(".SFUI-Bold", 700)]
	[InlineData(".SFUIText-Medium", 500)]
	[InlineData(".SFUI-Regular", 400)]
	public void AppleSystemFontNamesResolveToTheUiFontAtTheirWeight(string name, int weight)
		=> Assert.Same(MgFonts.Resolve(MgFonts.DefaultFamily, weight, false), MgFonts.Resolve(name, 400, false));

	[Fact]
	public void BoldAttributeWinsOverALighterNamedWeight()
		=> Assert.Same(MgFonts.Resolve(MgFonts.DefaultFamily, 700, false), MgFonts.Resolve(".SFUI-Medium", 700, false));
}
