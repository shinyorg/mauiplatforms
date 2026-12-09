using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;

namespace SampleImpeller.Pages;

/// <summary>
/// Demonstrates PushModalAsync as full-window pages (default) and as web dialogs,
/// custom sizing, content-sized dialogs, and the inline fallback.
/// </summary>
class ModalDemoPage : ContentPage
{
	private readonly Label _statusLabel;

	public ModalDemoPage()
	{
		Title = "Modal Pages";

		_statusLabel = new Label
		{
			Text = "Tap a button to push a modal page.",
			HorizontalOptions = LayoutOptions.Center,
			Margin = new Thickness(0, 0, 0, 20),
		};

		// --- Default (full-size dialog) ---
		var nativeModalBtn = new Button
		{
			Text = "Dialog Modal (Default)",
			AutomationId = "btnNativeModal",
			Margin = new Thickness(0, 4),
		};
		nativeModalBtn.Clicked += async (s, e) =>
		{
			var modal = CreateModalContent("Default Dialog",
				"A centered dialog with the default size.\n"
				+ "Click outside it to dismiss.");
			ImpellerPage.SetModalPresentationStyle(modal, ImpellerModalPresentationStyle.Dialog);
			await Navigation.PushModalAsync(modal);
			_statusLabel.Text = "Default dialog was dismissed.";
		};

		// --- Custom size (400×300) ---
		var customSizeBtn = new Button
		{
			Text = "Dialog Modal (400×300)",
			AutomationId = "btnCustomSize",
			Margin = new Thickness(0, 4),
		};
		customSizeBtn.Clicked += async (s, e) =>
		{
			var modal = CreateModalContent("Small Dialog",
				"Custom sized dialog (400×300).\nResizable with min constraints.");
			ImpellerPage.SetModalPresentationStyle(modal, ImpellerModalPresentationStyle.Dialog);
			ImpellerPage.SetModalWidth(modal, 400);
			ImpellerPage.SetModalHeight(modal, 300);
			ImpellerPage.SetModalMinWidth(modal, 300);
			ImpellerPage.SetModalMinHeight(modal, 200);
			await Navigation.PushModalAsync(modal);
			_statusLabel.Text = "Custom size dialog was dismissed.";
		};

		// --- Sizes to content ---
		var contentSizeBtn = new Button
		{
			Text = "Dialog Modal (Sizes to Content)",
			AutomationId = "btnContentSize",
			Margin = new Thickness(0, 4),
		};
		contentSizeBtn.Clicked += async (s, e) =>
		{
			var modal = CreateModalContent("Content-Sized",
				"This dialog measured its content\nand sized itself to fit.");
			ImpellerPage.SetModalPresentationStyle(modal, ImpellerModalPresentationStyle.Dialog);
			ImpellerPage.SetModalSizesToContent(modal, true);
			ImpellerPage.SetModalMinWidth(modal, 250);
			ImpellerPage.SetModalMinHeight(modal, 150);
			await Navigation.PushModalAsync(modal);
			_statusLabel.Text = "Content-sized dialog was dismissed.";
		};

		// --- Inline (legacy) ---
		var inlineModalBtn = new Button
		{
			Text = "Full-Window Modal",
			AutomationId = "btnInlineModal",
			Margin = new Thickness(0, 4),
		};
		inlineModalBtn.Clicked += async (s, e) =>
		{
			var modal = CreateModalContent("Full-Window Modal",
				"Full-window presentation style.\n"
				+ "Covers the current content, as on a phone.");
			await Navigation.PushModalAsync(modal);
			_statusLabel.Text = "Inline modal was dismissed.";
		};

		// --- Transparent (popup over the current page) ---
		var transparentModalBtn = new Button
		{
			Text = "Transparent Modal (Popup)",
			AutomationId = "btnTransparentModal",
			Margin = new Thickness(0, 4),
		};
		transparentModalBtn.Clicked += async (s, e) =>
		{
			await Navigation.PushModalAsync(CreatePopupPage());
			_statusLabel.Text = "Transparent modal was dismissed.";
		};

		// --- Stacked ---
		var stackedModalBtn = new Button
		{
			Text = "Push Two Stacked Modals",
			AutomationId = "btnStackedModal",
			Margin = new Thickness(0, 4),
		};
		stackedModalBtn.Clicked += async (s, e) =>
		{
			var first = CreateModalContent("First Modal",
				"This is the first modal dialog.\n"
				+ "Tap 'Push Another' to stack a second modal.");

			var pushAnotherBtn = new Button
			{
				Text = "Push Another Modal",
				AutomationId = "btnPushAnother",
				BackgroundColor = Colors.DarkSlateBlue,
				TextColor = Colors.White,
				Margin = new Thickness(0, 8),
			};
			pushAnotherBtn.Clicked += async (s2, e2) =>
			{
				var second = CreateModalContent("Second Modal",
					"Stacked modal dialog.\nDismiss to return to the first.");
				ImpellerPage.SetModalPresentationStyle(second, ImpellerModalPresentationStyle.Dialog);
				ImpellerPage.SetModalWidth(second, 400);
				ImpellerPage.SetModalHeight(second, 300);
				await Navigation.PushModalAsync(second);
			};

			if (first.Content is VerticalStackLayout vsl)
				vsl.Children.Insert(vsl.Children.Count - 1, pushAnotherBtn);

			await Navigation.PushModalAsync(first);
			_statusLabel.Text = "Stacked modals were dismissed.";
		};

		Content = new ScrollView
		{
			Content = new VerticalStackLayout
			{
				Padding = new Thickness(20),
				Spacing = 8,
				Children =
				{
					new Label
					{
						Text = "Modal Pages Demo",
						FontSize = 22,
						FontAttributes = FontAttributes.Bold,
						Margin = new Thickness(0, 0, 0, 8),
					},
					_statusLabel,

					new Label { Text = "Dialog Presentations", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Colors.CornflowerBlue },
					nativeModalBtn,
					customSizeBtn,
					contentSizeBtn,

					new Border { HeightRequest = 1, BackgroundColor = Colors.Gray, Opacity = 0.3, StrokeThickness = 0 },

					new Label { Text = "Other Styles", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Colors.CornflowerBlue },
					inlineModalBtn,
					transparentModalBtn,
					stackedModalBtn,

					new Border { HeightRequest = 1, BackgroundColor = Colors.Gray, Opacity = 0.3, StrokeThickness = 0 },

					new Label
					{
						Text = "• Dialog styles use ImpellerPage.SetModalPresentationStyle(page, Dialog)\n"
							+ "• Custom size sets explicit dialog dimensions\n"
							+ "• Content-sized measures the MAUI content\n"
							+ "• Full-window is the default PushModalAsync presentation\n"
							+ "• A full-window page with a transparent background shows the page below it",
						FontSize = 12,
						TextColor = Colors.Gray,
					},
				}
			}
		};
	}

