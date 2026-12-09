using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Essentials.Impeller.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Web;

namespace MauiApkRunner;

/// <summary>
/// What the app's MauiProgram is rewritten to call on the Impeller renderer:
///  - UseMauiApp&lt;TApp&gt;() becomes the same app drawn by Flutter's Impeller (UseMauiAppImpellerWeb + its essentials),
///  - MauiAppBuilder.Build() builds as is: the Impeller backend has no companion libraries (Maps, Shiny controls,
///    SkiaSharp views or web views), so apps using those show their placeholder views here.
/// </summary>
public static class MauiShim
{
	public static MauiAppBuilder UseMauiApp<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
		MauiAppBuilder builder)
		where TApp : class, IApplication =>
		UseMauiApp(builder, sp => ActivatorUtilities.CreateInstance<TApp>(sp));

	public static MauiAppBuilder UseMauiApp<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
		MauiAppBuilder builder,
		Func<IServiceProvider, TApp> implementationFactory)
		where TApp : class, IApplication =>
		builder
			.UseMauiAppImpellerWeb(sp => HideSingleItemFlyout(implementationFactory(sp)))
			.UseImpellerWebEssentials();

	public static MauiApp Build(MauiAppBuilder builder)
	{
		var unsupported = new[] { "Microsoft.Maui.Controls.Maps", "Shiny.Maui.Controls", "SkiaSharp.Views.Maui.Controls" }
			.Where(ShimContext.Uses)
			.ToList();
		if (unsupported.Count > 0)
			ShimContext.Log($"The Impeller renderer has nothing for {string.Join(", ", unsupported)}: those views show placeholders (try the Skia renderer).");
		return builder.Build();
	}

	/// <summary>
	/// A Shell with nothing to choose between (the template's single "Home" page) gets no side menu, as on the HTML
	/// renderer. Set when the Shell joins its window, before anything draws it.
	/// </summary>
	static TApp HideSingleItemFlyout<TApp>(TApp app)
	{
		if (app is Application application)
			application.DescendantAdded += (_, e) =>
			{
				if (e.Element is Shell { FlyoutBehavior: FlyoutBehavior.Flyout } shell && FlyoutEntries(shell) <= 1)
					shell.FlyoutBehavior = FlyoutBehavior.Disabled;
			};
		return app;
	}

	static int FlyoutEntries(Shell shell) => shell.Items
		.Where(Shell.GetFlyoutItemIsVisible)
		.Sum(i => i.FlyoutDisplayOptions == FlyoutDisplayOptions.AsMultipleItems ? i.Items.Count : 1);
}
