using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.MauiGraphics.Web.Interop;

namespace Microsoft.Maui.Platform.MauiGraphics.Web;

/// <summary>
/// Keeps the page's ARIA mirror of the drawn scene in step: one <see cref="MgSemanticsMonitor"/> per window (the page's
/// own and its framed windows) reports when a window's tree changed, and the mirror is sent to maui-mg-web.js again.
/// The script keeps a transparent element per item over the canvas, so screen readers read, outline and activate what
/// Mg drew. Announcements (SemanticScreenReader) go to an aria-live region of the mirror.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebSemantics(WebMgWindowHost host)
{
	static readonly MgSemanticsOptions Options = new(IncludeScrollContainers: false, IncludeOffscreen: false, Delay: TimeSpan.FromMilliseconds(250));
	static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(250);
	readonly Dictionary<MgRoot, MgSemanticsMonitor> _monitors = new();
	readonly Dictionary<MgRoot, Point> _origins = new();
	bool _scheduled;

	/// <summary>
	/// Windows came, went or moved (or a frame was drawn): keeps one monitor per window, and sends the mirror again when
	/// the set of windows or where they are changed. Changes inside a window come from its monitor.
	/// </summary>
	public void Invalidate()
	{
		var windows = host.SemanticRoots().ToList();
		var changed = false;
		foreach (var gone in _monitors.Keys.Where(r => !windows.Any(w => w.Root == r)).ToList())
		{
			_monitors[gone].Dispose();
			_monitors.Remove(gone);
			_origins.Remove(gone);
			changed = true;
		}
		foreach (var (root, origin) in windows)
		{
			if (!_monitors.ContainsKey(root))
			{
				var monitor = new MgSemanticsMonitor(root, Options) { IsActive = true };
				monitor.Changed += (_, _) => Schedule();
				monitor.Requested += OnRequested;
				_monitors[root] = monitor;
				changed = true;
			}
			if (!_origins.TryGetValue(root, out var was) || was != origin)
			{
				_origins[root] = origin;
				changed = true;
			}
		}
		if (changed)
			Schedule();
	}

	void Schedule()
	{
		if (_scheduled)
			return;
		_scheduled = true;
		_ = SyncLaterAsync();
	}

	async Task SyncLaterAsync()
	{
		await Task.Delay(Delay);
		_scheduled = false;
		try
		{
			var nodes = host.SemanticRoots()
				.Where(w => _monitors.ContainsKey(w.Root))
				.SelectMany(w => _monitors[w.Root].Nodes.Where(n => !MgAccessibility.IsStructural(n)).Select(n => (Node: n, w.Origin)));
			MgWebJs.UpdateSemantics(Serialize(nodes));
		}
		catch (Exception ex)
		{
			MgWebJs.Log($"[maui-mg] accessibility sync failed: {ex}");
		}
	}

	void OnRequested(object? sender, MgSemanticRequest request)
	{
		switch (request.Kind)
		{
			case MgSemanticRequestKind.Announce when request.Text is { Length: > 0 } text:
				MgWebJs.AnnounceSemantics(text, request.Politeness == MgLiveSetting.Assertive);
				request.Handled = true;
				break;
			case MgSemanticRequestKind.MoveAccessibilityFocus when request.NodeId is { } id:
				// DOM focus on the mirror element moves the screen reader's cursor there.
				request.Handled = MgWebJs.FocusSemantics(id);
				break;
		}
	}

	static string Serialize(IEnumerable<(MgSemanticNode Node, Point Origin)> nodes)
	{
		using var buffer = new MemoryStream();
		using (var json = new Utf8JsonWriter(buffer))
		{
			json.WriteStartArray();
			foreach (var (node, origin) in nodes)
			{
				json.WriteStartObject();
				json.WriteString("id", node.Id);
				json.WriteString("role", Role(node));
				// A combo box's mirror is a button: its name carries the choice ("Plan: Pro").
				json.WriteString("label", node.Role == MgSemanticRole.ComboBox && node.Value is { Length: > 0 } choice && choice != node.Label ? $"{node.Label}: {choice}" : node.Label);
				if (node.Hint is not null)
					json.WriteString("hint", node.Hint);
				if (node.Value is not null)
					json.WriteString("value", node.Value);
				if (node.Placeholder is not null)
					json.WriteString("placeholder", node.Placeholder);
				if (node.Checked is { } isChecked)
					json.WriteBoolean("checked", isChecked);
				if (node.Selected is { } selected)
					json.WriteBoolean("selected", selected);
				if (node.HeadingLevel > 0)
					json.WriteNumber("level", node.HeadingLevel);
				if (!node.Enabled)
					json.WriteBoolean("disabled", true);
				if (node.RangeFraction is { } fraction)
					json.WriteNumber("fraction", Math.Round(fraction, 4));
				if (node.Capabilities.HasFlag(MgSemanticCapabilities.ShowMenu))
					json.WriteBoolean("menu", true);
				if (node.VirtualIndex < 0 && !string.IsNullOrEmpty(node.AutomationId))
					json.WriteString("automationId", node.AutomationId);
				json.WriteNumber("x", Math.Round(node.Bounds.X + origin.X, 1));
				json.WriteNumber("y", Math.Round(node.Bounds.Y + origin.Y, 1));
				json.WriteNumber("w", Math.Round(node.Bounds.Width, 1));
				json.WriteNumber("h", Math.Round(node.Bounds.Height, 1));
				json.WriteEndObject();
			}
			json.WriteEndArray();
		}
		return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
	}

	// The mirror is still flat (nesting is the web bridge's next step): containers read as groups, and items whose
	// ARIA role needs a parent (list items, cells) read as buttons when they act and as text otherwise.
	static string Role(MgSemanticNode node) => node.Role switch
	{
		MgSemanticRole.Button or MgSemanticRole.ComboBox => "button",
		MgSemanticRole.TextField => "textbox",
		MgSemanticRole.CheckBox => "checkbox",
		MgSemanticRole.RadioButton => "radio",
		MgSemanticRole.Switch => "switch",
		MgSemanticRole.Slider => "slider",
		MgSemanticRole.ProgressBar => "progressbar",
		MgSemanticRole.Image => "img",
		MgSemanticRole.Header => "heading",
		MgSemanticRole.Link => "link",
		MgSemanticRole.Tab => "tab",
		MgSemanticRole.Stepper => "spinbutton",
		MgSemanticRole.MenuBar => "menubar",
		MgSemanticRole.MenuItem => "menuitem",
		MgSemanticRole.ListItem or MgSemanticRole.Cell => node.Capabilities.HasFlag(MgSemanticCapabilities.Activate) ? "button" : "text",
		_ when MgAccessibility.IsContainer(node.Role) => "group",
		_ => "text",
	};
}