	/// <summary>
	/// A full-window modal with a transparent background: a dimmed scrim and a card over the
	/// page that pushed it, the usual way MAUI apps build popups.
	/// </summary>
	private static ContentPage CreatePopupPage()
	{
		var dismissBtn = new Button
		{
			Text = "Dismiss",
			AutomationId = "btnDismissModal",
			BackgroundColor = Colors.Tomato,
			TextColor = Colors.White,
		};

		var card = new Border
		{
			Padding = new Thickness(24),
			StrokeThickness = 0,
			StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center,
			WidthRequest = 300,
			Content = new VerticalStackLayout
			{
				Spacing = 12,
				Children =
				{
					new Label { Text = "Popup", FontSize = 20, FontAttributes = FontAttributes.Bold, HorizontalOptions = LayoutOptions.Center },
					new Label
					{
						Text = "This page's background is transparent,\nso the page below shows through.",
						HorizontalTextAlignment = TextAlignment.Center,
					},
					dismissBtn,
				}
			}
		};
		Theme.Bind(card, VisualElement.BackgroundColorProperty, Theme.Paper);

		var page = new ContentPage
		{
			Title = "Popup",
			BackgroundColor = Colors.Transparent,
			Content = new Grid
			{
				Children =
				{
					new BoxView { Color = Colors.Black, Opacity = 0.4 },
					card,
				}
			}
		};

		dismissBtn.Clicked += async (s, e) => await page.Navigation.PopModalAsync();
		return page;
	}

	private static ContentPage CreateModalContent(string title, string description)
	{
		var dismissBtn = new Button
		{
			Text = "Dismiss",
			AutomationId = "btnDismissModal",
			BackgroundColor = Colors.Tomato,
			TextColor = Colors.White,
			Margin = new Thickness(0, 16),
		};

		var page = new ContentPage
		{
			Title = title,
			Content = new VerticalStackLayout
			{
				Padding = new Thickness(30),
				Spacing = 12,
				VerticalOptions = LayoutOptions.Center,
				Children =
				{
					new Label
					{
						Text = title,
						FontSize = 24,
						FontAttributes = FontAttributes.Bold,
						HorizontalOptions = LayoutOptions.Center,
					},
					new Label
					{
						Text = description,
						FontSize = 14,
						HorizontalOptions = LayoutOptions.Center,
						HorizontalTextAlignment = TextAlignment.Center,
					},
					dismissBtn,
				}
			}
		};

		Theme.Bind(page, VisualElement.BackgroundColorProperty, Theme.Paper);

		dismissBtn.Clicked += async (s, e) =>
		{
			await page.Navigation.PopModalAsync();
		};

		return page;
	}
}
