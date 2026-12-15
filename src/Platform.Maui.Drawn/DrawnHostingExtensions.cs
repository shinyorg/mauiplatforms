using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;

[assembly: InternalsVisibleTo("Platform.Maui.Drawn.Skia")]
[assembly: InternalsVisibleTo("Platform.Maui.Drawn.Impeller")]
[assembly: InternalsVisibleTo("Platform.Maui.Drawn.Graphics")]

namespace Microsoft.Maui.Platform.Drawn;

/// <summary>Sets up drawn controls on a <see cref="MauiAppBuilder"/>.</summary>
public static class DrawnHostingExtensions
{
	/// <summary>
	/// Draws <typeparamref name="TView"/> (a view type with no handler on the drawn backends) with the renderer
	/// <paramref name="factory"/> makes, one per handler, on whichever drawn backend the app runs: call it with the
	/// backend's adapter (<c>UseDrawnSkia()</c>, <c>UseDrawnImpeller()</c>, <c>UseDrawnGraphics()</c>), in any order.
	/// Subclasses of <typeparamref name="TView"/> without a registration of their own use it too.
	/// </summary>
	public static MauiAppBuilder AddDrawnRenderer<TView>(this MauiAppBuilder builder, Func<DrawnRenderer> factory)
		where TView : IView
	{
		DrawnRegistry.Renderers.Add((static view => view is TView, factory));
		builder.ConfigureMauiHandlers(handlers =>
			handlers.AddHandler<TView>(static services => Factory(services).CreateRendererHandler()));
		return builder;
	}

	/// <summary>
	/// Adds the decorator <paramref name="factory"/> makes to <typeparamref name="TView"/>, a content view the backend
	/// draws as any ContentView (background, border, clip, content), with the decorator's drawing around it.
	/// </summary>
	public static MauiAppBuilder AddDrawnDecorator<TView>(this MauiAppBuilder builder, Func<DrawnDecorator> factory)
		where TView : IContentView
	{
		DrawnRegistry.Decorators.Add((static view => view is TView, factory));
		builder.ConfigureMauiHandlers(handlers =>
			handlers.AddHandler<TView>(static services => Factory(services).CreateDecoratorHandler()));
		return builder;
	}

	/// <summary>
	/// Runs <see cref="DrawnView"/> controls on stock .NET MAUI (iOS, Android, Mac Catalyst, Windows), inside the
	/// platform's GraphicsView. Renderers and decorators for other view types aren't used there: those views keep their
	/// native handlers.
	/// </summary>
	public static MauiAppBuilder UseDrawnNative(this MauiAppBuilder builder)
	{
		DrawnPlatform.SetCurrent(NativeDrawnPlatform.Instance);
		DrawnPlatform.Factory = NativeDrawnPlatform.Instance;
		builder.ConfigureMauiHandlers(handlers =>
			handlers.AddHandler<DrawnView>(static _ => new Microsoft.Maui.Handlers.GraphicsViewHandler()));
		builder.Services.AddSingleton<IDrawnHandlerFactory>(NativeDrawnPlatform.Instance);
		return builder;
	}

	/// <summary>Called by a backend adapter's <c>UseDrawn…()</c>: registers its handlers and platform.</summary>
	public static MauiAppBuilder UseDrawnBackend(this MauiAppBuilder builder, IDrawnPlatform platform, IDrawnHandlerFactory factory)
	{
		DrawnPlatform.SetCurrent(platform);
		DrawnPlatform.Factory = factory;
		builder.Services.AddSingleton(factory);
		builder.ConfigureMauiHandlers(handlers =>
			handlers.AddHandler<Media.DrawnVideoView>(static services => Factory(services).CreateVideoHandler()));
		builder.Services.AddSingleton(platform);
		builder.ConfigureMauiHandlers(handlers =>
			handlers.AddHandler<DrawnView>(static services => Factory(services).CreateRendererHandler()));
		return builder;
	}

	static IDrawnHandlerFactory Factory(IServiceProvider services)
		=> services.GetService<IDrawnHandlerFactory>()
			?? throw new InvalidOperationException("Drawn controls need a backend adapter: call UseDrawnSkia(), UseDrawnImpeller(), UseDrawnGraphics() or UseDrawnNative().");

