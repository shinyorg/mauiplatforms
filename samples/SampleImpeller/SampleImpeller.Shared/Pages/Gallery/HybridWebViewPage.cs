using System.Text.Json.Serialization;
using Microsoft.Maui.Controls;

namespace SampleImpeller.Pages;

/// <summary>HybridWebView: the app's own HTML and JavaScript, calling .NET and called by it.</summary>
public class HybridWebViewPage : SpecimenPage
{
	readonly HybridWebView _web = new() { HybridRoot = "hybrid", DefaultFile = "index.html", HeightRequest = 280 };
	Label? _readout;

	public HybridWebViewPage() : base("HybridWebView",
		"HybridWebView hosts HTML, CSS and JavaScript from Resources/Raw/hybrid with .NET MAUI's window.HybridWebView "
		+ "bridge. The same page runs unchanged on iOS, Android, Mac and Windows.")
	{
		_web.SetInvokeJavaScriptTarget(new HybridTarget(), HybridJson.Default);
		_web.RawMessageReceived += (_, e) => _readout?.Text = $"RawMessageReceived: {e.Message}";

		var slider = new Slider { Minimum = 0, Maximum = 100, Value = 40 };
		slider.ValueChanged += async (_, e) =>
		{
			var label = await _web.InvokeJavaScriptAsync("setLevel", HybridJson.Default.String, [e.NewValue], [HybridJson.Default.Double]);
			_readout?.Text = $"InvokeJavaScriptAsync(\"setLevel\") returned \"{label}\"";
		};
		var send = new Button { Text = "SendRawMessage" };
		send.Clicked += (_, _) => _web.SendRawMessage($"Hello from .NET at {DateTime.Now:T}");

		_readout = Specimen("Call each other", "Greet calls .NET from JavaScript; the slider calls JavaScript from .NET; raw messages go both ways.",
			new VerticalStackLayout { Spacing = 14, Children = { _web, slider, send } }, "Try the page, the slider or the button");
	}
}

/// <summary>The object JavaScript calls with window.HybridWebView.InvokeDotNet.</summary>
internal sealed class HybridTarget
{
	public string Greet(string name) => $"Hello {name}, from .NET {Environment.Version}!";
}

[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(double))]
internal sealed partial class HybridJson : JsonSerializerContext;
