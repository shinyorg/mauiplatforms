using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics;
using Microsoft.Maui.Platform.MauiGraphics.Controls;

namespace Microsoft.Maui.Platform.Drawn.Graphics;

/// <summary>The Maui.Graphics backend's <see cref="IDrawnPlatform"/> and handler factory.</summary>
public sealed class MgDrawnPlatform : IDrawnPlatform, IDrawnHandlerFactory
{
	public static readonly MgDrawnPlatform Instance = new();

	EventHandler<DrawnPreviewKeyEventArgs>? _previewKey;
	bool _hooked;

	MgDrawnPlatform()
	{
	}

	public string Backend => "Maui.Graphics";

	public bool IsApple => MgPlatform.IsApple || OperatingSystem.IsMacOS() || OperatingSystem.IsIOS();

	public event EventHandler<DrawnPreviewKeyEventArgs>? PreviewKey
	{
		add
		{
			_previewKey += value;
			if (_hooked)
				return;
			_hooked = true;
			MgRoot.PreviewKeyDown += (sender, e) => Raise(sender, e, keyUp: false);
			MgRoot.PreviewKeyUp += (sender, e) => Raise(sender, e, keyUp: true);
		}
		remove => _previewKey -= value;
	}

	void Raise(object? sender, MgKeyEventArgs e, bool keyUp)
	{
		if (_previewKey is not { } handlers || sender is not MgRoot root)
			return;
		var key = MgDrawnConvert.Key(e);
		key.Handled = e.Handled;
		handlers(this, new DrawnPreviewKeyEventArgs(key, keyUp, root.VirtualWindow, root.IsTextInputFocused));
		e.Handled |= key.Handled;
	}

	public bool SetFieldFrame(object target, bool visible)
	{
		var field = target as MgTextBoxView ?? (target as IElementHandler)?.PlatformView as MgTextBoxView;
		if (field is null)
			return false;
		field.ShowFrame = visible;
		return true;
	}

	public bool SetScrollMouseDrag(object target, bool allow)
	{
		var scroll = target as MgScrollView ?? (target as IElementHandler)?.PlatformView as MgScrollView;
		if (scroll is null)
			return false;
		scroll.AllowsMouseDrag = allow;
		return true;
	}

	public IElementHandler CreateRendererHandler() => new MgDrawnHandler();

	public IElementHandler CreateDecoratorHandler() => new MgDrawnContentViewHandler();
}

public static class MgDrawnHostingExtensions
{
	/// <summary>
	/// Runs drawn controls (<see cref="DrawnView"/> subclasses, and the renderers and decorators registered with
	/// <c>AddDrawnRenderer</c> / <c>AddDrawnDecorator</c>) on the Maui.Graphics backend.
	/// </summary>
	public static MauiAppBuilder UseDrawnGraphics(this MauiAppBuilder builder)
	{
		return builder.UseDrawnBackend(MgDrawnPlatform.Instance, MgDrawnPlatform.Instance);
	}
}
