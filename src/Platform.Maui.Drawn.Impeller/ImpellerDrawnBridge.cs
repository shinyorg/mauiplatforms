using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Handlers;

namespace Microsoft.Maui.Platform.Drawn.Impeller;

/// <summary>
/// The Impeller side of a <see cref="DrawnViewHandler{TView}"/>: the <see cref="ImpellerDrawnNode"/> it hosts, wired as the
/// backend's own handlers wire theirs (<see cref="ImpellerViewHandler.ConnectNode"/>), measured and arranged as
/// <see cref="ImpellerDrawnHandler"/> does.
/// </summary>
sealed class ImpellerDrawnHandlerBridge : IDrawnHandlerBridge, IImpellerDrawnOwner
{
	readonly IViewHandler _owner;
	readonly ImpellerDrawnNode _node;
	DrawnRenderer? _renderer;
	IDisposable? _connection;

	public ImpellerDrawnHandlerBridge(IViewHandler owner)
	{
		_owner = owner;
		_node = new ImpellerDrawnNode(this);
	}

	public object Node => _node;

	public void Connect(IView view, DrawnRenderer renderer)
	{
		_connection = ImpellerViewHandler.ConnectNode(view, _node);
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
		var (wc, hc) = ImpellerViewHandler.ConstrainToView(view, widthConstraint, heightConstraint);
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

	ImpellerView IImpellerDrawnOwner.ToContentNode(IView content)
		=> (ImpellerView)Microsoft.Maui.Platform.ElementExtensions.ToPlatform(content, _owner.MauiContext ?? throw new InvalidOperationException("MauiContext not set."));

	void IImpellerDrawnOwner.InvalidateDrawnMeasure() => (_owner.VirtualView as IView)?.InvalidateMeasure();
}
