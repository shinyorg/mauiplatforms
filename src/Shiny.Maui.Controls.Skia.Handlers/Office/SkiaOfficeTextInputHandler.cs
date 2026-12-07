using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Handlers;
using Shiny.Maui.Controls.Office;

namespace Shiny.Maui.Controls.Skia.Handlers;

/// <summary>
/// The Office editors' hidden <see cref="OfficeTextInput"/>: the backend's drawn text field like any
/// <see cref="EntryHandler"/>, plus the key presses a text field can't turn into text, routed to the document, slide
/// or notebook editor around it. The port of the DOM web backend's <c>WebOfficeTextInputHandler</c>.
/// </summary>
/// <remarks>
/// The editors clear the entry after every character, so Backspace there deletes nothing and raises no
/// <c>TextChanged</c>, and the arrows, Tab and shortcuts never reach cross-platform code at all. The node's
/// <see cref="SkiaView.KeyDown"/> fires before the field's own key handling, so the editor sees them first. Keys are
/// only taken while the entry is empty (a pasted or composed string keeps its own), and a key the editor doesn't
/// consume goes on to the field and the window (Tab moves the focus, the menu bar's accelerators). Enter stays with
/// the field (it raises <c>Completed</c>, which the editors treat as a new paragraph), and so does Ctrl/⌘+V, whose
/// text lands in the entry as typing.
/// </remarks>
public class SkiaOfficeTextInputHandler : EntryHandler
{
	protected override void ConnectHandler(SkiaTextBoxView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.KeyDown += OnKeyDown;
	}

	protected override void DisconnectHandler(SkiaTextBoxView platformView)
	{
		platformView.KeyDown -= OnKeyDown;
		base.DisconnectHandler(platformView);
	}

	void OnKeyDown(object? sender, SkiaKeyEventArgs e)
	{
		if (e.Handled || CurrentView is not OfficeTextInput input)
			return;

		var key = OfficeKey.From(e, PlatformView.Text.Length == 0);
		var target = OfficeKeyTarget.For(input);
		if (target is not null)
		{
			e.Handled = OfficeKeyRouter.Route(target, key);
			return;
		}

		// Not inside one of the editors: the entry's own Backspace seam is all there is.
		var backspace = key.IsEmpty && key.Key == "Backspace" && key.Modifiers == SkiaKeyModifiers.None;
		if (backspace)
			input.SendEmptyBackspace();
		e.Handled = backspace;
	}
}
