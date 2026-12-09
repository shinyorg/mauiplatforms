using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// A MAUI view shown in a window's overlay layer, above the content and modal pages, laid out to fill the window:
/// how a popup library (a full-window popup page that draws its own backdrop) shows itself on this backend.
/// </summary>
public sealed class ImpellerViewOverlay : ImpellerOverlay
{
	readonly IView _view;
	readonly ImpellerView _node;

	ImpellerViewOverlay(IView view, ImpellerView node, bool isModal)
	{
		_view = view;
		_node = node;
		IsModalOverlay = isModal;
		Add(node);
	}

	bool IsModalOverlay { get; }

	public override bool IsModal => IsModalOverlay;

	/// <summary>The press landed on the overlay's view outside <see cref="CardView"/> (its backdrop).</summary>
	public event EventHandler? BackdropTapped;

	/// <summary>The part of the view that isn't backdrop: a press outside it raises <see cref="BackdropTapped"/>.</summary>
	public IView? CardView { get; set; }

	/// <summary>Shows <paramref name="view"/> over everything in <paramref name="root"/>'s window.</summary>
	public static ImpellerViewOverlay Show(ImpellerRoot root, IView view, IMauiContext context, bool isModal = true)
	{
		var node = (ImpellerView)Microsoft.Maui.Platform.ElementExtensions.ToPlatform(view, context);
		var overlay = new ImpellerViewOverlay(view, node, isModal);
		node.PointerReleased += overlay.OnReleased;
		root.ShowOverlay(overlay);
		return overlay;
	}

	public void Close()
	{
		_node.PointerReleased -= OnReleased;
		Root?.HideOverlay(this);
	}

	void OnReleased(object? sender, ImpellerPointerEventArgs e)
	{
		if (CardView?.Handler?.PlatformView is ImpellerView card)
		{
			var local = e.GetPosition(card);
			if (local.X >= 0 && local.Y >= 0 && local.X <= card.Width && local.Y <= card.Height)
				return;
		}
		BackdropTapped?.Invoke(this, EventArgs.Empty);
	}

	public override void Layout(Size windowSize)
	{
		Frame = new Rect(0, 0, windowSize.Width, windowSize.Height);
		_view.Measure(windowSize.Width, windowSize.Height);
		_view.Arrange(new Rect(0, 0, windowSize.Width, windowSize.Height));
	}
}
