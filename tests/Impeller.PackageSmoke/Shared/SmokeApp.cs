using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace ImpellerSmoke;

/// <summary>One page with a label: enough to need the core, the host and the native library at build and run time.</summary>
public class SmokeApp : Application
{
	protected override Window CreateWindow(IActivationState? activationState)
		=> new(new ContentPage { Content = new Label { Text = "Impeller package smoke test" } });
}
