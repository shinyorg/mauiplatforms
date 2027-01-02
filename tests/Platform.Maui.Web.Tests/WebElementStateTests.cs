using Microsoft.Maui.Platform.Web;

namespace Microsoft.Maui.Platform.Web.Tests;

public class WebElementStateTests
{
	[Fact]
	public void RemovingAStyleNeverSetIsSkipped()
	{
		var state = new WebElementState(null);
		Assert.False(state.Style("opacity", null));
		Assert.False(state.Style("background-color", ""));
	}

	[Fact]
	public void RemovingAStyleThatWasSetGoesThroughOnce()
	{
		var state = new WebElementState(null);
		Assert.True(state.Style("opacity", "0.5"));
		Assert.True(state.Style("opacity", null));
		Assert.False(state.Style("opacity", null));
	}

	[Fact]
	public void SettingAStyleToTheValueItHasIsSkipped()
	{
		var state = new WebElementState(null);
		Assert.True(state.Style("color", "red"));
		Assert.False(state.Style("color", "red"));
		Assert.True(state.Style("color", "blue"));
	}

	[Fact]
	public void SettingAnAttributeToTheValueItHasIsSkipped()
	{
		var state = new WebElementState(null);
		Assert.True(state.Attribute("role", "button"));
		Assert.False(state.Attribute("role", "button"));
		Assert.True(state.Attribute("role", "link"));
	}

	[Fact]
	public void AddingAClassItHasIsSkipped()
	{
		var state = new WebElementState("maui-view");
		Assert.False(state.Class("maui-view", true));
		Assert.True(state.Class("selected", true));
		Assert.False(state.Class("selected", true));
	}

	[Fact]
	public void APropertyMakesItsAttributeUnknown()
	{
		var state = new WebElementState(null);
		state.Attribute("disabled", "");
		state.Property("disabled");
		Assert.True(state.Attribute("disabled", ""));
	}

	[Theory]
	[InlineData("background", "background-color")]
	[InlineData("border", "border-top-width")]
	[InlineData("padding", "padding-left")]
	[InlineData("font", "line-height")]
	[InlineData("place-items", "align-items")]
	[InlineData("gap", "row-gap")]
	public void RemovingALonghandOfASetShorthandGoesThrough(string shorthand, string longhand)
	{
		var state = new WebElementState(null);
		state.Style(shorthand, "x");
		Assert.True(state.Style(longhand, null));
	}

	[Fact]
	public void AShorthandForgetsItsLonghandsValues()
	{
		var state = new WebElementState(null);
		state.Style("background-color", "red");
		state.Style("background", "none");
		// "background: none" reset the colour: setting it again has to reach the element.
		Assert.True(state.Style("background-color", "red"));
	}

	[Fact]
	public void ALonghandForgetsItsShorthandsValue()
	{
		var state = new WebElementState(null);
		state.Style("background", "red");
		state.Style("background-color", "blue");
		Assert.True(state.Style("background", "red"));
	}

	[Fact]
	public void LonghandsOfOneGroupKeepEachOthersValues()
	{
		var state = new WebElementState(null);
		state.Style("font-size", "12px");
		state.Style("font-family", "serif");
		Assert.False(state.Style("font-size", "12px"));
	}

	[Fact]
	public void AForgottenLonghandCanStillBeRemoved()
	{
		var state = new WebElementState(null);
		state.Style("border-width", "2px");
		state.Style("border", "none");
		state.Style("border", null);
		Assert.True(state.Style("border-width", null));
	}

	[Theory]
	[InlineData("left")]
	[InlineData("width")]
	public void StylesTheScriptWritesAlwaysGoThrough(string name) => Assert.True(new WebElementState(null).Style(name, null));

	[Fact]
	public void CustomPropertiesAreTheirOwnGroup()
	{
		var state = new WebElementState(null);
		state.Style("--maui-a", "1");
		Assert.False(state.Style("--maui-b", null));
	}

	[Fact]
	public void AttributesNeverSetAreSkipped()
	{
		var state = new WebElementState(null);
		Assert.False(state.Attribute("aria-label", null));
		Assert.True(state.Attribute("aria-label", "Play"));
		Assert.True(state.Attribute("aria-label", null));
		Assert.False(state.Attribute("aria-label", null));
	}

	[Theory]
	[InlineData("src")]
	[InlineData("srcdoc")]
	public void AttributesTheScriptWritesAlwaysGoThrough(string name) => Assert.True(new WebElementState(null).Attribute(name, null));

	[Fact]
	public void APropertyThatReflectsToAnAttributeLetsItsRemovalThrough()
	{
		var state = new WebElementState(null);
		state.Property("readOnly");
		Assert.True(state.Attribute("readonly", null));
	}

	[Fact]
	public void ClassesTheElementWasCreatedWithCanBeRemoved()
	{
		var state = new WebElementState("maui-view maui-label");
		Assert.True(state.Class("maui-label", false));
		Assert.False(state.Class("maui-label", false));
		Assert.False(state.Class("nowrap", false));
		Assert.True(state.Class("nowrap", true));
		Assert.True(state.Class("nowrap", false));
	}

	[Fact]
	public void ClassesTheScriptAddsAlwaysGoThrough() => Assert.True(new WebElementState(null).Class("maui-page-transition", false));

	[Fact]
	public void TheSameFrameIsSkipped()
	{
		var state = new WebElementState(null);
		Assert.True(state.Frame(0, 0, 10, 10));
		Assert.False(state.Frame(0, 0, 10, 10));
		Assert.True(state.Frame(0, 1, 10, 10));
	}

	[Fact]
	public void AFrameStyleSetDirectlyForgetsTheFrame()
	{
		var state = new WebElementState(null);
		state.Frame(0, 0, 10, 10);
		state.Style("width", "20px");
		Assert.True(state.Frame(0, 0, 10, 10));
	}
}
