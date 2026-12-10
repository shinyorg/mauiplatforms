using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Impeller.Handlers;
using Shiny.Maui.Controls.Chat;

namespace Shiny.Maui.Controls.Impeller.Handlers;

/// <summary>
/// Frameless drawing for Shiny's multi-line borderless editor: the chat composer's entry (<see cref="ChatEntryView"/>),
/// the package's only <c>BorderlessEditor</c>. Its single-line twin, <c>BorderlessEntry</c>, hands its platform view to
/// <c>BorderlessEntryPolish</c> (Shiny.Maui.Controls.Impeller drops the frame there), but the <c>net11.0</c> build of
/// <c>BorderlessEditor</c> has no such call, so it drew the backend's field frame and focus ring inside the composer's
/// own rounded border.
/// </summary>
/// <remarks>
/// <c>BorderlessEditor</c> is internal, so it can't be named in a type test; the composer can. An Editor is the
/// composer's entry when it sits directly in the composer's private <c>composerGrid</c> (between the markdown toolbar
/// and the button row, the only Editor there), read with <see cref="UnsafeAccessorAttribute"/>: bound at compile time,
/// trim and AOT safe, and typed with the public <see cref="Grid"/> so the mono (WebAssembly) runtime binds it as well.
/// Editors an app adds to the composer's toolbar hosts keep their frame.
/// </remarks>
static class ImpellerBorderlessEditors
{
	static bool s_installed;

	public static void Install()
	{
		if (s_installed)
			return;
		s_installed = true;
		EditorHandler.Mapper.AppendToMapping("ShinyBorderlessEditor", static (handler, view) =>
		{
			if (view is Editor editor && IsChatComposerEntry(editor))
				handler.PlatformView.ShowFrame = false;
		});
	}

	static bool IsChatComposerEntry(Editor editor)
	{
		var composer = Ancestors(editor).OfType<ChatEntryView>().FirstOrDefault();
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

	static IEnumerable<Element> Ancestors(Element element)
	{
		for (var parent = element.Parent; parent is not null; parent = parent.Parent)
			yield return parent;
	}

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "composerGrid")]
	static extern ref Grid ComposerGrid(ChatEntryView composer);
}
