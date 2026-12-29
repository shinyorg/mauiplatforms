using Microsoft.Maui.Accessibility;
using Microsoft.Maui.Essentials.Web.Interop;

namespace Microsoft.Maui.Essentials.Web.Accessibility;

/// <summary>
/// Announces through a visually hidden aria-live region, which the module creates on first use. The drawn backends
/// draw into one canvas and have no DOM tree of their own, so the region doesn't depend on the backend's DOM.
/// </summary>
internal class WebSemanticScreenReader : ISemanticScreenReader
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
