using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Graphics;

namespace Shiny;

public static class MgControlsMauiAppBuilderExtensions
{
	/// <summary>
	/// Adds what Shiny.Maui.Controls needs from the Mg backend without handlers of its own: the key source for keyboard
	/// shortcuts and frameless drawing for Shiny's borderless text fields. Call it after <c>UseShinyControls()</c>.
	/// </summary>
	/// <remarks>
	/// The controls that need handlers of their own (<c>StaggeredGrid</c>, <c>VirtualizedGrid</c>, <c>CarouselGallery</c>,
	/// <c>FrostedGlassView</c>, the Office editors' keyboard) get them from <c>UseShinyControlsMgHandlers()</c> in
	/// Shiny.Maui.Controls.Graphics.Handlers.
	/// </remarks>
	public static MauiAppBuilder UseShinyControlsMg(this MauiAppBuilder builder)
	{
		MgKeyboardShortcuts.Install();
		MgBorderlessFields.Install();
		return builder;
	}
}
