using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Animations;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web.Handlers;
using Microsoft.Maui.Platform.Web;
using Microsoft.Maui.Platform.Measure;

namespace Microsoft.Maui.Platform.Web.Hosting;

public static class AppHostBuilderExtensions
{
	/// <summary>
	/// Configures MAUI to render into the browser DOM. Use instead of <c>UseMauiApp</c>.
	/// </summary>
	/// <param name="builder">The app builder.</param>
	/// <param name="createApp">Creates the app (<c>_ =&gt; new App()</c>, or with services from the provider): MAUI's
	/// parameterless <c>UseMauiApp&lt;App&gt;()</c> activates it by reflection, which no backend here uses.</param>
	public static MauiAppBuilder UseMauiAppWeb<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(
		this MauiAppBuilder builder, Func<IServiceProvider, TApp> createApp)
		where TApp : class, IApplication
	{
		builder.UseMauiApp(createApp);
		// .NET MAUI and Controls have registered their mappings; anything added from here on is the app's own.
		MauiMapperChain.SealFrameworkKeys();
		builder.SetupWebDefaults();
		return builder;
	}

	static MauiAppBuilder SetupWebDefaults(this MauiAppBuilder builder)
	{
		// .NET MAUI bridges the DI registration to AppInfo.Current when the app is built.
		builder.Services.TryAddSingleton<IAppInfo>(static _ => new WebAppInfo());

		builder.Services.AddSingleton<IDispatcherProvider>(static _ => new WebDispatcherProvider());
		builder.Services.AddScoped(svc =>
		{
			DispatcherProvider.SetCurrent(svc.GetRequiredService<IDispatcherProvider>());
			return Dispatcher.GetForCurrentThread()!;
		});

		WebAlertManager.Register(builder.Services);

		builder.Services.RemoveAll<IFontRegistrar>();
		builder.Services.RemoveAll<IFontManager>();
		builder.Services.RemoveAll<IEmbeddedFontLoader>();
		builder.Services.AddSingleton<IFontRegistrar>(static _ => new WebFontRegistrar());
		// Grids measure again when they read a cell's size before measuring it (SettlingGridLayoutManager): iOS and
		// Android lay a page out more than once and get the right size on the next pass; this backend lays out once.
		builder.Services.TryAddSingleton<ILayoutManagerFactory>(static _ => new SettlingLayoutManagerFactory());
		builder.Services.AddSingleton<IFontManager>(svc => new WebFontManager(svc.GetRequiredService<IFontRegistrar>()));

#pragma warning disable CS0612, CS0618
		DependencyService.RegisterSingleton<Microsoft.Maui.Controls.Internals.IFontNamedSizeService>(new WebFontNamedSizeService());
#pragma warning restore CS0612, CS0618

		builder.Services.RemoveAll<ITicker>();
		builder.Services.AddSingleton<ITicker>(static _ => new WebTicker());

		// Modal pages are shown in the WebWindow, animated, and PushModalAsync/PopModalAsync wait for the animation.
		builder.Services.TryAddSingleton<Microsoft.Maui.Controls.Platform.IModalNavigationPlatformFactory>(static _ => new WebModalNavigationFactory());

		builder.ConfigureMauiHandlers(handlers => handlers.AddWebHandlers());
		return builder;
	}

