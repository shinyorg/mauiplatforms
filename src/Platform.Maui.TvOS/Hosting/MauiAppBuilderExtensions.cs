using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Animations;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.TvOS.Dispatching;
using Microsoft.Maui.Platform.TvOS.Handlers;

namespace Microsoft.Maui.Platform.TvOS.Hosting;

public static class MauiAppBuilderExtensions
{
    /// <summary>Runs the MAUI app on Apple TV.</summary>
    /// <param name="builder">The app builder.</param>
    /// <param name="createApp">Creates the app (<c>_ =&gt; new App()</c>, or with services from the provider): a type-based
    /// registration would activate it by reflection, which no backend here uses.</param>
    public static MauiAppBuilder UseTvOSMauiApp<TApp>(this MauiAppBuilder builder, Func<IServiceProvider, TApp> createApp) where TApp : class, IApplication
    {
        builder.Services.TryAddSingleton<IApplication>(createApp);
        TvOSViewProperties.EnsureRegistered();

        builder.ConfigureMauiHandlers(handlers =>
        {
            handlers.AddHandler<IWindow>(static _ => new WindowHandler());
            handlers.AddHandler<IContentView>(static _ => new ContentPageHandler());
            handlers.AddHandler<Microsoft.Maui.Controls.NavigationPage>(static _ => new NavigationPageHandler());
            handlers.AddHandler<ILayout>(static _ => new LayoutHandler());
            handlers.AddHandler<ILabel>(static _ => new LabelHandler());
            handlers.AddHandler<IButton>(static _ => new ButtonHandler());
            handlers.AddHandler<IApplication>(static _ => new ApplicationHandler());
            handlers.AddHandler<IScrollView>(static _ => new ScrollViewHandler());
            handlers.AddHandler<IEntry>(static _ => new EntryHandler());
            handlers.AddHandler<IPicker>(static _ => new PickerHandler());
            handlers.AddHandler<ISlider>(static _ => new SliderHandler());
            handlers.AddHandler<IActivityIndicator>(static _ => new ActivityIndicatorHandler());
            handlers.AddHandler<IProgress>(static _ => new ProgressBarHandler());
            handlers.AddHandler<IShapeView>(static _ => new ShapeViewHandler());
            handlers.AddHandler<IBorderView>(static _ => new BorderHandler());
            handlers.AddHandler<ISwitch>(static _ => new SwitchHandler());
            handlers.AddHandler<Microsoft.Maui.Controls.Image>(static _ => new ImageHandler());
            handlers.AddHandler<Microsoft.Maui.Controls.CollectionView>(static _ => new CollectionViewHandler());
            handlers.AddHandler<Microsoft.Maui.Controls.CarouselView>(static _ => new CarouselViewHandler());
            handlers.AddHandler<Microsoft.Maui.Controls.TabbedPage>(static _ => new TabbedPageHandler());
            handlers.AddHandler<Microsoft.Maui.Controls.FlyoutPage>(static _ => new FlyoutPageHandler());
            handlers.AddHandler<Microsoft.Maui.Controls.Shell>(static _ => new ShellHandler());
            handlers.AddHandler<ISearchBar>(static _ => new SearchBarHandler());
            handlers.AddHandler<Controls.MapView>(static _ => new MapViewHandler());
            handlers.AddHandler<IGraphicsView>(static _ => new GraphicsViewHandler());
            AddControlHandlers(handlers);
        });

        builder.Services.TryAddSingleton<IDispatcher>(static _ => new TvOSDispatcher());

        // Animations tick from a CADisplayLink on the main thread (MAUI's platform-neutral default is a thread-pool timer).
        builder.Services.RemoveAll<ITicker>();
        builder.Services.AddSingleton<ITicker>(static _ => new TvOSTicker());

        // GraphicsView drawables: CoreGraphics text measuring and image decoding (Microsoft.Maui.Graphics has no tvOS build).
        builder.Services.TryAddSingleton<IStringSizeService>(static _ => new TvOSStringSizeService());
        builder.Services.TryAddSingleton<IImageLoadingService>(static _ => new TvOSImageLoadingService());

        // DisplayAlertAsync / DisplayActionSheetAsync / DisplayPromptAsync
        TvOSDialogs.Register(builder.Services);

        return builder;
    }

    // The input controls tvOS lacks natively, and the controls it can't show at all (they get a placeholder or show
    // only their content, and log once, instead of failing with no handler)
    static void AddControlHandlers(IMauiHandlersCollection handlers)
    {
        handlers.AddHandler<ICheckBox>(static _ => new CheckBoxHandler());
        handlers.AddHandler<Microsoft.Maui.Controls.RadioButton>(static _ => new RadioButtonHandler());
        handlers.AddHandler<IStepper>(static _ => new StepperHandler());
        handlers.AddHandler<IDatePicker>(static _ => new DatePickerHandler());
        handlers.AddHandler<ITimePicker>(static _ => new TimePickerHandler());
        handlers.AddHandler<Microsoft.Maui.Controls.ImageButton>(static _ => new ImageButtonHandler());
        handlers.AddHandler<Microsoft.Maui.Controls.IndicatorView>(static _ => new IndicatorViewHandler());
        handlers.AddHandler<IEditor>(static _ => new EditorHandler());

        handlers.AddHandler<Microsoft.Maui.Controls.WebView>(static _ => new UnsupportedViewHandler());
        handlers.AddHandler<Microsoft.Maui.Controls.HybridWebView>(static _ => new UnsupportedViewHandler());
#pragma warning disable CS0618 // obsolete in MAUI: registered so they show a placeholder instead of failing
        handlers.AddHandler<Microsoft.Maui.Controls.ListView>(static _ => new UnsupportedViewHandler());
        handlers.AddHandler<Microsoft.Maui.Controls.TableView>(static _ => new UnsupportedViewHandler());
#pragma warning restore CS0618
        handlers.AddHandler<Microsoft.Maui.Controls.SwipeView>(static _ => new ContentOnlyViewHandler());
        handlers.AddHandler<Microsoft.Maui.Controls.RefreshView>(static _ => new ContentOnlyViewHandler());
    }
}
