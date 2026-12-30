using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Web.Interop;

namespace Microsoft.Maui.Platform.Impeller.Web;

/// <summary>
/// Keeps the page's ARIA mirror of the drawn scene in step: one <see cref="ImpellerSemanticsMonitor"/> per window (the page's
/// own and its framed windows) reports when a window's tree changed, and the mirror is sent to maui-impeller-web.js again.
/// The script keeps a transparent element per item over the canvas, so screen readers read, outline and activate what
/// Impeller drew. Announcements (SemanticScreenReader) go to an aria-live region of the mirror.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebSemantics(WebImpellerWindowHost host)
{
	static readonly ImpellerSemanticsOptions Options = new(IncludeScrollContainers: false, IncludeOffscreen: false, Delay: TimeSpan.FromMilliseconds(250));
	static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(250);
	readonly Dictionary<ImpellerRoot, ImpellerSemanticsMonitor> _monitors = new();
	readonly Dictionary<ImpellerRoot, Point> _origins = new();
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
				var monitor = new ImpellerSemanticsMonitor(root, Options) { IsActive = true };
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
				.SelectMany(w => _monitors[w.Root].Nodes.Where(n => !ImpellerAccessibility.IsStructural(n)).Select(n => (Node: n, w.Origin)));
			ImpellerWebJs.UpdateSemantics(Serialize(nodes));
		}
		catch (Exception ex)
		{
			ImpellerWebJs.Log($"[maui-impeller] accessibility sync failed: {ex}");
		}
	}

	void OnRequested(object? sender, ImpellerSemanticRequest request)
	{
		switch (request.Kind)
		{
			case ImpellerSemanticRequestKind.Announce when request.Text is { Length: > 0 } text:
				ImpellerWebJs.AnnounceSemantics(text, request.Politeness == ImpellerLiveSetting.Assertive);
				request.Handled = true;
				break;
			case ImpellerSemanticRequestKind.MoveAccessibilityFocus when request.NodeId is { } id:
				// DOM focus on the mirror element moves the screen reader's cursor there.
				request.Handled = ImpellerWebJs.FocusSemantics(id);
				break;
		}
	}

	static string Serialize(IEnumerable<(ImpellerSemanticNode Node, Point Origin)> nodes)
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
				json.WriteString("label", node.Role == ImpellerSemanticRole.ComboBox && node.Value is { Length: > 0 } choice && choice != node.Label ? $"{node.Label}: {choice}" : node.Label);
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
				if (node.Capabilities.HasFlag(ImpellerSemanticCapabilities.ShowMenu))
					json.WriteBoolean("menu", true);
				if (node.IsModal)
					json.WriteBoolean("modal", true);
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
	internal static string Role(ImpellerSemanticNode node) => node.Role switch
	{
		ImpellerSemanticRole.Button or ImpellerSemanticRole.ComboBox => "button",
		ImpellerSemanticRole.TextField => "textbox",
		ImpellerSemanticRole.CheckBox => "checkbox",
		ImpellerSemanticRole.RadioButton => "radio",
		ImpellerSemanticRole.Switch => "switch",
		ImpellerSemanticRole.Slider => "slider",
		ImpellerSemanticRole.ProgressBar => "progressbar",
		ImpellerSemanticRole.Image => "img",
		ImpellerSemanticRole.Header => "heading",
		ImpellerSemanticRole.Link => "link",
		ImpellerSemanticRole.Tab => "tab",
		ImpellerSemanticRole.Stepper => "spinbutton",
		ImpellerSemanticRole.MenuBar => "menubar",
		ImpellerSemanticRole.MenuItem => "menuitem",
		ImpellerSemanticRole.ListItem or ImpellerSemanticRole.Cell => node.Capabilities.HasFlag(ImpellerSemanticCapabilities.Activate) ? "button" : "text",
		ImpellerSemanticRole.Dialog => "dialog",
		ImpellerSemanticRole.Alert => "alertdialog",
		_ when ImpellerAccessibility.IsContainer(node.Role) => "group",
		_ => "text",
	};
}
