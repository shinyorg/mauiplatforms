using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Essentials.MauiGraphics.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Maps;
using Microsoft.Maui.Platform.MauiGraphics.Web;
using Shiny;

namespace MauiApkRunner;

/// <summary>
/// What the app's MauiProgram is rewritten to call on the Graphics renderer:
///  - UseMauiApp&lt;TApp&gt;() becomes the same app drawn through Microsoft.Maui.Graphics (UseMauiAppMgWeb + its essentials),
///  - MauiAppBuilder.Build() first adds the Graphics registrations of the libraries the app uses, after the app's own,
///    so that the Graphics handlers win. SkiaSharp views have none: this backend has no SkiaSharp.
/// </summary>
public static class MauiShim
{
	record Companion(string Assembly, string Registration, Func<MauiAppBuilder, MauiAppBuilder> Register);

	static readonly Companion[] Companions =
	[
		new("Microsoft.Maui.Controls.Maps", "UseMauiMapsMg()", b => b.UseMauiMapsMg()),
		new("Shiny.Maui.Controls", "UseShinyControlsMg().UseShinyControlsMgHandlers().UseShinyControlsMgWeb()",
			b => b.UseShinyControlsMg().UseShinyControlsMgHandlers().UseShinyControlsMgWeb()),
		new("Shiny.Maui.Controls.Camera", "UseShinyCameraMg()", b => b.UseShinyCameraMg()),
		new("Shiny.Maui.Controls.MediaElement", "UseShinyMediaElementMg()", b => b.UseShinyMediaElementMg()),
	];

	public static MauiAppBuilder UseMauiApp<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
		MauiAppBuilder builder)
		where TApp : class, IApplication =>
		UseMauiApp(builder, sp => ActivatorUtilities.CreateInstance<TApp>(sp));

	public static MauiAppBuilder UseMauiApp<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
		MauiAppBuilder builder,
		Func<IServiceProvider, TApp> implementationFactory)
		where TApp : class, IApplication =>
		builder
			.UseMauiAppMgWeb(sp => HideSingleItemFlyout(implementationFactory(sp)))
			.UseMgWebEssentials();

	public static MauiApp Build(MauiAppBuilder builder)
	{
		var used = Companions.Where(c => ShimContext.Uses(c.Assembly)).ToList();
		used.ForEach(c => c.Register(builder));
		ShimContext.Log(used.Count > 0
			? $"Graphics companions added: {string.Join(", ", used.Select(c => $"{c.Assembly} -> {c.Registration}"))}"
			: "No Graphics companions needed");
		if (ShimContext.Uses("SkiaSharp.Views.Maui.Controls"))
			ShimContext.Log("The app uses SkiaSharp views, which the Graphics renderer can't draw: try the Skia renderer.");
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
