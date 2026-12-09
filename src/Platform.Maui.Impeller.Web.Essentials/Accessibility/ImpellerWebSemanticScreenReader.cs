using Microsoft.Maui.Accessibility;
using Microsoft.Maui.Essentials.Impeller.Web.Interop;

namespace Microsoft.Maui.Essentials.Impeller.Web.Accessibility;

/// <summary>
/// Announces through a visually hidden aria-live region. The Impeller backend draws into one canvas and has no DOM tree of
/// its own, so the module creates the region (on first use) next to the canvas.
/// </summary>
public class ImpellerWebSemanticScreenReader : ISemanticScreenReader
{
	bool _toggle;

	public void Announce(string text)
	{
		// Screen readers ignore an unchanged live region; vary it so repeats are announced.
		_toggle = !_toggle;
		var message = _toggle ? text : text + " ";
		EssentialsJs.WhenLoaded(() => EssentialsJs.Announce(message));
	}
}
