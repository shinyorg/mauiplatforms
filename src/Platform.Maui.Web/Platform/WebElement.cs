using System.Runtime.InteropServices.JavaScript;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// The platform view for every web handler: a thin wrapper over a DOM element.
/// </summary>
public class WebElement
{
	public WebElement(string tag, string? className = null)
		: this(Dom.CreateElement(tag, className), new WebElementState(className))
	{
	}

	/// <summary>Wraps an element .NET didn't create: every call reaches it, since what it already has isn't known.</summary>
	public WebElement(JSObject element)
	{
		Js = element;
	}

	WebElement(JSObject element, WebElementState state)
	{
		Js = element;
		_state = state;
	}

	public static WebElement CreateSvg(string tag) => new(Dom.CreateSvgElement(tag), new WebElementState(null));

	// What .NET has set on an element it created, so calls that would change nothing are skipped (WebElementState).
	readonly WebElementState? _state;

	/// <summary>The underlying DOM element.</summary>
	public JSObject Js { get; }

	public void SetStyle(string name, string? value)
	{
		if (_state?.Style(name, value) != false)
			Dom.SetStyle(Js, name, value);
	}

	public void SetAttribute(string name, string? value)
	{
		if (_state?.Attribute(name, value) != false)
			Dom.SetAttribute(Js, name, value);
	}

	public string? GetAttribute(string name) => Dom.GetAttribute(Js, name);

	public void SetProperty(string name, string? value)
	{
		_state?.Property(name);
		Dom.SetPropString(Js, name, value);
	}

	public void SetProperty(string name, bool value)
	{
		_state?.Property(name);
		Dom.SetPropBool(Js, name, value);
	}

	public void SetProperty(string name, double value)
	{
		_state?.Property(name);
		Dom.SetPropNumber(Js, name, value);
	}

	public string? GetString(string name) => Dom.GetPropString(Js, name);

	public double GetNumber(string name) => Dom.GetPropNumber(Js, name);

	public bool GetBool(string name) => Dom.GetPropBool(Js, name);

	public void SetText(string? text) => Dom.SetText(Js, text);

	public void SetHtml(string? html) => Dom.SetHtml(Js, html);

	public void ToggleClass(string name, bool on)
	{
		if (_state?.Class(name, on) != false)
			Dom.ToggleClass(Js, name, on);
	}

	public void AddClass(string name) => ToggleClass(name, true);

	public void RemoveClass(string name) => ToggleClass(name, false);

	public void Append(WebElement child) => Dom.AppendChild(Js, child.Js);

	public void Insert(int index, WebElement child) => Dom.InsertChild(Js, child.Js, index);

	public void Remove(WebElement child) => Dom.RemoveChild(Js, child.Js);

	/// <summary>Puts <paramref name="child"/> at <paramref name="index"/> in place of the element there.</summary>
	public void Replace(int index, WebElement child) => Dom.ReplaceChildAt(Js, child.Js, index);

	public void Detach() => Dom.Detach(Js);

	public void Clear() => Dom.ClearChildren(Js);

	public void SetFrame(Rect frame) => SetFrame(frame.X, frame.Y, frame.Width, frame.Height);

	public void SetFrame(double x, double y, double width, double height)
	{
		if (_state?.Frame(x, y, width, height) != false)
			Dom.SetFrame(Js, x, y, width, height);
	}

	/// <summary>Measures the element's natural size. Infinite constraints are unbounded.</summary>
	public Size Measure(double widthConstraint, double heightConstraint)
	{
		var size = Dom.Measure(Js,
			double.IsFinite(widthConstraint) ? Math.Max(0, widthConstraint) : -1,
			double.IsFinite(heightConstraint) ? Math.Max(0, heightConstraint) : -1);
		return new Size(Math.Ceiling(size[0]), Math.Ceiling(size[1]));
	}

	public bool Focus() => Dom.Focus(Js);

	public void Blur() => Dom.Blur(Js);

	public bool HasFocus => Dom.HasFocus(Js);

	/// <summary>Whether the keyboard is with a text field anywhere on the page: an input that takes text, a textarea or a content-editable.</summary>
	public static bool TextInputHasFocus => Dom.TextInputHasFocus();

