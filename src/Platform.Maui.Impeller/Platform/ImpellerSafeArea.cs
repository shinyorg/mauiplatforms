using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// .NET MAUI's SafeAreaEdges for the drawn backend. The host gives the scene the whole surface and the thickness of the
/// unsafe band along each edge (<see cref="IImpellerWindowHost.SafeAreaInsets"/>: status bar, notch, home indicator,
/// navigation bar, side rails); the layout, content view, page, border and scroll view handlers pad their content by
/// the part of their frame that lies in a band, per edge, as MAUI's own iOS MauiView and Android
/// SafeAreaExtensions do:
/// <list type="bullet">
/// <item>An edge whose region is <see cref="SafeAreaRegions.None"/> isn't padded (content runs under the bar);
/// Container, All and Default are padded; SoftInput alone pads only for the keyboard, which the hosts already keep
/// out of the scene, so it pads nothing here.</item>
/// <item>The padding is the overlap of the view's frame with the band (a view that doesn't reach the band gets none).</item>
/// <item>An edge an ancestor already padded isn't padded again, and nothing inside a scroll view pads (the scroll view
/// insets its content instead).</item>
/// </list>
/// The defaults come from MAUI itself (<see cref="SafeAreaElementExtensions.GetEffectiveSafeAreaEdges"/>): a
/// ContentPage, ContentView and Border default to None, a Layout to Container, a ScrollView to Default.
/// </summary>
public static class ImpellerSafeArea
{
	/// <summary>
	/// The regions <paramref name="view"/> asks for, per edge, the way MAUI's handlers read them; null when the view
	/// doesn't take part (controls: only pages, layouts, content views, borders and scroll views do).
	/// </summary>
	public static SafeAreaEdges? RegionsOf(IView view)
	{
		if (view is ISafeAreaElement element)
		{
			// The portable Controls build resolves an unset ContentPage to None; MAUI's iOS build first honours the
			// legacy ios:Page.UseSafeArea (ContentPage.GetSafeAreaRegionsForEdge), so the iOS host does too.
			if (OperatingSystem.IsIOS() && view is ContentPage page && !page.IsSet(ContentPage.SafeAreaEdgesProperty))
				return ((ISafeAreaView)page).IgnoreSafeArea ? SafeAreaEdges.None : SafeAreaEdges.Container;
			return element.GetEffectiveSafeAreaEdges();
		}
		// Pages without SafeAreaEdges (NavigationPage, TabbedPage, Shell, FlyoutPage): the legacy property.
		if (view is ISafeAreaView legacy)
			return legacy.IgnoreSafeArea ? SafeAreaEdges.None : SafeAreaEdges.Container;
		return null;
	}

	/// <summary>Whether a region keeps content out of the system bars (everything but None and SoftInput alone).</summary>
	public static bool AvoidsBars(SafeAreaRegions region)
	{
		if (region == SafeAreaRegions.None)
			return false;
		if (region == SafeAreaRegions.Default || region == SafeAreaRegions.All)
			return true;
		// Only the keyboard: the hosts already lay the scene out above it.
		return region != SafeAreaRegions.SoftInput;
	}

	/// <summary>
	/// How far <paramref name="rect"/> (window units) reaches into the unsafe band along each edge of a window
	/// <paramref name="window"/> big with <paramref name="insets"/> thick bands.
	/// </summary>
	public static Thickness Overlap(Rect rect, Size window, Thickness insets)
	{
		static double Clamp(double value, double max) => Math.Clamp(value, 0, Math.Max(0, max));
		return new Thickness(
			insets.Left > 0 ? Clamp(insets.Left - rect.Left, insets.Left) : 0,
			insets.Top > 0 ? Clamp(insets.Top - rect.Top, insets.Top) : 0,
			insets.Right > 0 ? Clamp(rect.Right - (window.Width - insets.Right), insets.Right) : 0,
			insets.Bottom > 0 ? Clamp(rect.Bottom - (window.Height - insets.Bottom), insets.Bottom) : 0);
	}

	/// <summary>Keeps the edges whose region avoids the bars.</summary>
	public static Thickness Select(Thickness overlap, SafeAreaEdges regions) => new(
		AvoidsBars(regions.Left) ? overlap.Left : 0,
		AvoidsBars(regions.Top) ? overlap.Top : 0,
		AvoidsBars(regions.Right) ? overlap.Right : 0,
		AvoidsBars(regions.Bottom) ? overlap.Bottom : 0);

	/// <summary>
	/// The window's unsafe bands as <paramref name="parent"/>'s children see them: zero inside a scroll view, and zero
	/// along each edge an ancestor already pads.
	/// </summary>
	internal static Thickness AvailableInsets(ImpellerView parent, ImpellerRoot root)
	{
		var insets = root.SafeAreaInsets;
		for (ImpellerView? v = parent; v is not null && v != root; v = v.Parent)
		{
			if (v is Controls.ImpellerScrollView)
				return default;
			var padded = v.SafeAreaPadding;
			if (padded != default)
			{
				insets = new Thickness(
					padded.Left > 0 ? 0 : insets.Left,
					padded.Top > 0 ? 0 : insets.Top,
					padded.Right > 0 ? 0 : insets.Right,
					padded.Bottom > 0 ? 0 : insets.Bottom);
			}
		}
		return insets;
	}