	sealed class NativeDrawnPlatform : IDrawnPlatform, IDrawnHandlerFactory
	{
		public static readonly NativeDrawnPlatform Instance = new();

		public string Backend => "Native";

		public bool IsApple => DrawnPlatform.IsAppleOperatingSystem;

		public event EventHandler<DrawnPreviewKeyEventArgs>? PreviewKey
		{
			add { }
			remove { }
		}

		public bool SetFieldFrame(object target, bool visible) => false;

		public bool SetScrollMouseDrag(object target, bool allow) => false;

		public Media.IDrawnMediaPlatform? Media => null;

		public Automation.IDrawnAutomation? Automation => null;

		public IPropertyMapper<IView, IViewHandler> ViewMapper => Microsoft.Maui.Handlers.ViewHandler.ViewMapper;

		public IElementHandler CreateRendererHandler()
			=> throw new NotSupportedException("Drawn renderers are for the drawn backends; on native .NET MAUI the view keeps its own handler.");

		public IElementHandler CreateDecoratorHandler()
			=> throw new NotSupportedException("Drawn decorators are for the drawn backends; on native .NET MAUI the view keeps its own handler.");

		public IDrawnHandlerBridge CreateHandlerBridge(IViewHandler owner)
			=> throw new NotSupportedException("Drawn handlers are for the drawn backends; on native .NET MAUI the view keeps its own handler.");

		public IElementHandler CreateVideoHandler()
			=> throw new NotSupportedException("DrawnVideoView is for the drawn backends.");
	}
}

/// <summary>Makes a backend adapter's handlers. Each adapter registers one.</summary>
public interface IDrawnHandlerFactory
{
	/// <summary>A handler hosting a <see cref="DrawnRenderer"/> (for a <see cref="DrawnView"/> or a registered view type).</summary>
	IElementHandler CreateRendererHandler();

	/// <summary>The backend's content view handler with a <see cref="DrawnDecorator"/> around its drawing.</summary>
	IElementHandler CreateDecoratorHandler();

	/// <summary>The backend's side of a <see cref="DrawnViewHandler{TView}"/> (<paramref name="owner"/>): its node.</summary>
	IDrawnHandlerBridge CreateHandlerBridge(IViewHandler owner);

	/// <summary>The backend's view mapper, which applies a view's common properties to its node.</summary>
	IPropertyMapper<IView, IViewHandler> ViewMapper { get; }

	/// <summary>The handler drawing a <see cref="Media.DrawnVideoView"/> with the backend's video node.</summary>
	IElementHandler CreateVideoHandler();
}

/// <summary>Marks the adapters' handlers, so a <see cref="DrawnView"/> can tell them from the platform's GraphicsView.</summary>
internal interface IDrawnAdapterHandler
{
}

/// <summary>
/// The renderers and decorators registered for view types. A view gets the last registration whose type it is (an
/// instance of the type or a subclass): register a base type before its subclasses.
/// </summary>
public static class DrawnRegistry
{
	internal static readonly List<(Func<IView, bool> Matches, Func<DrawnRenderer> Create)> Renderers = [];
	internal static readonly List<(Func<IView, bool> Matches, Func<DrawnDecorator> Create)> Decorators = [];

	/// <summary>The renderer for <paramref name="view"/>: its own for a <see cref="DrawnView"/>, else the registered one.</summary>
	public static DrawnRenderer CreateRenderer(IView view)
	{
		if (view is DrawnView drawn)
			return drawn.CreateRenderer();
		return Find(Renderers, view)?.Invoke()
			?? throw new InvalidOperationException($"No drawn renderer is registered for {view}.");
	}

	/// <summary>The decorator registered for <paramref name="view"/>'s type (or a base type).</summary>
	public static DrawnDecorator CreateDecorator(IView view)
		=> Find(Decorators, view)?.Invoke()
			?? throw new InvalidOperationException($"No drawn decorator is registered for {view}.");

	static Func<T>? Find<T>(List<(Func<IView, bool> Matches, Func<T> Create)> registrations, IView view)
		=> registrations.LastOrDefault(r => r.Matches(view)).Create;
}
