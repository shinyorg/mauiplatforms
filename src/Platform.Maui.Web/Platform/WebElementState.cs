namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// What .NET has set on an element it created, so that a call that would change nothing stays on this side of the
/// interop boundary: removing a style, attribute or class that was never set (mapping every property of a new view
/// does this for each default value), setting one to the value it already has, or setting the frame the element
/// already has. Three quarters of the DOM calls a page made while it was created were such no-ops, and each crossing
/// from .NET to JavaScript is slow on a slow device (a TV runs .NET in the interpreter).
/// </summary>
/// <remarks>
/// Only what can be known is skipped. A call goes through when the backend's own script also sets that name and leaves
/// it set (the Script* lists; what it changes for a moment, as page transitions and measuring do, it puts back), and a
/// style's removal goes through when a related property was set (removing <c>background-color</c> after setting
/// <c>background</c> still has to clear it).
/// </remarks>
internal sealed class WebElementState
{
	// Inline styles maui-web.js writes on the views and leaves: setFrame's. (measure and page transitions change others
	// for a moment and put them back; drag previews are copies.)
	static readonly HashSet<string> ScriptStyles = new(StringComparer.Ordinal) { "left", "top", "width", "height", "inset" };

	// Attributes script may set on a view and leave (media and frame sources), and the ones whole-value properties own.
	static readonly HashSet<string> ScriptAttributes = new(StringComparer.Ordinal) { "src", "srcdoc", "id", "class", "style" };

	// Properties that set others: changing one changes its longhands, and changing a longhand changes part of it.
	static readonly HashSet<string> Shorthands = new(StringComparer.Ordinal)
	{
		"background", "border", "border-width", "border-style", "border-color", "border-radius", "border-top", "border-right",
		"border-bottom", "border-left", "border-image", "border-inline", "border-block", "font", "font-variant", "padding",
		"padding-inline", "padding-block", "margin", "margin-inline", "margin-block", "inset", "inset-inline", "inset-block",
		"gap", "flex", "flex-flow", "grid", "grid-area", "grid-template", "grid-row", "grid-column", "outline", "transition",
		"animation", "overflow", "text-decoration", "place-items", "place-content", "place-self", "columns", "list-style",
		"mask", "white-space", "scroll-margin", "scroll-padding",
	};

	// Classes maui-web.js (and the packages built on it) add and remove themselves.
	static readonly HashSet<string> ScriptClasses = new(StringComparer.Ordinal)
	{
		"maui-page-transition", "maui-dragging", "maui-drag-preview", "maui-action-sheet", "maui-splash-hidden",
	};

	// Groups of the style names seen so far: few names are used, and working a group out allocates.
	static readonly Dictionary<string, string> Groups = new(StringComparer.Ordinal);

	Dictionary<string, string>? _styles;
	// How many of _styles are in each group, so that "is something related set" is a lookup.
	Dictionary<string, int>? _groupCounts;
	Dictionary<string, string?>? _attributes;
	HashSet<string>? _classes;
	double _x = double.NaN, _y = double.NaN, _width = double.NaN, _height = double.NaN;

	/// <param name="className">The classes the element was created with.</param>
	public WebElementState(string? className)
	{
		if (string.IsNullOrEmpty(className))
			return;
		_classes = new(className.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
	}

	/// <summary>Records a style being set or removed; returns whether the call has to reach the element.</summary>
	public bool Style(string name, string? value)
	{
		if (name is "left" or "top" or "width" or "height" or "inset")
			_x = double.NaN;
		if (ScriptStyles.Contains(name))
			return true;
		var group = GroupOf(name);
		if (!string.IsNullOrEmpty(value))
		{
			_styles ??= new(StringComparer.Ordinal);
			_groupCounts ??= new(StringComparer.Ordinal);
			var had = _styles.TryGetValue(name, out var current);
			if (had && current == value)
				return false;
			var others = _groupCounts.GetValueOrDefault(group) - (had ? 1 : 0);
			if (others > 0)
				ForgetRelated(name, group);
			if (!had)
				_groupCounts[group] = others + 1;
			_styles[name] = value;
			return true;
		}
		if (_styles is null || _groupCounts is null)
			return false;
		if (_styles.Remove(name))
			_groupCounts[group]--;
		else if (_groupCounts.GetValueOrDefault(group) == 0)
			return false;
		if (_groupCounts[group] > 0)
			ForgetRelated(name, group);
		return true;
	}

	// A style changed: the values kept for the properties it overlaps (its longhands if it is a shorthand, else its
	// shorthands) may no longer be what the element has, so they are forgotten. Forgotten, a property's next value goes
	// through, and removing it still does while something in its group is set.
	void ForgetRelated(string name, string group)
	{
		var shorthand = Shorthands.Contains(name);
		List<string>? overlapping = null;
		foreach (var key in _styles!.Keys)
		{
			if (key != name && GroupOf(key) == group && (shorthand || Shorthands.Contains(key)))
				(overlapping ??= new()).Add(key);
		}
		if (overlapping is null)
			return;
		foreach (var key in overlapping)
			_styles[key] = "";
	}

	static string GroupOf(string name)
	{
		lock (Groups)
		{
			if (!Groups.TryGetValue(name, out var group))
			{
				group = StyleGroup(name);
				Groups[name] = group;
			}
			return group;
		}
	}

	/// <summary>Records an attribute being set or removed; returns whether the call has to reach the element.</summary>
	public bool Attribute(string name, string? value)
	{
		if (ScriptAttributes.Contains(name))
			return true;
		if (value is not null)
		{
			_attributes ??= new(StringComparer.Ordinal);
			if (_attributes.TryGetValue(name, out var current) && current == value)
				return false;
			_attributes[name] = value;
			return true;
		}
		return _attributes?.Remove(name) == true;
	}

	/// <summary>
	/// A DOM property was set: many reflect to an attribute (disabled, hidden, readOnly, tabIndex ...), whose value is
	/// then unknown, so the next call for that attribute goes through.
	/// </summary>
	public void Property(string name) => (_attributes ??= new(StringComparer.Ordinal))[name.ToLowerInvariant()] = null;

	/// <summary>Records a class being added or removed; returns whether the call has to reach the element.</summary>
	public bool Class(string name, bool on)
	{
		if (ScriptClasses.Contains(name))
			return true;
		if (on)
			return (_classes ??= new(StringComparer.Ordinal)).Add(name);
		return _classes?.Remove(name) == true;
	}

	/// <summary>Records the element's frame; returns false when it already has this one.</summary>
	public bool Frame(double x, double y, double width, double height)
	{
		if (x == _x && y == _y && width == _width && height == _height)
			return false;
		(_x, _y, _width, _height) = (x, y, width, height);
		return true;
	}

	/// <summary>
	/// Properties a shorthand sets together share a group: the first word (background, border, font, padding, flex ...),
	/// plus the shorthands whose longhands are named otherwise. A custom property or a vendor-prefixed one is its own.
	/// </summary>
	internal static string StyleGroup(string name)
	{
		if (name.StartsWith('-'))
			return name;
		switch (name)
		{
			case "top" or "right" or "bottom" or "left":
				return "inset";
			case "gap" or "row-gap" or "column-gap":
				return "gap";
			case "line-height":
				return "font";
			case "columns":
				return "column";
		}
		var dash = name.IndexOf('-');
		var first = dash < 0 ? name : name[..dash];
		return first is "place" or "justify" ? "align" : first;
	}
}
