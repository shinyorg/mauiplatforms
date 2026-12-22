using System.Diagnostics.CodeAnalysis;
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
    public static MauiAppBuilder UseTvOSMauiApp<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder) where TApp : class, IApplication
    {
        builder.Services.TryAddSingleton<IApplication, TApp>();
        TvOSViewProperties.EnsureRegistered();

        builder.ConfigureMauiHandlers(handlers =>
        {
            handlers.AddHandler<IWindow, WindowHandler>();
            handlers.AddHandler<IContentView, ContentPageHandler>();
            handlers.AddHandler(typeof(Microsoft.Maui.Controls.NavigationPage), typeof(NavigationPageHandler));
            handlers.AddHandler<ILayout, LayoutHandler>();
            handlers.AddHandler<ILabel, LabelHandler>();
            handlers.AddHandler<IButton, ButtonHandler>();
            handlers.AddHandler<IApplication, ApplicationHandler>();
            handlers.AddHandler<IScrollView, ScrollViewHandler>();
            handlers.AddHandler<IEntry, EntryHandler>();
            handlers.AddHandler<IPicker, PickerHandler>();
            handlers.AddHandler<ISlider, SliderHandler>();
            handlers.AddHandler<IActivityIndicator, ActivityIndicatorHandler>();
            handlers.AddHandler<IProgress, ProgressBarHandler>();
            handlers.AddHandler<IShapeView, ShapeViewHandler>();
            handlers.AddHandler<IBorderView, BorderHandler>();
            handlers.AddHandler<ISwitch, SwitchHandler>();
            handlers.AddHandler(typeof(Microsoft.Maui.Controls.Image), typeof(ImageHandler));
            handlers.AddHandler(typeof(Microsoft.Maui.Controls.CollectionView), typeof(CollectionViewHandler));
            handlers.AddHandler(typeof(Microsoft.Maui.Controls.CarouselView), typeof(CarouselViewHandler));
            handlers.AddHandler(typeof(Microsoft.Maui.Controls.TabbedPage), typeof(TabbedPageHandler));
            handlers.AddHandler(typeof(Microsoft.Maui.Controls.FlyoutPage), typeof(FlyoutPageHandler));
            handlers.AddHandler(typeof(Microsoft.Maui.Controls.Shell), typeof(ShellHandler));
            handlers.AddHandler<ISearchBar, SearchBarHandler>();
            handlers.AddHandler<Controls.MapView, MapViewHandler>();
            handlers.AddHandler<IGraphicsView, GraphicsViewHandler>();
            AddControlHandlers(handlers);
        });

        builder.Services.TryAddSingleton<IDispatcher, TvOSDispatcher>();

        // Animations tick from a CADisplayLink on the main thread (MAUI's platform-neutral default is a thread-pool timer).
        builder.Services.RemoveAll<ITicker>();
        builder.Services.AddSingleton<ITicker, TvOSTicker>();

        // GraphicsView drawables: CoreGraphics text measuring and image decoding (Microsoft.Maui.Graphics has no tvOS build).
        builder.Services.TryAddSingleton<IStringSizeService, TvOSStringSizeService>();
        builder.Services.TryAddSingleton<IImageLoadingService, TvOSImageLoadingService>();

        // DisplayAlertAsync / DisplayActionSheetAsync / DisplayPromptAsync
        TvOSDialogs.Register(builder.Services);

        return builder;
    }

    // The input controls tvOS lacks natively, and the controls it can't show at all (they get a placeholder or show
    // only their content, and log once, instead of failing with no handler)
    static void AddControlHandlers(IMauiHandlersCollection handlers)
    {
        handlers.AddHandler<ICheckBox, CheckBoxHandler>();
        handlers.AddHandler(typeof(Microsoft.Maui.Controls.RadioButton), typeof(RadioButtonHandler));
        handlers.AddHandler<IStepper, StepperHandler>();
        handlers.AddHandler<IDatePicker, DatePickerHandler>();
        handlers.AddHandler<ITimePicker, TimePickerHandler>();
        handlers.AddHandler(typeof(Microsoft.Maui.Controls.ImageButton), typeof(ImageButtonHandler));
        handlers.AddHandler(typeof(Microsoft.Maui.Controls.IndicatorView), typeof(IndicatorViewHandler));
        handlers.AddHandler<IEditor, EditorHandler>();

        handlers.AddHandler(typeof(Microsoft.Maui.Controls.WebView), typeof(UnsupportedViewHandler));
        handlers.AddHandler(typeof(Microsoft.Maui.Controls.HybridWebView), typeof(UnsupportedViewHandler));
#pragma warning disable CS0618 // obsolete in MAUI: registered so they show a placeholder instead of failing
        handlers.AddHandler(typeof(Microsoft.Maui.Controls.ListView), typeof(UnsupportedViewHandler));
        handlers.AddHandler(typeof(Microsoft.Maui.Controls.TableView), typeof(UnsupportedViewHandler));
#pragma warning restore CS0618
        handlers.AddHandler(typeof(Microsoft.Maui.Controls.SwipeView), typeof(ContentOnlyViewHandler));
        handlers.AddHandler(typeof(Microsoft.Maui.Controls.RefreshView), typeof(ContentOnlyViewHandler));
    }
}
