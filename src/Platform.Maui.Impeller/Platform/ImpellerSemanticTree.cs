using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// The accessibility tree as normalized JSON: what the core says assistive technology should see, independent of any
/// platform. Each node is <c>{ role, name, automationId?, value?, hint?, placeholder?, level?, states[], actions[],
/// collection?, position?, range?, live?, landmark?, customActions[], children[] }</c>, nested by parent, without bounds
/// or ids (they depend on the window and the run). The conformance test compares the conformance page's tree with
/// tests/a11y/conformance.expected.json, and each host test normalizes its platform tree to the same shape.
/// </summary>
public static class ImpellerAccessibilityDump
{
	/// <summary>The window's tree (offscreen content included, no scroll containers) as indented JSON.</summary>
	public static string DumpTree(ImpellerRoot root, ImpellerSemanticsOptions? options = null)
		=> DumpTree(ImpellerAccessibility.Collect(root, options ?? new ImpellerSemanticsOptions(IncludeScrollContainers: false, IncludeOffscreen: true)));

	/// <summary>A tree already read (<see cref="ImpellerSemanticsMonitor.Nodes"/>) as indented JSON.</summary>
	public static string DumpTree(IReadOnlyList<ImpellerSemanticNode> nodes)
	{
		var children = nodes.GroupBy(n => n.ParentId ?? "").ToDictionary(g => g.Key, g => g.ToList());
		using var buffer = new MemoryStream();
		using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
		{
			json.WriteStartArray();
			foreach (var node in children.GetValueOrDefault("") ?? [])
				Write(json, node, children);
			json.WriteEndArray();
		}
		return Encoding.UTF8.GetString(buffer.ToArray()).Replace("\r\n", "\n") + "\n";
	}

