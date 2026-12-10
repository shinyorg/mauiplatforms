using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Impeller;

namespace Shiny;

public static class ImpellerControlsMauiAppBuilderExtensions
{
	/// <summary>
	/// Adds what Shiny.Maui.Controls needs from the Impeller backend without handlers of its own: the key source for keyboard
	/// shortcuts and frameless drawing for Shiny's borderless text fields. Call it after <c>UseShinyControls()</c>.
	/// </summary>
	/// <remarks>
	/// The controls that need handlers of their own (<c>StaggeredGrid</c>, <c>VirtualizedGrid</c>, <c>CarouselGallery</c>,
	/// <c>FrostedGlassView</c>) get them from <c>UseShinyControlsImpellerHandlers()</c> in
	/// Shiny.Maui.Controls.Impeller.Handlers.
	/// </remarks>
	public static MauiAppBuilder UseShinyControlsImpeller(this MauiAppBuilder builder)
	{
		ImpellerKeyboardShortcuts.Install();
		ImpellerBorderlessFields.Install();
		return builder;
	}
}
