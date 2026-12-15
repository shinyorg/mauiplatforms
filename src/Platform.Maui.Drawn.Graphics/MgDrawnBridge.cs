using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Platform.MauiGraphics;
using Microsoft.Maui.Platform.MauiGraphics.Handlers;

namespace Microsoft.Maui.Platform.Drawn.Graphics;

/// <summary>
/// The Maui.Graphics side of a <see cref="DrawnViewHandler{TView}"/>: the <see cref="MgDrawnNode"/> it hosts, wired as the
/// backend's own handlers wire theirs (<see cref="MgViewHandler.ConnectNode"/>), measured and arranged as
/// <see cref="MgDrawnHandler"/> does.
/// </summary>
sealed class MgDrawnHandlerBridge : IDrawnHandlerBridge, IMgDrawnOwner
{
	readonly IViewHandler _owner;
	readonly MgDrawnNode _node;
	DrawnRenderer? _renderer;
	IDisposable? _connection;

	public MgDrawnHandlerBridge(IViewHandler owner)
	{
		_owner = owner;
		_node = new MgDrawnNode(this);
	}

	public object Node => _node;

	public void Connect(IView view, DrawnRenderer renderer)
	{
		_connection = MgViewHandler.ConnectNode(view, _node);
		_renderer = renderer;
		_node.Renderer = renderer;
		renderer.Attach(view, _node);
		_node.SyncState();
		_node.SyncContent();
	}

	public void Disconnect()
	{
		if (_renderer is { } renderer)
		{
			var content = renderer.Content;
			renderer.Detach();
			renderer.DetachContent();
			_node.Renderer = null;
			_node.SyncContent();
			content?.Handler?.DisconnectHandler();
		}
		_renderer = null;
		_connection?.Dispose();
		_connection = null;
	}

	public void InvalidateMeasure()
	{
	}

	public void PropertyChanged(string property)
	{
		_node.Invalidate();
		_renderer?.InvokePropertyChanged(property);
	}

	public Size GetDesiredSize(IView view, double widthConstraint, double heightConstraint)
	{
		var (wc, hc) = MgViewHandler.ConstrainToView(view, widthConstraint, heightConstraint);
		var natural = Size.Zero;
		try
		{
			natural = _renderer?.Measure(wc, hc) ?? Size.Zero;
		}
		catch (Exception ex)
		{
			DrawnDiagnostics.Report($"{view}.Measure", ex);
		}
		return new Size(
			LayoutManager.ResolveConstraints(widthConstraint, view.Width, natural.Width, view.MinimumWidth, view.MaximumWidth),
			LayoutManager.ResolveConstraints(heightConstraint, view.Height, natural.Height, view.MinimumHeight, view.MaximumHeight));
	}

	public void Arrange(Rect frame)
	{
		_node.Frame = frame;
		try
		{
			_renderer?.Arrange(new Rect(Point.Zero, frame.Size));
		}
		catch (Exception ex)
		{
			DrawnDiagnostics.Report($"{_owner.VirtualView}.Arrange", ex);
		}
	}

	MgView IMgDrawnOwner.ToContentNode(IView content)
		=> (MgView)Microsoft.Maui.Platform.ElementExtensions.ToPlatform(content, _owner.MauiContext ?? throw new InvalidOperationException("MauiContext not set."));

	void IMgDrawnOwner.InvalidateDrawnMeasure() => (_owner.VirtualView as IView)?.InvalidateMeasure();
}
