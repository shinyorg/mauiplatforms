using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>One entry of a window's accessibility tree, in reading order, with its bounds in window units.</summary>
public sealed record SkiaSemanticNode(
	string Id,
	SkiaSemanticRole Role,
	string Label,
	string? Hint,
	string? Value,
	bool? Checked,
	bool? Selected,
	int HeadingLevel,
	bool Enabled,
	string? Placeholder,
	Rect Bounds);

/// <summary>A part of a drawn view that reads as an item of its own (see <see cref="SkiaView.AddVirtualSemantics"/>).</summary>
public readonly record struct SkiaVirtualSemantic(SkiaSemanticRole Role, string Label, Rect Bounds, bool? Selected);

/// <summary>
/// Reads a window's scene as an accessibility tree for a host bridge (ARIA in the browser): what assistive technology
/// can reach right now (the top modal or overlay when one is up), in drawing order, skipping what's hidden, clipped
/// away, excluded or decorative.
/// </summary>
public static class SkiaAccessibility
{
	public static IReadOnlyList<SkiaSemanticNode> Collect(SkiaRoot root)
	{
		var nodes = new List<SkiaSemanticNode>();
		foreach (var layer in root.SemanticLayers())
			Visit(layer, root.Bounds, nodes);
		return nodes;
	}

	static void Visit(SkiaView view, Rect clip, List<SkiaSemanticNode> nodes)
	{
		if (!view.IsVisible || view.Opacity <= 0 || view.Semantics.IsExcluded)
			return;
		var bounds = view.BoundsInRoot();
		var shown = bounds.Intersect(clip);
		var onScreen = shown.Width > 0 && shown.Height > 0;
		if (view.ClipsToBounds && !onScreen)
			return;

		var role = EffectiveRole(view);
		if (role is { } r && onScreen && Node(view, r, shown) is { } node)
			nodes.Add(node);

		var virtuals = new List<SkiaVirtualSemantic>();
		view.AddVirtualSemantics(virtuals);
		nodes.AddRange(virtuals
			.Select((v, i) => (v, i, rect: v.Bounds.Intersect(clip)))
			.Where(x => x.rect.Width > 0 && x.rect.Height > 0 && x.v.Label.Length > 0)
			.Select(x => new SkiaSemanticNode($"{view.SemanticId}.{x.i}", x.v.Role, x.v.Label, null, null, null, x.v.Selected, 0, view.IsEffectivelyEnabled, null, x.rect)));

		// Controls read as one item: their insides (a button's label, a field's text) aren't separate.
		if (role is { } leaf && leaf is not (SkiaSemanticRole.Group or SkiaSemanticRole.List))
			return;
		var childClip = view.ClipsToBounds ? shown : clip;
		foreach (var child in view.Children.ToList())
			Visit(child, childClip, nodes);
	}

	static SkiaSemanticRole? EffectiveRole(SkiaView view)
	{
		var semantics = view.Semantics;
		if (semantics.IsHidden)
			return null;
		var described = !string.IsNullOrEmpty(semantics.Description);
		if (semantics.HeadingLevel > 0)
			return SkiaSemanticRole.Header;
		return semantics.Role switch
		{
			// Images without a description are decorative.
			SkiaSemanticRole.Image => described ? SkiaSemanticRole.Image : null,
			SkiaSemanticRole.None when described => view.Children.Count > 0 ? SkiaSemanticRole.Group : SkiaSemanticRole.Image,
			SkiaSemanticRole.None => null,
			var role => role,
		};
	}

	static SkiaSemanticNode? Node(SkiaView view, SkiaSemanticRole role, Rect shown)
	{
		var semantics = view.Semantics;
		var labeledBy = semantics.LabeledBy?.Invoke();
		var label = FirstText(semantics.Description, labeledBy?.SemanticText, view.SemanticText, role == SkiaSemanticRole.TextField ? view.SemanticPlaceholder : null);
		if (label.Length == 0 && role is SkiaSemanticRole.Text or SkiaSemanticRole.Header or SkiaSemanticRole.Group)
			return null;
		return new SkiaSemanticNode(
			view.SemanticId.ToString(System.Globalization.CultureInfo.InvariantCulture),
			role,
			label,
			string.IsNullOrEmpty(semantics.Hint) ? null : semantics.Hint,
			view.SemanticValue,
			view.SemanticChecked,
			null,
			semantics.HeadingLevel,
			view.IsEffectivelyEnabled,
			view.SemanticPlaceholder,
			shown);
	}

	static string FirstText(params string?[] candidates)
		=> candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim() ?? "";
}
