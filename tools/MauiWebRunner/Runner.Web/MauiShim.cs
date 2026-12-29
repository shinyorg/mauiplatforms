using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Platform.Web.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web.Hosting;
using Shiny;

namespace MauiApkRunner;

/// <summary>
/// What the app's MauiProgram is rewritten to call:
///  - UseMauiApp&lt;TApp&gt;() becomes the same app on the browser backend,
///  - MauiAppBuilder.Build() first adds the web registrations of the libraries the app uses, after the app's own
///    (UseShinyControls(), UseSkiaSharp()...) so that the web handlers win.
/// </summary>
public static class MauiShim
{
	/// <summary>A library the runner has a web build of, and how to turn it on.</summary>
	record WebCompanion(string Assembly, string Registration, Func<MauiAppBuilder, MauiAppBuilder> Register);

	static readonly WebCompanion[] Companions =
	[
		new("SkiaSharp.Views.Maui.Controls", "UseSkiaSharpWeb()", b => b.UseSkiaSharpWeb()),
		new("Microsoft.Maui.Controls.Maps", "UseMauiMapsWeb()", b => b.UseMauiMapsWeb()),
		new("Shiny.Maui.Controls", "UseShinyControlsWeb()", b => b.UseShinyControlsWeb()),
		new("Shiny.Maui.Controls.Camera", "UseShinyCameraWeb()", b => b.UseShinyCameraWeb()),
		new("Shiny.Maui.Controls.MediaElement", "UseShinyMediaElementWeb()", b => b.UseShinyMediaElementWeb()),
	];

	public static MauiAppBuilder UseMauiApp<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
		MauiAppBuilder builder)
		where TApp : class, IApplication =>
		// The runner hosts apps it didn't compile, so it activates the app type itself (the backend takes a factory).
		UseMauiApp(builder, sp => ActivatorUtilities.CreateInstance<TApp>(sp));

	public static MauiAppBuilder UseMauiApp<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
		MauiAppBuilder builder,
		Func<IServiceProvider, TApp> implementationFactory)
		where TApp : class, IApplication =>
		builder.UseMauiAppWeb(implementationFactory).UseWebEssentials();

	public static MauiApp Build(MauiAppBuilder builder)
	{
		var used = Companions.Where(c => ShimContext.Uses(c.Assembly)).ToList();
		used.ForEach(c => c.Register(builder));
		ShimContext.Log(used.Count > 0
			? $"Web companions added: {string.Join(", ", used.Select(c => $"{c.Assembly} -> {c.Registration}"))}"
			: "No web companions needed");

		return builder.Build();
	}

	/// <summary>
	/// A Shell with nothing to choose between (the template's single "Home" page) gets no side menu: the hamburger
	/// would open a flyout with one entry. Apps with several flyout entries keep theirs, since it's their navigation.
	/// </summary>
	public static void HideSingleItemFlyout() =>
		ShellHandler.Mapper.PrependToMapping(nameof(Shell.FlyoutBehavior), (_, shell) =>
		{
			if (shell.FlyoutBehavior == FlyoutBehavior.Flyout && FlyoutEntries(shell) <= 1)
				shell.FlyoutBehavior = FlyoutBehavior.Disabled;
		});

	static int FlyoutEntries(Shell shell) => shell.Items
		.Where(Shell.GetFlyoutItemIsVisible)
		.Sum(i => i.FlyoutDisplayOptions == FlyoutDisplayOptions.AsMultipleItems ? i.Items.Count : 1);
}
