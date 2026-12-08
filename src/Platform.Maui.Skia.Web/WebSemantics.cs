using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia.Web.Interop;

namespace Microsoft.Maui.Platform.Skia.Web;

/// <summary>
/// Keeps the page's ARIA mirror of the drawn scene in step: a few times a second at most, after frames, it reads each
/// window's accessibility tree and sends it to maui-skia-web.js when it changed. The script keeps a transparent
/// element per item over the canvas, so screen readers read, outline and activate what Skia drew.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebSemantics(WebSkiaWindowHost host)
{
	static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(250);
	bool _scheduled;
	string _last = "";

	public void Invalidate()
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
			var json = Serialize(host.SemanticRoots().SelectMany(w => SkiaAccessibility.Collect(w.Root).Select(n => (Node: n, w.Origin))));
			if (json == _last)
				return;
			_last = json;
			SkiaWebJs.UpdateSemantics(json);
		}
		catch (Exception ex)
		{
			SkiaWebJs.Log($"[maui-skia] accessibility sync failed: {ex}");
		}
	}

	static string Serialize(IEnumerable<(SkiaSemanticNode Node, Point Origin)> nodes)
	{
		using var buffer = new MemoryStream();
		using (var json = new Utf8JsonWriter(buffer))
		{
			json.WriteStartArray();
			foreach (var (node, origin) in nodes)
			{
				json.WriteStartObject();
				json.WriteString("id", node.Id);
				json.WriteString("role", Role(node.Role));
				json.WriteString("label", node.Label);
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
				if (node.Capabilities.HasFlag(SkiaSemanticCapabilities.ShowMenu))
					json.WriteBoolean("menu", true);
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

	static string Role(SkiaSemanticRole role) => role switch
	{
		SkiaSemanticRole.Button => "button",
		SkiaSemanticRole.TextField => "textbox",
		SkiaSemanticRole.CheckBox => "checkbox",
		SkiaSemanticRole.RadioButton => "radio",
		SkiaSemanticRole.Switch => "switch",
		SkiaSemanticRole.Slider => "slider",
		SkiaSemanticRole.ProgressBar => "progressbar",
		SkiaSemanticRole.Image => "img",
		SkiaSemanticRole.Header => "heading",
		SkiaSemanticRole.Link => "link",
		SkiaSemanticRole.List => "list",
		SkiaSemanticRole.Tab => "tab",
		SkiaSemanticRole.Group => "group",
		SkiaSemanticRole.ScrollView => "group",
		SkiaSemanticRole.Stepper => "spinbutton",
		SkiaSemanticRole.MenuBar => "menubar",
		SkiaSemanticRole.MenuItem => "menuitem",
		_ => "text",
	};
}
