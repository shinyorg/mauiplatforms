using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Drawn;

namespace Shiny.Maui.Controls.Drawn;

/// <summary>
/// A control drawn with a tree of ordinary MAUI views (a ScrollView, a CollectionView, a layout) which every drawn
/// backend already draws: the tree is the renderer's content, a logical child of the control, so it inherits its
/// resources, styles and visibility. The port of the DOM web backend's <c>ProxyViewHandler</c> (Shiny.Maui.Controls.Web).
/// </summary>
/// <remarks>
/// The package's own handlers use RecyclerView, UICollectionView and ItemsRepeater, none of which a drawn backend has.
/// Composing the same behaviour from MAUI views keeps this side small and leaves virtualization (where the control
/// needs it) to the backend's CollectionView.
/// </remarks>
public abstract class ProxyRenderer<TView> : DrawnRenderer
	where TView : View
{
	View? _proxy;

	/// <summary>The control.</summary>
	protected new TView VirtualView => (TView)base.VirtualView;

	/// <summary>The MAUI view tree drawing the control. Exists from attach on.</summary>
	protected View Proxy => _proxy ?? throw new InvalidOperationException("The renderer is not attached.");

	protected bool IsConnected => _proxy is not null;

	Dictionary<string, Action>? _mapper;

	/// <summary>What each of the control's properties updates, as a handler's mapper.</summary>
	protected abstract Dictionary<string, Action> CreateMapper();

	protected abstract View CreateProxy(TView view);

	protected override void OnAttached()
	{
		_proxy = CreateProxy(VirtualView);
		SetContent(_proxy);
		_mapper = CreateMapper();
		// A handler's mapper runs every property once on connect.
		foreach (var update in _mapper.Values)
			update();
	}

	protected override void OnDetached()
	{
		SetContent(null);
		_proxy = null;
		_mapper = null;
	}

	public override void OnPropertyChanged(string propertyName)
	{
		if (_mapper is not null && _mapper.TryGetValue(propertyName, out var update))
			update();
	}
}
