using Shiny.Maui.Controls.Office;

namespace Shiny.Maui.Controls.Skia.Handlers;

/// <summary>
/// An editor that physical keys are routed into. The seam <see cref="OfficeKeyRouter"/> works against,
/// so the key mapping is testable without a canvas.
/// </summary>
interface IOfficeKeyTarget
{
	OfficeEditorKind Kind { get; }

	bool HandleKey(EditorKey key, bool shift, bool control);

	/// <summary>Word's shortcut table (<see cref="DocumentEditor.HandleShortcut"/>). Only the document editor has one.</summary>
	bool HandleWordShortcut(string key, bool command, bool shift, bool alt);

	/// <summary>PowerPoint's extra shortcuts (<see cref="SlideEditor.HandleShortcut"/>). Only the slide editor has them.</summary>
	bool HandleSlideShortcut(SlideShortcut shortcut);
}

enum OfficeEditorKind
{
	Document,
	Slide,
	Notebook,
}

/// <summary>Finds the editor an <see cref="OfficeTextInput"/> types into.</summary>
static class OfficeKeyTarget
{
	/// <summary>
	/// The editor holding <paramref name="input"/>. Keys go through the surrounding editor view where
	/// there is one (<see cref="DocumentEditorView"/> and the others), which refreshes its ribbon after
	/// the key, and straight to the bare editor otherwise.
	/// </summary>
	public static IOfficeKeyTarget? For(OfficeTextInput input)
	{
		var ancestors = Ancestors(input).ToList();
		var editor = ancestors.FirstOrDefault(x => x is DocumentEditor or SlideEditor or NotebookEditor);
		var view = editor is null
			? null
			: ancestors.SkipWhile(x => x != editor).FirstOrDefault(x => x is DocumentEditorView or SlideEditorView or NotebookEditorView);

		return editor switch
		{
			DocumentEditor document => new DocumentTarget(document, view as DocumentEditorView),
			SlideEditor slide => new SlideTarget(slide, view as SlideEditorView),
			NotebookEditor notebook => new NotebookTarget(notebook, view as NotebookEditorView),
			_ => null,
		};
	}

	static IEnumerable<Element> Ancestors(Element element)
	{
		for (var parent = element.Parent; parent is not null; parent = parent.Parent)
			yield return parent;
	}

	sealed class DocumentTarget(DocumentEditor editor, DocumentEditorView? view) : IOfficeKeyTarget
	{
		public OfficeEditorKind Kind => OfficeEditorKind.Document;

		public bool HandleKey(EditorKey key, bool shift, bool control)
			=> view?.HandleKey(key, shift, control) ?? editor.HandleKey(key, shift, control);

		public bool HandleWordShortcut(string key, bool command, bool shift, bool alt)
			=> view?.HandleShortcut(key, command, shift, alt) ?? editor.HandleShortcut(key, command, shift, alt);

		public bool HandleSlideShortcut(SlideShortcut shortcut) => false;
	}

	sealed class SlideTarget(SlideEditor editor, SlideEditorView? view) : IOfficeKeyTarget
	{
		public OfficeEditorKind Kind => OfficeEditorKind.Slide;

		public bool HandleKey(EditorKey key, bool shift, bool control)
			=> view?.HandleKey(key, shift, control) ?? editor.HandleKey(key, shift, control);

		public bool HandleWordShortcut(string key, bool command, bool shift, bool alt) => false;

		// The view has no HandleShortcut of its own: it listens to the editor's ShortcutRequested for
		// the ones it acts on (the show, the link dialog, Replace).
		public bool HandleSlideShortcut(SlideShortcut shortcut) => editor.HandleShortcut(shortcut);
	}

	sealed class NotebookTarget(NotebookEditor editor, NotebookEditorView? view) : IOfficeKeyTarget
	{
		public OfficeEditorKind Kind => OfficeEditorKind.Notebook;

		public bool HandleKey(EditorKey key, bool shift, bool control)
			=> view?.HandleKey(key, shift, control) ?? editor.HandleKey(key, shift, control);

		public bool HandleWordShortcut(string key, bool command, bool shift, bool alt) => false;

		public bool HandleSlideShortcut(SlideShortcut shortcut) => false;
	}
}
