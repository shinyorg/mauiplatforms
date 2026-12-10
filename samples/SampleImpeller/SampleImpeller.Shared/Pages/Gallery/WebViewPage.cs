using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace SampleImpeller.Pages;

public class WebViewPage : SpecimenPage
{
	public WebViewPage() : base("WebView", "A MAUI WebView is a real web view placed over the drawn page: an iframe in the browser, a WKWebView on Apple devices, an Android WebView on Android, kept where the page lays it out as it scrolls. EvaluateJavaScriptAsync can read and change the HTML it shows.")
	{
		var web = new WebView
		{
			HeightRequest = 260,
			Source = new HtmlWebViewSource
			{
				Html = """
					<html><body style="margin:0;padding:24px;font:16px/1.5 system-ui;color:#1B1530">
					<h2 style="margin:0 0 8px">Hello from HtmlWebViewSource</h2>
					<p id="message" style="margin:0;color:#6A6483">Press the button to change this text from C#.</p>
					</body></html>
					""",
			},
		};
		var run = new Button { Text = "Run JavaScript" };
		var readout = Specimen("HTML content", "The button calls EvaluateJavaScriptAsync and shows what the script returned.",
			new VerticalStackLayout { Spacing = 16, Children = { web, run } }, "Nothing evaluated yet.");
		var runs = 0;
		run.Clicked += async (_, _) =>
		{
			var result = await web.EvaluateJavaScriptAsync(
				$"document.getElementById('message').textContent = 'Updated from C# ({++runs})'; document.querySelector('h2').textContent.length");
			readout.Text = $"EvaluateJavaScriptAsync returned {result} (the heading's length)";
		};

		var browser = new WebView { HeightRequest = 320, Source = new UrlWebViewSource { Url = "https://example.com" } };
		var back = new Button { Text = "Back" };
		var forward = new Button { Text = "Forward" };
		var reload = new Button { Text = "Reload" };
		back.Clicked += (_, _) => browser.GoBack();
		forward.Clicked += (_, _) => browser.GoForward();
		reload.Clicked += (_, _) => browser.Reload();
		var navigated = Specimen("A web page", "A UrlWebViewSource; follow a link, then go back, forward or reload. Each finished load raises Navigated.",
			new VerticalStackLayout { Spacing = 16, Children = { browser, Row(10, back, forward, reload) } }, "Loading…");
		var loads = 0;
		browser.Navigated += (_, e) => navigated.Text = $"Navigated ({++loads}): {e.Url} — {e.Result}";
	}
}
