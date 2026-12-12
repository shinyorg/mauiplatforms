using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Impeller.Controls;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// Look settings of the drawn controls that .NET MAUI has no property for. Attached properties, set from XAML, a style
/// or code (<c>ImpellerViewProperties.SetShowFrame(picker, false)</c>); other MAUI backends ignore them.
/// </summary>
public static class ImpellerViewProperties
{
	/// <summary>
	/// False removes the drawn frame (background, outline and focus ring) of an Entry, Editor, SearchBar, Picker, DatePicker or
	/// TimePicker, for a field inside a container that draws its own outline (an outlined text input layout). Only a
	/// value the app sets is applied: a field whose frame a control library turned off keeps it off. To drop the frames
	/// of every field, theme them away instead (<see cref="ImpellerControlStyle.WithoutFieldFrames"/>).
	/// </summary>
	public static readonly BindableProperty ShowFrameProperty =
		BindableProperty.CreateAttached("ImpellerShowFrame", typeof(bool), typeof(ImpellerViewProperties), true);

	public static bool GetShowFrame(BindableObject view) => (bool)view.GetValue(ShowFrameProperty);
	public static void SetShowFrame(BindableObject view, bool value) => view.SetValue(ShowFrameProperty, value);

	/// <summary>Applies <see cref="ShowFrameProperty"/> to the field <paramref name="node"/> draws, when the app set it.</summary>
	internal static void ApplyShowFrame(BindableObject view, ImpellerView node)
	{
		if (!view.IsSet(ShowFrameProperty))
			return;
		var show = GetShowFrame(view);
		if (node is ImpellerTextBoxView textBox)
			textBox.ShowFrame = show;
		else if (node is ImpellerPickerFieldView picker)
			picker.ShowFrame = show;
	}

	/// <summary>
	/// False keeps a ScrollView, CollectionView or CarouselView from overscrolling (the rubber band past its edges and the
	/// bounce of a fling, <see cref="ImpellerOverscrollStyle"/>): its content stops at the edges. Only a value the app sets is
	/// applied; the theme's <see cref="ImpellerControlStyle.Overscroll"/> sets it for every scroll view.
	/// </summary>
	public static readonly BindableProperty BouncesProperty =
		BindableProperty.CreateAttached("ImpellerBounces", typeof(bool), typeof(ImpellerViewProperties), true);

	public static bool GetBounces(BindableObject view) => (bool)view.GetValue(BouncesProperty);
	public static void SetBounces(BindableObject view, bool value) => view.SetValue(BouncesProperty, value);

	/// <summary>Applies <see cref="BouncesProperty"/> to the scroll view <paramref name="node"/> is, when the app set it.</summary>
	internal static void ApplyBounces(BindableObject view, ImpellerView node)
	{
		if (view.IsSet(BouncesProperty) && node is ImpellerScrollView scroll)
			scroll.Bounces = GetBounces(view);
	}
}
