using Microsoft.Maui.Controls;
using Shiny.Maui.Controls.Desktop.Docking;

namespace SampleImpeller.Pages.Shiny;

/// <summary>
/// A dock panel type, created by a delegate. The controls sample registers its panels with
/// <c>ShinyDesktopConfiguration.AddDockPanel&lt;TView&gt;</c>, which registers the view type with DI and resolves it
/// by reflection; this is the same <see cref="IDockableContentFactory"/> registration with a plain constructor call.
/// </summary>
public sealed class DockPanelFactory(string panelTypeId, string? displayName, string? icon, Func<View> create) : IDockableContentFactory
{
	public string PanelTypeId { get; } = panelTypeId;

	public string DisplayName { get; } = displayName ?? panelTypeId;

	public string? Icon { get; } = icon;

	public Task<View> CreateAsync(string instanceId, CancellationToken ct = default) => Task.FromResult(create());
}
