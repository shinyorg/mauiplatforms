using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Platform.MauiGraphics.Controls;

namespace Shiny.Maui.Controls.Graphics;

/// <summary>
/// Shiny.Maui.Controls builds its text fields (TextEntry, TagEntry, AutoCompleteEntry, the TableView EntryCell, the
/// chat and quick-entry boxes) from internal BorderlessEntry / BorderlessEditor types inside a Border it draws itself,
/// and hands each entry's platform view to <c>BorderlessEntryPolish.Handler</c> so the platform can strip its own field chrome.
/// Here that drops the drawn frame, so the field doesn't draw a second border and focus ring inside the control's.
/// </summary>
static class MgBorderlessFields
{
	const string PolishType = "Shiny.Maui.Controls.BorderlessEntryPolish, Shiny.Maui.Controls";

	public static void Install() => SetHandler(null, Apply);

	// BorderlessEntry.OnHandlerChanged passes its handler's platform view.
	static void Apply(object target)
	{
		var field = target as MgTextBoxView ?? (target as IElementHandler)?.PlatformView as MgTextBoxView;
		if (field is not null)
			field.ShowFrame = false;
	}

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "set_Handler")]
	static extern void SetHandler([UnsafeAccessorType(PolishType)] object? polish, Action<object>? value);
}
