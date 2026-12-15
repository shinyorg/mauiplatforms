using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Drawn.Media;
using Microsoft.Maui.Platform.Skia.Handlers;
using Microsoft.Maui.Platform.Skia.Media;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;

namespace Microsoft.Maui.Platform.Drawn.Skia;

/// <summary>The Skia backend's <see cref="IDrawnPlatform"/> and handler factory.</summary>
public sealed class SkiaDrawnPlatform : IDrawnPlatform, IDrawnHandlerFactory
{
	public static readonly SkiaDrawnPlatform Instance = new();

	EventHandler<DrawnPreviewKeyEventArgs>? _previewKey;
	bool _hooked;
	SkiaDrawnMediaPlatform? _media;

	SkiaDrawnPlatform()
	{
	}

	public string Backend => "Skia";

	public bool IsApple => SkiaPlatform.IsApple || OperatingSystem.IsMacOS() || OperatingSystem.IsIOS();

	public event EventHandler<DrawnPreviewKeyEventArgs>? PreviewKey
	{
		add
		{
			_previewKey += value;
			if (_hooked)
				return;
			_hooked = true;
			SkiaRoot.PreviewKeyDown += (sender, e) => Raise(sender, e, keyUp: false);
			SkiaRoot.PreviewKeyUp += (sender, e) => Raise(sender, e, keyUp: true);
		}
		remove => _previewKey -= value;
	}

	void Raise(object? sender, SkiaKeyEventArgs e, bool keyUp)
	{
		if (_previewKey is not { } handlers || sender is not SkiaRoot root)
			return;
		var key = SkiaDrawnConvert.Key(e);
		key.Handled = e.Handled;
		handlers(this, new DrawnPreviewKeyEventArgs(key, keyUp, root.VirtualWindow, root.IsTextInputFocused));
		e.Handled |= key.Handled;
	}

	public bool SetFieldFrame(object target, bool visible)
	{
		var field = target as SkiaTextBoxView ?? (target as IElementHandler)?.PlatformView as SkiaTextBoxView;
		if (field is null)
			return false;
		field.ShowFrame = visible;
		return true;
	}

	public bool SetScrollMouseDrag(object target, bool allow)
	{
		var scroll = target as SkiaScrollView ?? (target as IElementHandler)?.PlatformView as SkiaScrollView;
		if (scroll is null)
			return false;
		scroll.AllowsMouseDrag = allow;
		return true;
	}

	/// <summary>The host's media platform (registered by its UseMauiAppSkia…), from the running app's services.</summary>
	public IDrawnMediaPlatform? Media
		=> _media ??= IPlatformApplication.Current?.Services.GetService<ISkiaMediaPlatform>() is { } platform ? new SkiaDrawnMediaPlatform(platform) : null;

	public Automation.IDrawnAutomation? Automation => SkiaDrawnAutomation.Instance;

	public IElementHandler CreateRendererHandler() => new SkiaDrawnHandler();

	public IElementHandler CreateDecoratorHandler() => new SkiaDrawnContentViewHandler();

	public IDrawnHandlerBridge CreateHandlerBridge(IViewHandler owner) => new SkiaDrawnHandlerBridge(owner);

	public IPropertyMapper<IView, IViewHandler> ViewMapper => SkiaViewHandler.ViewMapper;

	public IElementHandler CreateVideoHandler() => new SkiaDrawnVideoHandler();
}

public static class SkiaDrawnHostingExtensions
{
	/// <summary>
	/// Runs drawn controls (<see cref="DrawnView"/> subclasses, and the renderers and decorators registered with
	/// <c>AddDrawnRenderer</c> / <c>AddDrawnDecorator</c>) on the Skia backend.
	/// </summary>
	public static MauiAppBuilder UseDrawnSkia(this MauiAppBuilder builder)
	{
		return builder.UseDrawnBackend(SkiaDrawnPlatform.Instance, SkiaDrawnPlatform.Instance);
	}
}
