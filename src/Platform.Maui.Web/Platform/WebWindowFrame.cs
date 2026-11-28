using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// The frame around a window opened with <c>Application.OpenWindow</c>: a floating panel inside the page, with a title
/// bar to drag it by, a close button, and a resize handle. The page's first window fills the viewport; each further
/// window is one of these, stacked above it. The frame follows the window's X, Y, Width, Height and its minimum and
/// maximum sizes, and reports moves and resizes back through <see cref="IWindow.FrameChanged"/>.
/// </summary>
internal sealed class WebWindowFrame : IDisposable
{
	const double TitleBarHeight = 36;
	const double DefaultWidth = 480;
	const double DefaultHeight = 360;
	const double CascadeStep = 32;

	static int s_nextZ = 100;
	static int s_opened;

	readonly WebElement _title;
	readonly List<IDisposable> _subscriptions = new();
	Rect _frame;

	public WebWindowFrame(WebElement host, IWindow window, Action onClose, Action onActivate)
	{
		Window = window;
		Element = new WebElement("div", "maui-window-frame");
		Element.SetAttribute("role", "dialog");

		var bar = new WebElement("div", "maui-window-frame-bar");
		_title = new WebElement("div", "maui-window-frame-title");
		var close = new WebElement("button", "maui-window-frame-close");
		close.SetAttribute("type", "button");
		close.SetAttribute("aria-label", "Close window");
		close.SetText("✕");
		bar.Append(_title);
		bar.Append(close);
		Body = new WebElement("div", "maui-window-frame-body");
		Element.Append(bar);
		Element.Append(Body);
		host.Append(Element);

		_subscriptions.Add(close.OnStopped("click", onClose));
		_subscriptions.Add(Element.OnPointer("pointerdown", (_, _, _) => { BringToFront(); onActivate(); }));
		var start = Point.Zero;
		_subscriptions.Add(bar.OnPan(3, (kind, dx, dy) =>
		{
			if (kind == 1)
				start = _frame.Location;
			else if (kind == 2)
				MoveTo(start.X + dx, start.Y + dy);
			else if (kind == 3)
				Report();
		}));
		_subscriptions.Add(Element.OnResize((width, height) =>
		{
			// The CSS resize handle changed the frame's size.
			if (Math.Abs(width - _frame.Width) > 0.5 || Math.Abs(height - _frame.Height) > 0.5)
			{
				_frame = new Rect(_frame.X, _frame.Y, width, height);
				Report();
			}
		}));

		// New windows cascade from the top left, as desktop windowing does.
		var offset = (s_opened++ % 8) * CascadeStep;
		_frame = new Rect(48 + offset, 48 + offset, DefaultWidth, DefaultHeight);
		UpdateTitle();
		UpdateFrame();
		BringToFront();
	}

	public IWindow Window { get; }

	public WebElement Element { get; }

	/// <summary>Hosts the window's content.</summary>
	public WebElement Body { get; }

	/// <summary>The window's position in the page, for <see cref="IWindow.FrameChanged"/>.</summary>
	public Point Position => _frame.Location;

	public void UpdateTitle()
	{
		var title = string.IsNullOrEmpty(Window.Title) ? " " : Window.Title;
		_title.SetText(title);
		Element.SetAttribute("aria-label", Window.Title);
	}

	/// <summary>Applies the window's requested position, size and size limits.</summary>
	public void UpdateFrame()
	{
		var width = Valid(Window.Width) ?? _frame.Width;
		var height = Valid(Window.Height) ?? _frame.Height;
		var minWidth = Valid(Window.MinimumWidth) ?? 0;
		var minHeight = Valid(Window.MinimumHeight) ?? 0;
		var maxWidth = Valid(Window.MaximumWidth) ?? double.PositiveInfinity;
		var maxHeight = Valid(Window.MaximumHeight) ?? double.PositiveInfinity;

		_frame = new Rect(
			Valid(Window.X) ?? _frame.X,
			Valid(Window.Y) ?? _frame.Y,
			Math.Clamp(width, minWidth, Math.Max(minWidth, maxWidth)),
			Math.Clamp(height, minHeight, Math.Max(minHeight, maxHeight)));

		Element.SetStyle("min-width", minWidth > 0 ? $"{minWidth}px" : null);
		Element.SetStyle("min-height", minHeight > 0 ? $"{minHeight + TitleBarHeight}px" : null);
		Element.SetStyle("max-width", double.IsFinite(maxWidth) ? $"{maxWidth}px" : null);
		Element.SetStyle("max-height", double.IsFinite(maxHeight) ? $"{maxHeight + TitleBarHeight}px" : null);
		Element.SetStyle("width", $"{_frame.Width}px");
		Element.SetStyle("height", $"{_frame.Height}px");
		MoveTo(_frame.X, _frame.Y);
	}

	public void BringToFront() => Element.SetStyle("z-index", (++s_nextZ).ToString(System.Globalization.CultureInfo.InvariantCulture));

	public void Dispose()
	{
		foreach (var subscription in _subscriptions)
			subscription.Dispose();
		_subscriptions.Clear();
		Element.Detach();
	}

	void MoveTo(double x, double y)
	{
		// Keep the title bar reachable.
		x = Math.Max(-_frame.Width + 80, x);
		y = Math.Max(0, y);
		_frame = new Rect(x, y, _frame.Width, _frame.Height);
		Element.SetStyle("transform", $"translate({x.ToString(System.Globalization.CultureInfo.InvariantCulture)}px, {y.ToString(System.Globalization.CultureInfo.InvariantCulture)}px)");
	}

	/// <summary>Tells the window where its frame is and how big it is.</summary>
	public void Report() => Window.FrameChanged(_frame);

	static double? Valid(double value) => double.IsFinite(value) && value >= 0 ? value : null;
}
