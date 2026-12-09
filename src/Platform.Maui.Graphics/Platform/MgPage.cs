using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>How a page pushed with PushModalAsync is presented.</summary>
public enum MgModalPresentationStyle
{
	/// <summary>The page covers the whole window (the default, as on phones).</summary>
	FullWindow,

	/// <summary>The page is a centered dialog over a dimmed backdrop.</summary>
	Dialog,
}

/// <summary>
/// Attached properties for Mg-backend page behavior, the same as the web backend's WebPage and the GTK backend's GtkPage.
/// </summary>
/// <example>
/// <code>
/// MgPage.SetModalPresentationStyle(page, MgModalPresentationStyle.Dialog);
/// MgPage.SetModalWidth(page, 480);
/// MgPage.SetModalHeight(page, 320);
/// await Navigation.PushModalAsync(page);
/// </code>
/// </example>
public static class MgPage
{
	public static readonly BindableProperty ModalPresentationStyleProperty =
		BindableProperty.CreateAttached("ModalPresentationStyle", typeof(MgModalPresentationStyle), typeof(MgPage), MgModalPresentationStyle.FullWindow);

	public static readonly BindableProperty ModalWidthProperty =
		BindableProperty.CreateAttached("ModalWidth", typeof(double), typeof(MgPage), -1d);

	public static readonly BindableProperty ModalHeightProperty =
		BindableProperty.CreateAttached("ModalHeight", typeof(double), typeof(MgPage), -1d);

	public static readonly BindableProperty ModalMinWidthProperty =
		BindableProperty.CreateAttached("ModalMinWidth", typeof(double), typeof(MgPage), -1d);

	public static readonly BindableProperty ModalMinHeightProperty =
		BindableProperty.CreateAttached("ModalMinHeight", typeof(double), typeof(MgPage), -1d);

	/// <summary>The dialog takes the size its content asks for (within the window and the minimums).</summary>
	public static readonly BindableProperty ModalSizesToContentProperty =
		BindableProperty.CreateAttached("ModalSizesToContent", typeof(bool), typeof(MgPage), false);

	/// <summary>Whether clicking the dialog backdrop pops the modal. Defaults to true.</summary>
	public static readonly BindableProperty ModalDismissOnBackdropProperty =
		BindableProperty.CreateAttached("ModalDismissOnBackdrop", typeof(bool), typeof(MgPage), true);

	public static MgModalPresentationStyle GetModalPresentationStyle(BindableObject obj) => (MgModalPresentationStyle)obj.GetValue(ModalPresentationStyleProperty);
	public static void SetModalPresentationStyle(BindableObject obj, MgModalPresentationStyle value) => obj.SetValue(ModalPresentationStyleProperty, value);
	public static double GetModalWidth(BindableObject obj) => (double)obj.GetValue(ModalWidthProperty);
	public static void SetModalWidth(BindableObject obj, double value) => obj.SetValue(ModalWidthProperty, value);
	public static double GetModalHeight(BindableObject obj) => (double)obj.GetValue(ModalHeightProperty);
	public static void SetModalHeight(BindableObject obj, double value) => obj.SetValue(ModalHeightProperty, value);
	public static double GetModalMinWidth(BindableObject obj) => (double)obj.GetValue(ModalMinWidthProperty);
	public static void SetModalMinWidth(BindableObject obj, double value) => obj.SetValue(ModalMinWidthProperty, value);
	public static double GetModalMinHeight(BindableObject obj) => (double)obj.GetValue(ModalMinHeightProperty);
	public static void SetModalMinHeight(BindableObject obj, double value) => obj.SetValue(ModalMinHeightProperty, value);
	public static bool GetModalSizesToContent(BindableObject obj) => (bool)obj.GetValue(ModalSizesToContentProperty);
	public static void SetModalSizesToContent(BindableObject obj, bool value) => obj.SetValue(ModalSizesToContentProperty, value);
	public static bool GetModalDismissOnBackdrop(BindableObject obj) => (bool)obj.GetValue(ModalDismissOnBackdropProperty);
	public static void SetModalDismissOnBackdrop(BindableObject obj, bool value) => obj.SetValue(ModalDismissOnBackdropProperty, value);
}
