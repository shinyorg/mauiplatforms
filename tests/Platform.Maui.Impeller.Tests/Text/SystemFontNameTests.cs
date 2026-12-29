using Microsoft.Maui.Platform.Impeller;

namespace Platform.Maui.Impeller.Tests.Text;

public class SystemFontNameTests
{
	[Theory]
	[InlineData(".SFUI-SemiBold", 600)]
	[InlineData(".SFUI-Bold", 700)]
	[InlineData(".SFUIText-Medium", 500)]
	[InlineData(".SFUI-Regular", 400)]
	public void AppleSystemFontNamesResolveToTheUiFontAtTheirWeight(string name, int weight)
		=> Assert.Same(ImpellerFonts.Resolve(ImpellerFonts.DefaultFamily, weight, false), ImpellerFonts.Resolve(name, 400, false));

	[Fact]
	public void BoldAttributeWinsOverALighterNamedWeight()
		=> Assert.Same(ImpellerFonts.Resolve(ImpellerFonts.DefaultFamily, 700, false), ImpellerFonts.Resolve(".SFUI-Medium", 700, false));
}
