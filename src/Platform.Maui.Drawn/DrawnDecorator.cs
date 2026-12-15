using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Drawn;

/// <summary>
/// Drawing added to a view the backend already draws: under its background (a backdrop effect), over its background
/// and under its content, or over its content. Register one for a content view type with
/// <see cref="DrawnHostingExtensions.AddDrawnDecorator{TView}"/>; the backend keeps drawing the view itself (background,
/// border, clip, content, safe area) and calls the decorator around it.
/// </summary>
/// <remarks>Written once, it draws through each backend's Microsoft.Maui.Graphics <see cref="ICanvas"/>.</remarks>
public abstract class DrawnDecorator
{
	IView? _view;
	IDrawnHost? _host;

	/// <summary>The view drawn. Set from <see cref="OnAttached"/> until <see cref="OnDetached"/> returns.</summary>
	public IView VirtualView => _view ?? throw new InvalidOperationException("The drawn control isn't attached to a view.");

	/// <summary>The node drawing the view. Set from <see cref="OnAttached"/> until <see cref="OnDetached"/> returns.</summary>
	public IDrawnHost Host => _host ?? throw new InvalidOperationException("The drawn control isn't attached to a backend.");

	public bool IsAttached => _host is not null;

	internal IDrawnHost? HostOrNull => _host;

	/// <summary>Called by a backend adapter when its handler connects.</summary>
	internal void Attach(IView view, IDrawnHost host)
	{
		_view = view;
		_host = host;
		OnAttached();
	}

	/// <summary>Called by a backend adapter when its handler disconnects.</summary>
	internal void Detach()
	{
		if (_host is null)
			return;
		try
		{
			OnDetached();
		}
		finally
		{
			_host = null;
			_view = null;
		}
	}

	/// <summary>The control is connected: read the view's properties and subscribe to its events here.</summary>
	protected virtual void OnAttached()
	{
	}

	/// <summary>The control is going away: unsubscribe here.</summary>
	protected virtual void OnDetached()
	{
	}

	/// <summary>
	/// A property of the view changed (every property MAUI reports to its handler, after the backend has applied its own
	/// mapping). The default repaints.
	/// </summary>
	public virtual void OnPropertyChanged(string propertyName) => Invalidate();

	/// <summary>
	/// True when <see cref="DrawBackdrop"/> reads what is drawn under the control (a blur): the backend then repaints the
	/// control whenever anything beneath it changes.
	/// </summary>
	public virtual bool ReadsBackdrop => false;

	/// <summary>Draws effects of what lies under the control, before its background. Only called while <see cref="ReadsBackdrop"/>.</summary>
	public virtual void DrawBackdrop(IDrawnBackdrop backdrop, RectF bounds)
	{
	}

	/// <summary>Draws over the view's background and under its content, in control coordinates.</summary>
	public virtual void Draw(ICanvas canvas, RectF bounds)
	{
	}

	/// <summary>Draws over the view's content.</summary>
	public virtual void DrawOverlay(ICanvas canvas, RectF bounds)
	{
	}

	/// <summary>
	/// How far past its bounds the drawing reaches (a glow, a shadow drawn by hand), in device-independent units, so
	/// partial repaints cover it.
	/// </summary>
	public virtual double PaintOverflow => 0;

	/// <summary>Repaints the control on the next frame. Does nothing while detached.</summary>
	public void Invalidate() => _host?.Invalidate();

	// The adapters' entry points: a control's exception is reported, not allowed to fail the frame.
	internal void InvokeDrawBackdrop(IDrawnBackdrop backdrop, RectF bounds)
	{
		try { DrawBackdrop(backdrop, bounds); }
		catch (Exception ex) { DrawnDiagnostics.Report($"{GetName()}.DrawBackdrop", ex); }
	}

	internal void InvokeDraw(ICanvas canvas, RectF bounds)
	{
		try { Draw(canvas, bounds); }
		catch (Exception ex) { DrawnDiagnostics.Report($"{GetName()}.Draw", ex); }
	}

	internal void InvokeDrawOverlay(ICanvas canvas, RectF bounds)
	{
		try { DrawOverlay(canvas, bounds); }
		catch (Exception ex) { DrawnDiagnostics.Report($"{GetName()}.DrawOverlay", ex); }
	}

	internal void InvokePropertyChanged(string propertyName)
	{
		try { OnPropertyChanged(propertyName); }
		catch (Exception ex) { DrawnDiagnostics.Report($"{GetName()}.OnPropertyChanged({propertyName})", ex); }
	}

	/// <summary>A name for diagnostics: the view's, as it has no reflection-free type name of its own.</summary>
	string GetName() => _view?.ToString() ?? "DrawnControl";
}

/// <summary>Where drawn controls report what they couldn't do, instead of failing the frame.</summary>
public static class DrawnDiagnostics
{
	/// <summary>Raised for an exception a drawn control threw while drawing or handling input; it is otherwise only traced.</summary>
	public static event EventHandler<(string Where, Exception Exception)>? Unhandled;

	internal static void Report(string where, Exception ex)
	{
		System.Diagnostics.Trace.WriteLine($"[Drawn] {where}: {ex}");
		Unhandled?.Invoke(null, (where, ex));
	}
}
