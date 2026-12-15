using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Drawn;
using Shiny.Maui.Controls.Chat;

namespace Shiny.Maui.Controls.Drawn;

/// <summary>
/// Frameless drawing for Shiny's multi-line borderless editor: the chat composer's entry (<see cref="ChatEntryView"/>),
/// the package's only <c>BorderlessEditor</c>. Its single-line twin, <c>BorderlessEntry</c>, hands its platform view to
/// <c>BorderlessEntryPolish</c> (<see cref="BorderlessFields"/> drops the frame there), but the <c>net11.0</c> build of
/// <c>BorderlessEditor</c> has no such call, so it drew the backend's field frame and focus ring inside the composer's
/// own rounded border.
/// </summary>
/// <remarks>
/// <c>BorderlessEditor</c> is internal, so it can't be named in a type test; the composer can. An Editor is the
/// composer's entry when it sits directly in the composer's private <c>composerGrid</c> (between the markdown toolbar
/// and the button row, the only Editor there), read with <see cref="UnsafeAccessorAttribute"/>: bound at compile time,
/// trim and AOT safe, and typed with the public <see cref="Grid"/> so the mono (WebAssembly) runtime binds it as well.
/// Editors an app adds to the composer's toolbar hosts keep their frame. The mapping is appended to .NET MAUI's own
/// Editor mapper, which every drawn backend chains for keys apps add.
/// </remarks>
static class BorderlessEditors
{
	static bool s_installed;

	public static void Install()
	{
		if (s_installed)
			return;
		s_installed = true;
		Microsoft.Maui.Handlers.EditorHandler.Mapper.AppendToMapping("ShinyBorderlessEditor", static (handler, view) =>
		{
			if (view is Editor editor && IsChatComposerEntry(editor))
				DrawnPlatform.CurrentOrNull?.SetFieldFrame(handler, false);
		});
	}

	static bool IsChatComposerEntry(Editor editor)
	{
		var composer = editor.Ancestors().OfType<ChatEntryView>().FirstOrDefault();
		if (composer is null || editor.Parent is not Grid grid)
			return false;
		try
		{
			return ReferenceEquals(ComposerGrid(composer), grid);
		}
		catch (MissingFieldException)
		{
			// A package build without the field: the editor keeps its frame rather than failing the whole page.
			return false;
		}
	}

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "composerGrid")]
	static extern ref Grid ComposerGrid(ChatEntryView composer);
}
