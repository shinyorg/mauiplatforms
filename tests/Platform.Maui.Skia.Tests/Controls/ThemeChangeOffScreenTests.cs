using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>A view that wasn't in a window when the theme changed has the new theme's text color when it is shown again.</summary>
[Collection("Skia app")]
public class ThemeChangeOffScreenTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TextWithNoColorFollowsAThemeChange(bool offScreen)
	{
		var app = TestSkiaApplication.Instance;
		try
		{
			var label = new Label { Text = "No text color", FontSize = 30 };
			var holder = new ContentView { Content = label };
			var root = app.Open(() => new ContentPage { Content = holder }, 300, 100);
			Assert.InRange(LightestText(root, label), 0, 100);

			if (offScreen)
				holder.Content = new Label { Text = "Something else" };
			TestSkiaApplication.Settle(root);
			app.SetSystemTheme(AppTheme.Dark);
			TestSkiaApplication.Settle(root);
			holder.Content = label;
			TestSkiaApplication.Settle(root);

			Assert.InRange(LightestText(root, label), 200, 255);
		}
		finally
		{
			app.SetSystemTheme(AppTheme.Light);
		}
	}

	/// <summary>The lightest pixel of the label's text, drawn alone on a black surface.</summary>
	static int LightestText(SkiaRoot root, Label label)
	{
		var view = (SkiaView)label.Handler!.PlatformView!;
		Assert.Same(root, view.Root);
		using var surface = SKSurface.Create(new SKImageInfo(300, 100, SKColorType.Rgba8888, SKAlphaType.Premul));
		surface.Canvas.Clear(SKColors.Black);
		view.Render(surface.Canvas);
		using var image = surface.Snapshot();
		using var bitmap = SKBitmap.FromImage(image);
		var lightest = 0;
		for (var y = 0; y < bitmap.Height; y++)
			for (var x = 0; x < bitmap.Width; x++)
				lightest = Math.Max(lightest, bitmap.GetPixel(x, y).Red);
		return lightest;
	}
}
