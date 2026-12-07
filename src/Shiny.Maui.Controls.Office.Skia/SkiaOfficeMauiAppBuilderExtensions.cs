using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Office;
using Microsoft.Maui.Platform.Skia.SkiaSharpViews;

namespace Shiny;

public static class SkiaOfficeMauiAppBuilderExtensions
{
	/// <summary>
	/// Registers the Shiny Office controls for the Skia backend. Call this <b>instead of</b> both <c>UseShinyOffice()</c>
	/// and <c>UseSkiaSharpSkia()</c>: it calls them in the order they need (<c>UseSkiaSharpSkia()</c> has to replace the
	/// SkiaSharp handlers <c>UseShinyOffice()</c> registers).
	/// </summary>
	/// <remarks>
	/// The editors draw and respond to the pointer, and typing reaches them through their hidden text input. The keys a
	/// text field can't turn into text (navigation, deletion and shortcuts in the editors, the Spreadsheet grid's keys)
	/// come from <c>UseShinyControlsSkiaHandlers()</c> (Shiny.Maui.Controls.Skia.Handlers), called after this.
	/// </remarks>
	public static MauiAppBuilder UseShinyOfficeSkia(this MauiAppBuilder builder)
	{
		builder.UseShinyOffice();
		builder.UseSkiaSharpSkia();
		return builder;
	}
}
