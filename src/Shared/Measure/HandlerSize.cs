// Compiled into each backend (Platform.Maui.Skia, .Impeller, .Graphics, .Web) as an internal type.
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Primitives;

namespace Microsoft.Maui.Platform.Measure;

/// <summary>A handler's desired size along one axis.</summary>
static class HandlerSize
{
	/// <summary>
	/// The explicit size if set, else the measured one, held to the maximum and the minimum and cut to the constraint
	/// (LayoutManager.ResolveConstraints), except that the minimum wins over the constraint: .NET MAUI's own handlers
	/// (ViewHandlerExtensions.GetDesiredSizeFromHandler) never report less than MinimumWidthRequest/MinimumHeightRequest.
	/// MAUI's Grid relies on it: a Star row sized from a cell's previous desired size (a ScrollView spanning it beside an
	/// Auto column, as in a tab strip) reaches the minimum on the next pass instead of keeping the cut size for good.
	/// </summary>
	public static double Resolve(double constraint, double explicitLength, double measured, double minimum, double maximum)
		=> Math.Max(LayoutManager.ResolveConstraints(constraint, explicitLength, measured, minimum, maximum), Dimension.ResolveMinimum(minimum));
}