	/// <summary>Subscribes to a DOM event; dispose to unsubscribe.</summary>
	public IDisposable On(string type, Action callback, bool preventDefault = false)
		=> new Subscription(Dom.Listen(Js, type, Guard(type, callback), preventDefault));

	/// <summary>Subscribes to a DOM event without letting it bubble to ancestor views.</summary>
	public IDisposable OnStopped(string type, Action callback)
		=> new Subscription(Dom.ListenStopped(Js, type, Guard(type, callback)));

	/// <summary>Subscribes to an input event, receiving the element's value (or checked state).</summary>
	public IDisposable OnValue(string type, Action<string> callback)
		=> new Subscription(Dom.ListenValue(Js, type, Guard(type, callback)));

	public IDisposable OnKey(string type, Action<string> callback)
		=> new Subscription(Dom.ListenKey(Js, type, Guard(type, callback)));

	/// <summary>
	/// Key presses with their modifiers. Return true when the key was handled: the browser's own action
	/// for it (deleting text, moving the caret, moving focus on Tab) is then cancelled and the press goes
	/// no further. Keys an input method is composing never arrive here.
	/// </summary>
	public IDisposable OnKeyDown(Func<WebKeyEvent, bool> callback)
		=> new Subscription(Dom.ListenKeyDown(Js, (key, code, flags) =>
		{
			WebSynchronizationContext.Install();
			try { return callback(WebKeyEvent.FromFlags(key, code, flags)); }
			catch (Exception ex) { Report("keydown", ex); return false; }
		}));

	/// <summary>Pointer events report element-relative coordinates and packed flags (see <see cref="PointerFlags"/>).</summary>
	public IDisposable OnPointer(string type, Action<double, double, int> callback, bool capture = false)
		=> new Subscription(Dom.ListenPointer(Js, type, Guard(type, callback), capture));

	/// <summary>
	/// A tap (click) with element-relative coordinates and the click count. Return true when the tap
	/// was handled: ancestors' tap subscriptions then don't see it, as with nested native gestures.
	/// </summary>
	public IDisposable OnTap(Func<double, double, int, bool> callback)
		=> new Subscription(Dom.ListenTap(Js, (x, y, count) =>
		{
			WebSynchronizationContext.Install();
			try { return callback(x, y, count); }
			catch (Exception ex) { Report("click", ex); return true; }
		}));

	/// <summary>
	/// A pan that starts once the pointer moves <paramref name="slop"/> pixels; the callback gets the
	/// kind (1 started, 2 moved, 3 completed, 4 canceled) and the total translation.
	/// </summary>
	public IDisposable OnPan(double slop, Action<int, double, double> callback)
		=> new Subscription(Dom.ListenPan(Js, slop, Guard("pan", callback)));

	/// <summary>A press-to-release travel (dx, dy), without capturing the pointer.</summary>
	public IDisposable OnSwipe(Action<double, double> callback)
		=> new Subscription(Dom.ListenSwipe(Js, Guard("swipe", callback)));

	/// <summary>
	/// A SwipeView's drag of <paramref name="surface"/>, the layer inside this element holding its content.
	/// The callback gets the kind and two values (see listenSwipeView in maui-web.js); kind 0 asks
	/// whether a drag along an axis may start, and its return value answers.
	/// </summary>
	public IDisposable OnSwipeView(WebElement surface, Func<int, double, double, bool> callback)
		=> new Subscription(Dom.ListenSwipeView(Js, surface.Js, (kind, a, b) =>
		{
			WebSynchronizationContext.Install();
			try { return callback(kind, a, b); }
			catch (Exception ex) { Report("swipeview", ex); return false; }
		}));

	/// <summary>
	/// A pinch: two touches on the element, a trackpad pinch or Ctrl + wheel. The callback gets the kind (1 started,
	/// 2 changed, 3 ended, 4 canceled), the scale since the last report and the center as a fraction of the size.
	/// </summary>
	public IDisposable OnPinch(Action<int, double, double, double> callback)
		=> new Subscription(Dom.ListenPinch(Js, (kind, scale, origin) =>
		{
			WebSynchronizationContext.Install();
			// The center comes packed: round(x * 4096) * 8192 + round(y * 4096) (see listenPinch).
			var packed = (long)origin;
			try { callback(kind, scale, (packed / 8192) / 4096.0, (packed % 8192) / 4096.0); }
			catch (Exception ex) { Report("pinch", ex); }
		}));

