using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Web;

namespace SampleWeb.Pages;

/// <summary>Unhandled exceptions are reported through WebMauiApplication.UnhandledException and the app keeps running.</summary>
public class ErrorHandlingPage : SpecimenPage
{
	public ErrorHandlingPage() : base("Error Handling",
		"On WebAssembly an unhandled exception would end the .NET runtime and leave the page dead. Platform.Maui.Web "
		+ "writes it to the console with its .NET stack, raises WebMauiApplication.UnhandledException, and keeps the app running.")
	{
		var readout = Muted(string.Empty, 13);
		var count = 0;
		void OnUnhandled(object? sender, UnhandledExceptionEventArgs e)
			=> readout.Text = $"UnhandledException #{++count}: {(e.ExceptionObject as Exception)?.Message} (IsTerminating: {e.IsTerminating})";
		Loaded += (_, _) => WebMauiApplication.UnhandledException += OnUnhandled;
		Unloaded += (_, _) => WebMauiApplication.UnhandledException -= OnUnhandled;

		var asyncVoid = new Button { Text = "Throw from an async void handler" };
		asyncVoid.Clicked += async (_, _) =>
		{
			await Task.Delay(10);
			throw new InvalidOperationException("Thrown after an await in a Clicked handler");
		};
		var dispatched = new Button { Text = "Throw from a dispatched action" };
		dispatched.Clicked += (_, _) => Dispatcher.Dispatch(() => throw new InvalidOperationException("Thrown inside Dispatcher.Dispatch"));

		Specimen("Throw, and keep going", "Press a button, then use the rest of the gallery: it still works.",
			new VerticalStackLayout { Spacing = 12, Children = { asyncVoid, dispatched, readout } });
	}
}