	/// <summary>Where <paramref name="rect"/> (in <paramref name="parent"/>'s coordinates) is in the window, by layout alone (no scrolling or render transforms).</summary>
	internal static Rect LayoutRectInRoot(ImpellerView parent, Rect rect, ImpellerRoot root)
	{
		var x = rect.X;
		var y = rect.Y;
		for (ImpellerView? v = parent; v is not null && v != root; v = v.Parent)
		{
			x += v.Frame.X;
			y += v.Frame.Y;
		}
		return new Rect(x, y, rect.Width, rect.Height);
	}

	/// <summary>
	/// How far a bar placed at <paramref name="rect"/> in <paramref name="parent"/> reaches into the unsafe bands, for
	/// chrome the backend draws (navigation and tab bars): the bar's background runs under the system bar and its
	/// content stays out of it, as UIKit's and Material's bars do.
	/// </summary>
	public static Thickness BarInsets(ImpellerView parent, Rect rect)
	{
		if (parent.Root is not { } root || root.SafeAreaInsets == default)
			return default;
		var insets = AvailableInsets(parent, root);
		return insets == default ? default : Overlap(LayoutRectInRoot(parent, rect, root), root.Frame.Size, insets);
	}

	/// <summary>
	/// The safe-area padding <paramref name="view"/> applies inside <paramref name="frame"/> (its frame in its node's
	/// parent), stored on <paramref name="node"/> so descendants don't pad the same edges again. When it changed, the
	/// scene lays out once more, so sizes measured with the old padding settle.
	/// </summary>
	internal static Thickness Update(IView view, ImpellerView node, Rect frame)
	{
		var padding = Compute(view, node, frame);
		if (padding != node.SafeAreaPadding)
		{
			node.SafeAreaPadding = padding;
			node.Root?.RequestSafeAreaLayout();
		}
		return padding;
	}

	static Thickness Compute(IView view, ImpellerView node, Rect frame)
	{
		if (node.Root is not { } root || root.SafeAreaInsets == default || node.Parent is not { } parent)
			return default;
		var insets = AvailableInsets(parent, root);
		if (insets == default)
			return default;
		var rect = LayoutRectInRoot(parent, frame, root);
		// MAUI's Android handlers add the margins to the view's rectangle before measuring the overlap, so a margin
		// and the inset add up; on iOS the safe area is UIKit's, measured from the view's own frame.
		if (OperatingSystem.IsAndroid())
		{
			var margin = view.Margin;
			rect = new Rect(rect.X - margin.Left, rect.Y - margin.Top, rect.Width + margin.HorizontalThickness, rect.Height + margin.VerticalThickness);
		}
		var overlap = Overlap(rect, root.Frame.Size, insets);
		if (overlap == default || RegionsOf(view) is not { } regions)
			return default;
		if (view is IScrollView scroll && !OperatingSystem.IsAndroid())
			regions = ScrollAxisRegions(regions, scroll.Orientation);
		return Select(overlap, regions);
	}

	/// <summary>
	/// A scroll view's Default edges along the axes it doesn't scroll, as None: on iOS MAUI leaves Default to UIKit's
	/// automatic content inset adjustment, which insets only the scrolling axis (a vertical scroll view gets the top
	/// and bottom bands, not the side rails). Edges set explicitly (Container, All...) keep their region; a scroll view
	/// that scrolls neither way keeps all four. Android pads the scroll view itself (MAUI's SafeAreaExtensions).
	/// </summary>
	internal static SafeAreaEdges ScrollAxisRegions(SafeAreaEdges regions, ScrollOrientation orientation)
	{
		var vertical = orientation is ScrollOrientation.Vertical or ScrollOrientation.Both or ScrollOrientation.Neither;
		var horizontal = orientation is ScrollOrientation.Horizontal or ScrollOrientation.Both or ScrollOrientation.Neither;
		static SafeAreaRegions Keep(SafeAreaRegions region, bool scrolls)
			=> scrolls || region != SafeAreaRegions.Default ? region : SafeAreaRegions.None;
		return new SafeAreaEdges(
			Keep(regions.Left, horizontal),
			Keep(regions.Top, vertical),
			Keep(regions.Right, horizontal),
			Keep(regions.Bottom, vertical));
	}

	/// <summary>Shrinks a size by a padding (not below zero; infinite stays infinite).</summary>
	internal static (double Width, double Height) Deflate(double width, double height, Thickness padding)
		=> (Math.Max(0, width - padding.HorizontalThickness), Math.Max(0, height - padding.VerticalThickness));

	/// <summary>A rectangle inside a frame of <paramref name="size"/> with <paramref name="padding"/> around it.</summary>
	internal static Rect Inner(Size size, Thickness padding)
		=> new(padding.Left, padding.Top, Math.Max(0, size.Width - padding.HorizontalThickness), Math.Max(0, size.Height - padding.VerticalThickness));
}
