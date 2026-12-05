using Microsoft.Maui.Platform.Web;
using Microsoft.Maui.Platform.Web.Handlers;

namespace Shiny.Maui.Controls.Office.Web;

/// <summary>
/// The editors' hidden <see cref="OfficeTextInput"/> on the web: an <c>&lt;input&gt;</c> like any
/// <see cref="EntryHandler"/>, plus the key presses it can't turn into text.
/// </summary>
/// <remarks>
/// The editors clear the entry after every character, so Backspace there deletes nothing and raises no
/// <c>TextChanged</c>, and the arrows, Tab and shortcuts never reach cross-platform code at all. Keys are
/// only taken while the entry is empty (an IME composition keeps its own), and a key the editor doesn't
/// consume keeps the browser's default. Enter stays with <see cref="EntryHandler"/> (it raises
/// <c>Completed</c>, which the editors treat as a new paragraph), and Ctrl/⌘+V is left to the browser,
/// whose paste lands in the entry as text without a clipboard permission prompt.
/// </remarks>
public class WebOfficeTextInputHandler : EntryHandler
{
	protected override void ConnectHandler(WebElement platformView)
	{
		base.ConnectHandler(platformView);
		Track(platformView.OnKeyDown(OnKeyDown));
	}

	bool OnKeyDown(WebKeyEvent e)
	{
		if (VirtualView is not OfficeTextInput input)
			return false;

		var target = OfficeKeyTarget.For(input);
		if (target is not null)
			return OfficeKeyRouter.Route(target, e);

		// Not inside one of the editors: the entry's own Backspace seam is all there is.
		var backspace = e.IsEmpty && e.Key == "Backspace" && e.Modifiers == WebKeyModifiers.None;
		if (backspace)
			input.SendEmptyBackspace();
		return backspace;
	}
}