	static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];

	static void Write(Utf8JsonWriter json, ImpellerSemanticNode node, Dictionary<string, List<ImpellerSemanticNode>> children)
	{
		json.WriteStartObject();
		json.WriteString("role", Camel(node.Role.ToString()));
		json.WriteString("name", node.Label);
		if (node.VirtualIndex < 0 && !string.IsNullOrEmpty(node.AutomationId))
			json.WriteString("automationId", node.AutomationId);
		if (node.Value is { } value)
			json.WriteString("value", value);
		if (node.Hint is { } hint)
			json.WriteString("hint", hint);
		if (node.Placeholder is { } placeholder && node.Role is ImpellerSemanticRole.TextField or ImpellerSemanticRole.ComboBox)
			json.WriteString("placeholder", placeholder);
		if (node.HeadingLevel > 0)
			json.WriteNumber("level", node.HeadingLevel);
		WriteList(json, "states", States(node));
		WriteList(json, "actions", Actions(node));
		if (node.CustomActions.Count > 0)
			WriteList(json, "customActions", node.CustomActions.Select(a => a.Label));
		if (node.Collection is { } collection)
		{
			json.WriteStartObject("collection");
			json.WriteNumber("items", collection.ItemCount);
			json.WriteNumber("rows", collection.RowCount);
			json.WriteNumber("columns", collection.ColumnCount);
			json.WriteString("selection", Camel(collection.SelectionMode.ToString()));
			json.WriteEndObject();
		}
		if (node.CollectionItem is { } item)
		{
			json.WriteStartObject("position");
			json.WriteNumber("index", item.Index);
			json.WriteNumber("size", item.SetSize);
			if (item.Row >= 0)
				json.WriteNumber("row", item.Row);
			if (item.Column >= 0)
				json.WriteNumber("column", item.Column);
			json.WriteEndObject();
		}
		if (node.Range is { } range)
		{
			json.WriteStartObject("range");
			json.WriteNumber("min", Math.Round(range.Minimum, 4));
			json.WriteNumber("max", Math.Round(range.Maximum, 4));
			json.WriteNumber("value", Math.Round(range.Current, 4));
			if (range.Step > 0)
				json.WriteNumber("step", Math.Round(range.Step, 4));
			json.WriteEndObject();
		}
		if (node.LiveSetting != ImpellerLiveSetting.Off)
			json.WriteString("live", Camel(node.LiveSetting.ToString()));
		if (node.Landmark != ImpellerLandmark.None)
			json.WriteString("landmark", Camel(node.Landmark.ToString()));
		if (node.ErrorText is { } error)
			json.WriteString("error", error);
		if (children.TryGetValue(node.Id, out var kids))
		{
			json.WriteStartArray("children");
			foreach (var child in kids)
				Write(json, child, children);
			json.WriteEndArray();
		}
		json.WriteEndObject();
	}

	static void WriteList(Utf8JsonWriter json, string name, IEnumerable<string> values)
	{
		json.WriteStartArray(name);
		foreach (var value in values)
			json.WriteStringValue(value);
		json.WriteEndArray();
	}

	/// <summary>The node's states, in a fixed order.</summary>
	public static IEnumerable<string> States(ImpellerSemanticNode node)
	{
		if (!node.Enabled)
			yield return "disabled";
		if (node.Checked is { } isChecked)
			yield return isChecked ? "checked" : "unchecked";
		if (node.Selected is { } selected)
			yield return selected ? "selected" : "unselected";
		if (node.Expanded is { } expanded)
			yield return expanded ? "expanded" : "collapsed";
		if (node.IsFocusable)
			yield return "focusable";
		if (node.IsFocused)
			yield return "focused";
		if (node.IsEditable)
			yield return "editable";
		if (node.IsReadOnly)
			yield return "readonly";
		if (node.IsMultiline)
			yield return "multiline";
		if (node.IsPassword)
			yield return "password";
		if (node.IsRequired)
			yield return "required";
		if (node.IsInvalid)
			yield return "invalid";
		if (node.IsBusy)
			yield return "busy";
		if (node.IsModal)
			yield return "modal";
		if (node.IsRightToLeft)
			yield return "rtl";
	}

	/// <summary>The node's actions (capabilities), in a fixed order.</summary>
	public static IEnumerable<string> Actions(ImpellerSemanticNode node)
	{
		var c = node.Capabilities;
		if (c.HasFlag(ImpellerSemanticCapabilities.Activate))
			yield return "activate";
		if (c.HasFlag(ImpellerSemanticCapabilities.Focus))
			yield return "focus";
		if (c.HasFlag(ImpellerSemanticCapabilities.Increment))
			yield return "increment";
		if (c.HasFlag(ImpellerSemanticCapabilities.Decrement))
			yield return "decrement";
		if (c.HasFlag(ImpellerSemanticCapabilities.SetText))
			yield return "setText";
		if (c.HasFlag(ImpellerSemanticCapabilities.ShowMenu))
			yield return "showMenu";
		if (c.HasFlag(ImpellerSemanticCapabilities.ExpandCollapse))
			yield return "expandCollapse";
		if (c.HasFlag(ImpellerSemanticCapabilities.Dismiss))
			yield return "dismiss";
		if (c.HasFlag(ImpellerSemanticCapabilities.ScrollToIndex))
			yield return "scrollToIndex";
		if (c.HasFlag(ImpellerSemanticCapabilities.Scroll))
			yield return "scroll";
	}

	/// <summary>
	/// IMPELLER_A11Y_DUMP=path: writes the window's tree (<see cref="DumpTree(ImpellerRoot, ImpellerSemanticsOptions?)"/>) to the file
	/// each time it changes, on any head (a second window writes path.2, ...). Called for each window the app opens.
	/// </summary>
	internal static void AttachIfRequested(ImpellerRoot root, int windowIndex)
	{
		if (Environment.GetEnvironmentVariable("IMPELLER_A11Y_DUMP") is not { Length: > 0 } path)
			return;
		var file = windowIndex == 0 ? path : $"{path}.{(windowIndex + 1).ToString(CultureInfo.InvariantCulture)}";
		var monitor = new ImpellerSemanticsMonitor(root, new ImpellerSemanticsOptions(IncludeScrollContainers: false, IncludeOffscreen: true, Delay: TimeSpan.FromMilliseconds(400))) { IsActive = true };
		void Write()
		{
			try
			{
				if (Path.GetDirectoryName(file) is { Length: > 0 } folder)
					Directory.CreateDirectory(folder);
				File.WriteAllText(file, DumpTree(monitor.Nodes));
			}
			catch (Exception ex)
			{
				ImpellerDiagnostics.ReportUnhandled("accessibility dump", ex);
			}
		}
		monitor.Changed += (_, _) => Write();
		Write();
	}
}