	/// <summary>
	/// A pull-to-refresh drag: a downward drag that starts while the content under the press is at its top. The
	/// callback gets the kind (0 may it start, 1 moved by dy, 2 released, 3 canceled); its return value answers 0.
	/// </summary>
	public IDisposable OnPull(Func<int, double, bool> callback)
		=> new Subscription(Dom.ListenPull(Js, (kind, dy) =>
		{
			WebSynchronizationContext.Install();
			try { return callback(kind, dy); }
			catch (Exception ex) { Report("pull", ex); return false; }
		}));

	/// <summary>
	/// An in-page drag of this element with viewport coordinates: 1 starting (return false to cancel), 2 moved,
	/// 3 dropped, 4 canceled. A translucent copy of the element follows the pointer while it runs.
	/// </summary>
	public IDisposable OnDrag(double slop, Func<int, double, double, bool> callback)
		=> new Subscription(Dom.ListenDrag(Js, slop, (kind, x, y) =>
		{
			WebSynchronizationContext.Install();
			try { return callback(kind, x, y); }
			catch (Exception ex) { Report("drag", ex); return false; }
		}));

	/// <summary>
	/// Data dragged in from outside the page (files, text, links) over this element: 1 over, 2 left, 3 dropped, with
	/// viewport coordinates. Return true from 1 to accept the drop.
	/// </summary>
	public IDisposable OnExternalDrop(Func<int, double, double, bool> callback)
		=> new Subscription(Dom.ListenExternalDrop(Js, (kind, x, y) =>
		{
			WebSynchronizationContext.Install();
			try { return callback(kind, x, y); }
			catch (Exception ex) { Report("drop", ex); return false; }
		}));

	/// <summary>A context menu request (right-click, or a long press on touch screens), with its viewport position.</summary>
	public IDisposable OnContextMenu(Action<double, double> callback)
		=> new Subscription(Dom.ListenContextMenu(Js, Guard("contextmenu", callback)));

	public IDisposable OnScroll(Action<double, double> callback)
		=> new Subscription(Dom.ListenScroll(Js, Guard("scroll", callback)));

	/// <summary>Reports whether the element is in the viewport whenever that changes.</summary>
	public IDisposable OnVisibility(Action<bool> callback)
		=> new Subscription(Dom.ObserveVisibility(Js, Guard("visibility", callback)), observer: true);

	public IDisposable OnResize(Action<double, double> callback)
		=> new Subscription(Dom.ObserveResize(Js, Guard("resize", callback)), observer: true);

	// An exception thrown back into a DOM event loses its .NET stack and surfaces as a bare script
	// error, so event callbacks log the full exception here instead.
	static Action Guard(string type, Action callback) => () =>
	{
		WebSynchronizationContext.Install();
		try { callback(); }
		catch (Exception ex) { Report(type, ex); }
	};

	static Action<T> Guard<T>(string type, Action<T> callback) => a =>
	{
		WebSynchronizationContext.Install();
		try { callback(a); }
		catch (Exception ex) { Report(type, ex); }
	};

	static Action<T1, T2> Guard<T1, T2>(string type, Action<T1, T2> callback) => (a, b) =>
	{
		WebSynchronizationContext.Install();
		try { callback(a, b); }
		catch (Exception ex) { Report(type, ex); }
	};

	static Action<T1, T2, T3> Guard<T1, T2, T3>(string type, Action<T1, T2, T3> callback) => (a, b, c) =>
	{
		WebSynchronizationContext.Install();
		try { callback(a, b, c); }
		catch (Exception ex) { Report(type, ex); }
	};

	static void Report(string type, Exception ex) => Console.Error.WriteLine($"[maui-web] '{type}' event handler failed: {ex}");

	sealed class Subscription(int id, bool observer = false) : IDisposable
	{
		bool _disposed;

		public void Dispose()
		{
			if (_disposed)
				return;
			_disposed = true;
			if (observer)
				Dom.Unobserve(id);
			else
				Dom.Unlisten(id);
		}
	}
}

/// <summary>Decodes the flags passed to <see cref="WebElement.OnPointer"/>.</summary>
internal static class PointerFlags
{
	public static int Button(int flags) => flags & 0xF;

	public static bool IsTouch(int flags) => (flags & 16) != 0;

	public static int ClickCount(int flags) => flags >> 5;
}
