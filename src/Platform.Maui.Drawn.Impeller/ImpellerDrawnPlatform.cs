using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;

namespace Microsoft.Maui.Platform.Drawn.Impeller;

/// <summary>The Impeller backend's <see cref="IDrawnPlatform"/> and handler factory.</summary>
public sealed class ImpellerDrawnPlatform : IDrawnPlatform, IDrawnHandlerFactory
{
	public static readonly ImpellerDrawnPlatform Instance = new();

	EventHandler<DrawnPreviewKeyEventArgs>? _previewKey;
	bool _hooked;

	ImpellerDrawnPlatform()
	{
	}

	public string Backend => "Impeller";

	public bool IsApple => ImpellerPlatform.IsApple || OperatingSystem.IsMacOS() || OperatingSystem.IsIOS();

	public event EventHandler<DrawnPreviewKeyEventArgs>? PreviewKey
	{
		add
		{
			_previewKey += value;
			if (_hooked)
				return;
			_hooked = true;
			ImpellerRoot.PreviewKeyDown += (sender, e) => Raise(sender, e, keyUp: false);
			ImpellerRoot.PreviewKeyUp += (sender, e) => Raise(sender, e, keyUp: true);
		}
		remove => _previewKey -= value;
	}

	void Raise(object? sender, ImpellerKeyEventArgs e, bool keyUp)
	{
		if (_previewKey is not { } handlers || sender is not ImpellerRoot root)
			return;
		var key = ImpellerDrawnConvert.Key(e);
		key.Handled = e.Handled;
		handlers(this, new DrawnPreviewKeyEventArgs(key, keyUp, root.VirtualWindow, root.IsTextInputFocused));
		e.Handled |= key.Handled;
	}

	public bool SetFieldFrame(object target, bool visible)
	{
		var field = target as ImpellerTextBoxView ?? (target as IElementHandler)?.PlatformView as ImpellerTextBoxView;
		if (field is null)
			return false;
		field.ShowFrame = visible;
		return true;
	}

	public bool SetScrollMouseDrag(object target, bool allow)
	{
		var scroll = target as ImpellerScrollView ?? (target as IElementHandler)?.PlatformView as ImpellerScrollView;
		if (scroll is null)
			return false;
		scroll.AllowsMouseDrag = allow;
		return true;
	}

	public IElementHandler CreateRendererHandler() => new ImpellerDrawnHandler();

	public IElementHandler CreateDecoratorHandler() => new ImpellerDrawnContentViewHandler();
}

public static class ImpellerDrawnHostingExtensions
{
	/// <summary>
	/// Runs drawn controls (<see cref="DrawnView"/> subclasses, and the renderers and decorators registered with
	/// <c>AddDrawnRenderer</c> / <c>AddDrawnDecorator</c>) on the Impeller backend.
	/// </summary>
	public static MauiAppBuilder UseDrawnImpeller(this MauiAppBuilder builder)
	{
		return builder.UseDrawnBackend(ImpellerDrawnPlatform.Instance, ImpellerDrawnPlatform.Instance);
	}
}
