using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Handlers;
using Microsoft.Maui.Platform.Measure;

namespace Microsoft.Maui.Platform.Impeller.Hosting;

public static class ImpellerAppHostBuilderExtensions
{
	/// <summary>
	/// The platform-neutral part of a Impeller host's UseMauiApp...: registers the drawn handlers, fonts and dialogs. Hosts
	/// call it after <c>UseMauiApp</c>, then add their dispatcher, ticker and app info. Every service and handler is
	/// registered with a factory or an instance, so nothing is activated by reflection.
	/// </summary>
	public static MauiAppBuilder ConfigureImpellerBackend(this MauiAppBuilder builder)
	{
		ImpellerRuntime.IsActive = true;
		builder.Services.AddSingleton(new ImpellerBackendMarker());
		// .NET MAUI's own handler mappers keep only the keys the app adds from here on, and the drawn handlers run them.
		MauiMapperChain.SealFrameworkKeys();

		ImpellerAlertManager.Register(builder.Services);

		builder.Services.RemoveAll<IFontRegistrar>();
		builder.Services.RemoveAll<IFontManager>();
		builder.Services.RemoveAll<IEmbeddedFontLoader>();
		builder.Services.AddSingleton<IFontRegistrar>(static _ => new ImpellerFontRegistrar());
		// Grids measure again when they read a cell's size before measuring it (SettlingGridLayoutManager): iOS and
		// Android lay a page out more than once and get the right size on the next pass; this backend lays out once.
		builder.Services.TryAddSingleton<ILayoutManagerFactory>(static _ => new SettlingLayoutManagerFactory());
		builder.Services.AddSingleton<IFontManager>(static _ => new ImpellerFontManager());
		// Microsoft.Maui.Graphics images (IImage) decoded by Impeller, which the GraphicsView canvas draws natively: controls
		// that load a bitmap to draw (Shiny's ImageEditor, charts with images) resolve this service.
		builder.Services.TryAddSingleton<Microsoft.Maui.Graphics.IImageLoadingService>(static _ => new ImpellerImageLoadingService());

#pragma warning disable CS0612, CS0618
		// An instance, not a type: DependencyService would otherwise activate the type by reflection.
		DependencyService.RegisterSingleton<Microsoft.Maui.Controls.Internals.IFontNamedSizeService>(new ImpellerFontNamedSizeService());
#pragma warning restore CS0612, CS0618

		builder.ConfigureMauiHandlers(handlers => handlers.AddImpellerHandlers());
		return builder;
	}

	public static IMauiHandlersCollection AddImpellerHandlers(this IMauiHandlersCollection handlers)
	{
		handlers.AddHandler<Application>(static _ => new ApplicationHandler());
		handlers.AddHandler<Window>(static _ => new WindowHandler());
		handlers.AddHandler<ContentPage>(static _ => new PageHandler());
		handlers.AddHandler<Page>(static _ => new EmptyPageHandler());
		handlers.AddHandler<Layout>(static _ => new LayoutHandler());
		handlers.AddHandler<ContentView>(static _ => new ContentViewHandler());
		handlers.AddHandler<IContentView>(static _ => new ContentViewHandler());
		handlers.AddHandler<TemplatedView>(static _ => new ContentViewHandler());
		handlers.AddHandler<Border>(static _ => new BorderHandler());
#pragma warning disable CS0618 // Frame is obsolete but still used
		handlers.AddHandler<Frame>(static _ => new BorderHandler());
#pragma warning restore CS0618
		handlers.AddHandler<ScrollView>(static _ => new ScrollViewHandler());
		handlers.AddHandler<Label>(static _ => new LabelHandler());
		handlers.AddHandler<Button>(static _ => new ButtonHandler());
		handlers.AddHandler<Entry>(static _ => new EntryHandler());
		handlers.AddHandler<Editor>(static _ => new EditorHandler());
		handlers.AddHandler<SearchBar>(static _ => new SearchBarHandler());
		handlers.AddHandler<Image>(static _ => new ImageHandler());
		handlers.AddHandler<CheckBox>(static _ => new CheckBoxHandler());
		handlers.AddHandler<Switch>(static _ => new SwitchHandler());
		handlers.AddHandler<Slider>(static _ => new SliderHandler());
		handlers.AddHandler<ProgressBar>(static _ => new ProgressBarHandler());
		handlers.AddHandler<ActivityIndicator>(static _ => new ActivityIndicatorHandler());
		handlers.AddHandler<GraphicsView>(static _ => new GraphicsViewHandler());
		handlers.AddHandler<BoxView>(static _ => new ShapeViewHandler());
		// Controls registers each concrete shape, so a registration on the Shape base type would lose.
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Rectangle>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.RoundRectangle>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Ellipse>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Line>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Path>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Polygon>(static _ => new ShapeViewHandler());
		handlers.AddHandler<Microsoft.Maui.Controls.Shapes.Polyline>(static _ => new ShapeViewHandler());
		handlers.AddHandler<NavigationPage>(static _ => new NavigationPageHandler());

		// Controls whose portable (net11.0) MAUI handlers are throwing stubs: drawn by the backend.
		handlers.AddHandler<ImageButton>(static _ => new ImageButtonHandler());
		handlers.AddHandler<RadioButton>(static _ => new RadioButtonHandler());
		handlers.AddHandler<Stepper>(static _ => new StepperHandler());
		handlers.AddHandler<Picker>(static _ => new PickerHandler());
		handlers.AddHandler<DatePicker>(static _ => new DatePickerHandler());
		handlers.AddHandler<TimePicker>(static _ => new TimePickerHandler());
		handlers.AddHandler<CollectionView>(static _ => new CollectionViewHandler());
		handlers.AddHandler<CarouselView>(static _ => new CarouselViewHandler());
		handlers.AddHandler<IndicatorView>(static _ => new IndicatorViewHandler());
		handlers.AddHandler<RefreshView>(static _ => new RefreshViewHandler());
		handlers.AddHandler<SwipeView>(static _ => new SwipeViewHandler());
		// Platform web views over the canvas (an iframe in the browser); a placeholder where the host has none.
		handlers.AddHandler<WebView>(static _ => new WebViewHandler());
		handlers.AddHandler<HybridWebView>(static _ => new HybridWebViewHandler());
		handlers.AddHandler<TabbedPage>(static _ => new TabbedPageHandler());
		handlers.AddHandler<FlyoutPage>(static _ => new FlyoutPageHandler());
		handlers.AddHandler<Shell>(static _ => new ShellHandler());
#pragma warning disable CS0618 // ListView and TableView are obsolete
		// Not drawn: a placeholder that names the control (both are obsolete in MAUI; use CollectionView).
		handlers.AddHandler<ListView>(static _ => new UnsupportedViewHandler());
		handlers.AddHandler<TableView>(static _ => new UnsupportedViewHandler());
#pragma warning restore CS0618
		handlers.AddHandler<MenuBar>(static _ => new NullElementHandler());
		handlers.AddHandler<MenuBarItem>(static _ => new NullElementHandler());
		handlers.AddHandler<MenuFlyoutItem>(static _ => new NullElementHandler());
		handlers.AddHandler<MenuFlyoutSeparator>(static _ => new NullElementHandler());
		handlers.AddHandler<MenuFlyoutSubItem>(static _ => new NullElementHandler());
		handlers.AddHandler<SwipeItem>(static _ => new NullElementHandler());
		
		return handlers;
	}
}
