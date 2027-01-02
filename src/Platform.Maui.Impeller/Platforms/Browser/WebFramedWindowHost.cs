using System.Runtime.Versioning;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Text;
using Microsoft.Maui.Platform.Impeller.Web.Interop;

namespace Microsoft.Maui.Platform.Impeller.Web;

/// <summary>
/// A window opened after the first (Application.OpenWindow): it floats inside the page in a frame with a title bar
/// (drag to move, × to close), drawn into the page's canvas over the page window.
/// </summary>
[SupportedOSPlatform("browser")]
public sealed class WebFramedWindowHost : IImpellerWindowHost, IImpellerPositionedWindowHost
{
	public const double TitleHeight = 34;
	readonly WebImpellerWindowHost _page;
	readonly IWindow _window;
	string? _title;
	Point? _dragFrom;
	Rect _frameAtDrag;
	bool _closeHover;

	internal WebFramedWindowHost(WebImpellerWindowHost page, IWindow window, Rect frame)
	{
		_page = page;
		_window = window;
		Frame = frame;
		_title = (window as ITitledElement)?.Title;
	}

	/// <summary>The frame in page units, title bar included.</summary>
	public Rect Frame { get; private set; }

	public ImpellerRoot? Root { get; private set; }

	Rect Content => new(Frame.X, Frame.Y + TitleHeight, Frame.Width, Frame.Height - TitleHeight);

	/// <summary>A point in page units as this window's own coordinates (its content's, under the title bar).</summary>
	internal Point ToWindow(Point page) => new(page.X - Content.X, page.Y - Content.Y);

	Rect CloseButton => new(Frame.Right - TitleHeight, Frame.Y, TitleHeight, TitleHeight);

	public void Attach(ImpellerRoot root)
	{
		Root = root;
		root.FrameRendered += (_, _) => _page.InvalidateSemantics();
	}

	public Rect WindowFrame => Content;

	public void SetWindowFrame(Rect frame)
	{
		Frame = new Rect(frame.X, Math.Max(0, frame.Y - TitleHeight), frame.Width, frame.Height + TitleHeight);
		Root?.OnHostResized();
		_page.RequestFrame();
	}

	public Size Size => Content.Size;

	public double Scale => _page.Scale;

	public void RequestFrame() => _page.RequestFrame();

	public void SetCursor(ImpellerCursor cursor) => _page.SetCursor(cursor);

	public void SetTitle(string? title)
	{
		_title = title;
		_page.RequestFrame();
	}

	public void UpdateTextInput(ImpellerTextInputState? state)
		=> _page.UpdateTextInput(state is null ? null : state with { CaretBounds = state.CaretBounds.Offset(Content.X, Content.Y) });

	public IImpellerClipboard Clipboard => _page.Clipboard;

	public void Close()
	{
		_page.RemoveFramedWindow(this);
		_page.InvalidateSemantics();
		_page.UpdateTextInput(null);
	}

	internal void Draw(ImpellerCanvas canvas, double scale, bool active)
	{
		if (Root is not { } root)
			return;
		var theme = ImpellerTheme.Current;
		var s = (float)scale;
		var save = canvas.Save();
		canvas.Scale(s);
		var shape = ImpellerPaints.RoundRect(Frame, 10);
		var shadow = new RenderPaint { IsAntialias = true, ImageFilter = RenderImageFilter.CreateDropShadowOnly(0, 8, 18, 18, new RenderColor(0, 0, 0, active ? (byte)0x60 : (byte)0x38)) };
		canvas.DrawRoundRect(shape, shadow);
		canvas.ClipRoundRect(shape, antialias: true);
		var bar = new RenderPaint { Color = active ? theme.SurfaceVariant : theme.Surface };
		canvas.DrawRect(new RenderRect((float)Frame.X, (float)Frame.Y, (float)Frame.Right, (float)(Frame.Y + TitleHeight)), bar);
		var title = new TextLayout(_title ?? "", new TextStyle { FontSize = 13, FontWeight = 600, Color = theme.OnSurface }, new TextLayoutOptions { LineBreakMode = LineBreakMode.TailTruncation, MaxWidth = (float)(Frame.Width - TitleHeight - 24) });
		title.Draw(canvas, (float)Frame.X + 12, (float)(Frame.Y + (TitleHeight - title.Size.Height) / 2), (float)(Frame.Width - TitleHeight - 24));
		var close = CloseButton;
		var glyph = new RenderPaint { IsAntialias = true, Style = RenderPaintStyle.Stroke, StrokeWidth = 1.6f, StrokeCap = RenderStrokeCap.Round, Color = _closeHover ? theme.Error : theme.OnSurfaceMuted };
		var c = new RenderPoint((float)close.Center.X, (float)close.Center.Y);
		canvas.DrawLine(c.X - 5, c.Y - 5, c.X + 5, c.Y + 5, glyph);
		canvas.DrawLine(c.X + 5, c.Y - 5, c.X - 5, c.Y + 5, glyph);
		canvas.RestoreToCount(save);

		// The window's own scene, in device pixels under its title bar.
		var content = Content;
		var contentSave = canvas.Save();
		canvas.ClipRoundRect(new RenderRoundRect(new RenderRect((float)content.X * s, (float)content.Y * s, (float)content.Right * s, (float)content.Bottom * s), 0, 0), antialias: true);
		canvas.Translate((float)content.X * s, (float)content.Y * s);
		root.RenderInto(canvas);
		canvas.RestoreToCount(contentSave);
	}

	internal bool OnPointer(int kind, long id, Point position, ImpellerPointerDevice device, ImpellerPointerButtons buttons, ImpellerKeyModifiers mods)
	{
		if (Root is not { } root)
			return false;
		var inTitle = position.Y < Frame.Y + TitleHeight;
		if (kind == 0 && inTitle)
		{
			if (CloseButton.Contains(position))
				ImpellerMauiApplication.Current.Application.CloseWindow(_window);
			else
			{
				_dragFrom = position;
				_frameAtDrag = Frame;
			}
			return true;
		}
		if (_dragFrom is { } from)
		{
			if (kind == 1)
			{
				Frame = new Rect(_frameAtDrag.X + position.X - from.X, Math.Max(0, _frameAtDrag.Y + position.Y - from.Y), Frame.Width, Frame.Height);
				_page.RequestFrame();
			}
			if (kind is 2 or 3)
			{
				_dragFrom = null;
				// Report the move to MAUI (Window.X/Y).
				Root?.OnHostResized();
			}
			return true;
		}
		var hover = CloseButton.Contains(position);
		if (hover != _closeHover)
		{
			_closeHover = hover;
			_page.RequestFrame();
		}
		if (inTitle && kind == 1)
			return false;
		return WebImpellerWindowHost.Dispatch(root, kind, id, ToWindow(position), device, buttons, mods);
	}

	internal bool OnWheel(Point position, Vector2 delta, ImpellerKeyModifiers modifiers, bool precise)
		=> Root?.OnPointerWheel(ToWindow(position), delta, modifiers, precise) ?? false;
}
