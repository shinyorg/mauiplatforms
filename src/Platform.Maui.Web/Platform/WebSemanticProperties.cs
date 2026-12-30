using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Web.Handlers;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// Keyboard Tab order for the web backend, as the drawn backends' semantic properties give it (.NET MAUI 11 has no
/// TabIndex of its own): HTML's <c>tabindex</c> on the view's focusable element.
/// </summary>
/// <remarks>
/// A positive TabIndex puts the view before the views without one, lowest first, as HTML orders them; 0 (the
/// default) keeps the page's order. IsTabStop=false leaves a focusable view out of the Tab order (it still takes
/// focus by click or from code).
/// </remarks>
/// <example>
/// <code>
/// WebSemanticProperties.SetTabIndex(firstName, 1);
/// WebSemanticProperties.SetTabIndex(lastName, 2);
/// WebSemanticProperties.SetIsTabStop(helpLink, false);
/// </code>
/// </example>
public static class WebSemanticProperties
{
	public static readonly BindableProperty TabIndexProperty =
		BindableProperty.CreateAttached("WebTabIndex", typeof(int), typeof(WebSemanticProperties), 0);

	public static readonly BindableProperty IsTabStopProperty =
		BindableProperty.CreateAttached("WebIsTabStop", typeof(bool), typeof(WebSemanticProperties), true);

	public static int GetTabIndex(BindableObject view) => (int)view.GetValue(TabIndexProperty);
	public static void SetTabIndex(BindableObject view, int value) => view.SetValue(TabIndexProperty, value);

	public static bool GetIsTabStop(BindableObject view) => (bool)view.GetValue(IsTabStopProperty);
	public static void SetIsTabStop(BindableObject view, bool value) => view.SetValue(IsTabStopProperty, value);

	sealed class Original(string? tabIndex)
	{
		public string? TabIndex { get; } = tabIndex;
	}

	// The tabindex a handler gave its element (custom controls set 0 themselves), put back when the properties go.
	static readonly ConditionalWeakTable<WebElement, Original> Originals = new();

	static bool NativelyFocusable(string? tag) => tag is "input" or "textarea" or "select" or "button" or "a" or "iframe";

	/// <summary>Mapped for both properties: sets the focusable element's tabindex.</summary>
	internal static void MapTabOrder(IViewHandler handler, IView view)
	{
		if (view is not BindableObject bindable)
			return;
		var element = (handler as IWebSemanticTarget)?.SemanticElement ?? (handler as IWebElementHandler)?.Element;
		if (element is null)
			return;
		var tabIndex = GetTabIndex(bindable);
		var isTabStop = GetIsTabStop(bindable);
		// Most views set neither: leave their element alone until one does.
		if (!Originals.TryGetValue(element, out var original))
		{
			if (tabIndex == 0 && isTabStop)
				return;
			original = Originals.GetValue(element, e => new Original(e.GetAttribute("tabindex")));
		}
		var focusable = original.TabIndex is not null || NativelyFocusable(element.GetString("tagName")?.ToLowerInvariant());
		var value = !isTabStop
			? focusable ? "-1" : original.TabIndex
			: tabIndex > 0 ? tabIndex.ToString(CultureInfo.InvariantCulture) : original.TabIndex;
		element.SetAttribute("tabindex", value);
	}
}
