using System.Runtime.CompilerServices;
using Microsoft.Maui.Platform.Drawn;

namespace Shiny.Maui.Controls.Drawn;

/// <summary>
/// Shiny.Maui.Controls builds its text fields (TextEntry, TagEntry, AutoCompleteEntry, the TableView EntryCell, the
/// chat and quick-entry boxes) from internal BorderlessEntry / BorderlessEditor types inside a Border it draws itself,
/// and hands each entry's platform view to <c>BorderlessEntryPolish.Handler</c> so the platform can strip its own field chrome.
/// Here that drops the drawn frame, so the field doesn't draw a second border and focus ring inside the control's.
/// </summary>
static class BorderlessFields
{
	const string PolishType = "Shiny.Maui.Controls.BorderlessEntryPolish, Shiny.Maui.Controls";

	public static void Install() => SetHandler(null, Apply);

	// BorderlessEntry.OnHandlerChanged passes its handler's platform view.
	static void Apply(object target) => DrawnPlatform.CurrentOrNull?.SetFieldFrame(target, false);

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "set_Handler")]
	static extern void SetHandler([UnsafeAccessorType(PolishType)] object? polish, Action<object>? value);
}
