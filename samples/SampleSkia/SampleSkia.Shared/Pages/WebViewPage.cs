using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace SampleSkia.Pages;

public class WebViewPage : SpecimenPage
{
	public WebViewPage() : base("WebView", "A MAUI WebView is a real web view placed over the drawn page: an iframe in the browser, a WKWebView on the Mac. EvaluateJavaScriptAsync can read and change the HTML it shows.")
	{
		// A page shipped in the app package (Resources/Raw/webview, MauiAssets), named by its path as in .NET MAUI: its
		// stylesheet and photo are relative to it.
		var packaged = new WebView { HeightRequest = 200, Source = new UrlWebViewSource { Url = "webview/index.html" } };
		var packagedLoads = 0;
		var packagedReadout = Specimen("A page from the app package", "A UrlWebViewSource with the path of a MauiAsset (webview/index.html): the page, its stylesheet and a photo come from the app package.",
			packaged, "Loading…");
		packaged.Navigated += (_, e) => packagedReadout.Text = $"Navigated ({++packagedLoads}): {e.Url} — {e.Result}";

		var web = new WebView
		{
			HeightRequest = 260,
			Source = new HtmlWebViewSource
			{
				Html = """
					<html><body style="margin:0;padding:24px;font:16px/1.5 system-ui;color:#1B1530">
					<img src="sample_photo2.jpg" alt="" style="float:right;width:72px;height:72px;object-fit:cover;border-radius:10px;margin-left:12px">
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
	}
}
