using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Skia.Controls;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// Look settings of the drawn controls that .NET MAUI has no property for. Attached properties, set from XAML, a style
/// or code (<c>SkiaViewProperties.SetShowFrame(picker, false)</c>); other MAUI backends ignore them.
/// </summary>
public static class SkiaViewProperties
{
	/// <summary>
	/// False removes the drawn frame (background, outline and focus ring) of an Entry, Editor, SearchBar, Picker, DatePicker or
	/// TimePicker, for a field inside a container that draws its own outline (an outlined text input layout). Only a
	/// value the app sets is applied: a field whose frame a control library turned off keeps it off.
	/// </summary>
	public static readonly BindableProperty ShowFrameProperty =
		BindableProperty.CreateAttached("SkiaShowFrame", typeof(bool), typeof(SkiaViewProperties), true);

	public static bool GetShowFrame(BindableObject view) => (bool)view.GetValue(ShowFrameProperty);
	public static void SetShowFrame(BindableObject view, bool value) => view.SetValue(ShowFrameProperty, value);

	/// <summary>Applies <see cref="ShowFrameProperty"/> to the field <paramref name="node"/> draws, when the app set it.</summary>
	internal static void ApplyShowFrame(BindableObject view, SkiaView node)
	{
		if (!view.IsSet(ShowFrameProperty))
			return;
		var show = GetShowFrame(view);
		if (node is SkiaTextBoxView textBox)
			textBox.ShowFrame = show;
		else if (node is SkiaPickerFieldView picker)
			picker.ShowFrame = show;
	}
}
