using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web.Hosting;

namespace Microsoft.Maui.Platform.Web.Tests;

/// <summary>
/// The web dialogs reach MAUI through its public backend convention: keyed delegates MAUI's AlertManager looks up by
/// these keys instead of a platform dialog (no reflection, nothing internal). If MAUI renames the keys or changes the
/// delegate shapes, DisplayAlert & co. would silently stop showing: these tests fail first.
/// </summary>
[Collection("MAUI app")]
public class AlertManagerTests
{
	sealed class TestApp : Application;

	[Fact]
	public void RegistersTheThreeDialogDelegates()
	{
		var builder = MauiApp.CreateBuilder();
		builder.UseMauiAppWeb(static _ => new TestApp());
		using var app = builder.Build();

		Assert.NotNull(app.Services.GetKeyedService<Func<Page, AlertArguments, Task<bool>>>(WebAlertManager.AlertKey));
		Assert.NotNull(app.Services.GetKeyedService<Func<Page, ActionSheetArguments, Task<string>>>(WebAlertManager.ActionSheetKey));
		Assert.NotNull(app.Services.GetKeyedService<Func<Page, PromptArguments, Task<string>>>(WebAlertManager.PromptKey));
	}

	[Fact]
	public void KeysAreTheOnesMauiLooksUp()
	{
		// The literal keys MAUI's AlertManager reads (Microsoft.Maui.Controls, 10.0.70 on): the drawn backends use the same.
		Assert.Equal("Microsoft.Maui.Controls.DisplayAlert", WebAlertManager.AlertKey);
		Assert.Equal("Microsoft.Maui.Controls.DisplayActionSheet", WebAlertManager.ActionSheetKey);
		Assert.Equal("Microsoft.Maui.Controls.DisplayPrompt", WebAlertManager.PromptKey);

		var controls = File.ReadAllBytes(typeof(Window).Assembly.Location);
		foreach (var key in new[] { WebAlertManager.AlertKey, WebAlertManager.ActionSheetKey, WebAlertManager.PromptKey })
			Assert.True(Contains(controls, System.Text.Encoding.Unicode.GetBytes(key)), $"Microsoft.Maui.Controls no longer contains the key '{key}'.");
	}

	[Fact]
	public async Task MauiCallsTheKeyedAlertDelegate()
	{
		var builder = MauiApp.CreateBuilder();
		// Registered first (the backend's is a TryAdd): WebAppInfo reads the page's direction from the DOM.
		builder.Services.AddSingleton<Microsoft.Maui.ApplicationModel.IAppInfo>(new TestAppInfo());
		builder.UseMauiAppWeb(static _ => new TestApp());
		AlertArguments? seen = null;
		// Registered after the backend's, so it wins: stands in for the browser dialog, which needs a DOM.
		builder.Services.AddKeyedSingleton<Func<Page, AlertArguments, Task<bool>>>(WebAlertManager.AlertKey, (_, _) => (_, alert) =>
		{
			seen = alert;
			return Task.FromResult(true);
		});
		using var app = builder.Build();

		var page = new ContentPage();
		var window = new Window(page);
		var handler = new RecordingWindowHandler();
		handler.SetMauiContext(new WebMauiContext(app.Services));
		window.Handler = handler;
		// MAUI subscribes the window's AlertManager when its page gets a handler (as WindowHandler.MapContent does).
		page.Handler = new StubPageHandler();

		var result = await page.DisplayAlertAsync("Title", "Message", "OK", "Cancel").WaitAsync(TimeSpan.FromSeconds(5));

		Assert.True(result);
		Assert.Equal("Title", seen?.Title);
		Assert.Equal("Message", seen?.Message);
	}

	static bool Contains(byte[] haystack, byte[] needle)
		=> haystack.AsSpan().IndexOf(needle) >= 0;

	sealed class TestAppInfo : Microsoft.Maui.ApplicationModel.IAppInfo
	{
		public string PackageName => "tests";
		public string Name => "Tests";
		public string VersionString => "1.0";
		public Version Version => new(1, 0);
		public string BuildString => "1";
		public Microsoft.Maui.ApplicationModel.AppTheme RequestedTheme => Microsoft.Maui.ApplicationModel.AppTheme.Light;
		public Microsoft.Maui.ApplicationModel.AppPackagingModel PackagingModel => Microsoft.Maui.ApplicationModel.AppPackagingModel.Unpackaged;
		public Microsoft.Maui.ApplicationModel.LayoutDirection RequestedLayoutDirection => Microsoft.Maui.ApplicationModel.LayoutDirection.LeftToRight;
		public void ShowSettingsUI()
		{
		}
	}

	sealed class RecordingWindowHandler() : Microsoft.Maui.Handlers.ElementHandler<IWindow, object>(new PropertyMapper<IWindow, RecordingWindowHandler>())
	{
		protected override object CreatePlatformElement() => new();
	}

	sealed class StubPageHandler() : Microsoft.Maui.Handlers.ViewHandler<IView, object>(new PropertyMapper<IView, StubPageHandler>())
	{
		protected override object CreatePlatformView() => new();
	}
}