	public static IMauiHandlersCollection AddWebHandlers(this IMauiHandlersCollection handlers)
	{
		handlers.AddHandler<Application>(static _ => new ApplicationHandler());
		handlers.AddHandler<Window>(static _ => new WindowHandler());
		handlers.AddHandler<ContentPage>(static _ => new PageHandler());
		handlers.AddHandler<Layout>(static _ => new LayoutHandler());
		handlers.AddHandler<ContentView>(static _ => new ContentViewHandler());
		// ContentPresenter and any other IContentView (custom templated controls).
		handlers.AddHandler<IContentView>(static _ => new ContentViewHandler());
		handlers.AddHandler<Page>(static _ => new EmptyPageHandler());
		handlers.AddHandler<TemplatedView>(static _ => new ContentViewHandler());
		handlers.AddHandler<Label>(static _ => new LabelHandler());
		handlers.AddHandler<Button>(static _ => new ButtonHandler());
		handlers.AddHandler<Entry>(static _ => new EntryHandler());
		handlers.AddHandler<Editor>(static _ => new EditorHandler());
		handlers.AddHandler<SearchBar>(static _ => new SearchBarHandler());
		handlers.AddHandler<CheckBox>(static _ => new CheckBoxHandler());
		handlers.AddHandler<Switch>(static _ => new SwitchHandler());
		handlers.AddHandler<RadioButton>(static _ => new RadioButtonHandler());
		handlers.AddHandler<Slider>(static _ => new SliderHandler());
		handlers.AddHandler<Stepper>(static _ => new StepperHandler());
		handlers.AddHandler<ProgressBar>(static _ => new ProgressBarHandler());
		handlers.AddHandler<ActivityIndicator>(static _ => new ActivityIndicatorHandler());
		handlers.AddHandler<Image>(static _ => new ImageHandler());
		handlers.AddHandler<ImageButton>(static _ => new ImageButtonHandler());
		handlers.AddHandler<BoxView>(static _ => new ShapeViewHandler());
		// Controls registers each concrete shape, so a registration on the Shape base type would lose.
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Rectangle>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.RoundRectangle>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Ellipse>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Line>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Path>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Polygon>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Polyline>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Border>(static _ => new BorderHandler());
#pragma warning disable CS0618 // Frame is obsolete but still used
		handlers.AddHandler<Frame>(static _ => new FrameHandler());
#pragma warning restore CS0618
		handlers.AddHandler<ScrollView>(static _ => new ScrollViewHandler());
		handlers.AddHandler<Picker>(static _ => new PickerHandler());
		handlers.AddHandler<DatePicker>(static _ => new DatePickerHandler());
		handlers.AddHandler<TimePicker>(static _ => new TimePickerHandler());
		handlers.AddHandler<NavigationPage>(static _ => new NavigationPageHandler());
		handlers.AddHandler<TabbedPage>(static _ => new TabbedPageHandler());
		handlers.AddHandler<FlyoutPage>(static _ => new FlyoutPageHandler());
		handlers.AddHandler<Shell>(static _ => new ShellHandler());
		handlers.AddHandler<CollectionView>(static _ => new CollectionViewHandler());
		handlers.AddHandler<WebView>(static _ => new WebViewHandler());
		handlers.AddHandler<GraphicsView>(static _ => new GraphicsViewHandler());
		handlers.AddHandler<CarouselView>(static _ => new CarouselViewHandler());
		handlers.AddHandler<IndicatorView>(static _ => new IndicatorViewHandler());
		handlers.AddHandler<RefreshView>(static _ => new RefreshViewHandler());
		handlers.AddHandler<SwipeView>(static _ => new SwipeViewHandler());
#pragma warning disable CS0618 // ListView and TableView are obsolete; render a placeholder rather than crash
		handlers.AddHandler<ListView>(static _ => new UnsupportedViewHandler());
		handlers.AddHandler<TableView>(static _ => new UnsupportedViewHandler());
#pragma warning restore CS0618
		handlers.AddHandler<HybridWebView>(static _ => new HybridWebViewHandler());
		// Not rendered on the web yet; resolving them must not hit Controls' throwing stubs.
		handlers.AddHandler<MenuBar>(static _ => new NullElementHandler());
		handlers.AddHandler<MenuBarItem>(static _ => new NullElementHandler());
		handlers.AddHandler<MenuFlyoutItem>(static _ => new NullElementHandler());
		handlers.AddHandler<MenuFlyoutSeparator>(static _ => new NullElementHandler());
		handlers.AddHandler<MenuFlyoutSubItem>(static _ => new NullElementHandler());
		handlers.AddHandler<SwipeItem>(static _ => new NullElementHandler());
		return handlers;
	}

}
