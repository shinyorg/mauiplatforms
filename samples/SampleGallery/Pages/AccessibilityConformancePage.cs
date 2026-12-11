#if DRAWN
using Microsoft.Maui;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace SampleGallery.Pages;

/// <summary>
/// The accessibility conformance fixture: one specimen per row of the accessibility plan's matrix, each with a fixed
/// AutomationId (<c>conf-*</c>), nothing animated and nothing that depends on the host, so the core's tree
/// (<see cref="BackendAccessibility.DumpTree"/>) matches tests/a11y/conformance.expected.json on every head and each host
/// test can compare its platform tree with it. Plain MAUI Controls plus the backend's BackendSemanticProperties; it only
/// uses .NET MAUI and the drawn backend (through the Backend* aliases in each sample's Backend.cs).
/// </summary>
public class AccessibilityConformancePage : ContentPage
{
	public const string PageTitle = "Accessibility conformance";

	readonly Label _status;
	int _updates;

	public AccessibilityConformancePage()
	{
		Title = PageTitle;
		AutomationId = "conf-page";
		var stack = new VerticalStackLayout { Padding = 16, Spacing = 12 };

		// ── Headings ────────────────────────────────────────────────────────
		stack.Add(Heading("Accessibility conformance", SemanticHeadingLevel.Level1, "conf-h1"));
		stack.Add(Heading("Controls", SemanticHeadingLevel.Level2, "conf-h2"));
		stack.Add(Heading("Buttons", SemanticHeadingLevel.Level3, "conf-h3"));

		// ── Roles, names and hints ──────────────────────────────────────────
		var button = new Button { Text = "Save", AutomationId = "conf-button" };
		SemanticProperties.SetHint(button, "Saves the form");
		var disabled = new Button { Text = "Disabled", IsEnabled = false, AutomationId = "conf-disabled" };
		var described = new ImageButton { WidthRequest = 44, HeightRequest = 44, AutomationId = "conf-imagebutton" };
		SemanticProperties.SetDescription(described, "Settings");
		var unlabeled = new ImageButton { WidthRequest = 44, HeightRequest = 44, AutomationId = "conf-imagebutton-unlabeled" };
		var menuButton = new Button { Text = "More", AutomationId = "conf-context" };
		var menu = new MenuFlyout();
		menu.Add(new MenuFlyoutItem { Text = "Copy" });
		menu.Add(new MenuFlyoutItem { Text = "Share" });
		FlyoutBase.SetContextFlyout(menuButton, menu);
		stack.Add(Row(button, disabled, described, unlabeled, menuButton));

		var check = new CheckBox { IsChecked = true, AutomationId = "conf-checkbox" };
		SemanticProperties.SetDescription(check, "Accept terms");
		var toggle = new Switch { AutomationId = "conf-switch" };
		SemanticProperties.SetDescription(toggle, "Wi-Fi");
		stack.Add(Row(check, toggle));

		var radios = new HorizontalStackLayout { Spacing = 8, AutomationId = "conf-radios" };
		RadioButtonGroup.SetGroupName(radios, "size");
		radios.Add(new RadioButton { Content = "Small", AutomationId = "conf-radio-small" });
		radios.Add(new RadioButton { Content = "Medium", IsChecked = true, AutomationId = "conf-radio-medium" });
		radios.Add(new RadioButton { Content = "Large", AutomationId = "conf-radio-large" });
		stack.Add(radios);

		stack.Add(Heading("Values", SemanticHeadingLevel.Level2, "conf-values"));
		var slider = new Slider { Minimum = 1, Maximum = 6, Value = 3.5, AutomationId = "conf-slider" };
		SemanticProperties.SetDescription(slider, "Rating");
		var stepper = new Stepper { Minimum = 0, Maximum = 50, Increment = 5, Value = 10, AutomationId = "conf-stepper" };
		SemanticProperties.SetDescription(stepper, "Quantity");
		var progress = new ProgressBar { Progress = 0.4, AutomationId = "conf-progress" };
		SemanticProperties.SetDescription(progress, "Upload");
		var busy = new ActivityIndicator { IsRunning = true, AutomationId = "conf-busy" };
		stack.Add(slider);
		stack.Add(stepper);
		stack.Add(progress);
		stack.Add(busy);

		var picker = new Picker { Title = "Plan", ItemsSource = new[] { "Free", "Pro", "Team" }, SelectedIndex = 1, AutomationId = "conf-picker" };
		var date = new DatePicker { Date = new DateTime(2026, 3, 14), Format = "yyyy-MM-dd", AutomationId = "conf-date" };
		SemanticProperties.SetDescription(date, "Start date");
		var time = new TimePicker { Time = new TimeSpan(9, 30, 0), Format = "HH:mm", AutomationId = "conf-time" };
		SemanticProperties.SetDescription(time, "Start time");
		stack.Add(picker);
		stack.Add(date);
		stack.Add(time);

		// ── Text ────────────────────────────────────────────────────────────
		stack.Add(Heading("Text", SemanticHeadingLevel.Level2, "conf-text"));
		stack.Add(new Entry { Placeholder = "Search the docs", AutomationId = "conf-entry-placeholder" });
		var named = new Entry { Text = "Hello brave new world", AutomationId = "conf-entry" };
		SemanticProperties.SetDescription(named, "Greeting");
		SemanticProperties.SetHint(named, "Say hello");
		stack.Add(named);
		var password = new Entry { Text = "secret", IsPassword = true, AutomationId = "conf-password" };
		SemanticProperties.SetDescription(password, "Password");
		stack.Add(password);
		var required = new Entry { Placeholder = "name@example.com", AutomationId = "conf-required" };
		SemanticProperties.SetDescription(required, "Work email");
		BackendSemanticProperties.SetIsRequired(required, true);
		BackendSemanticProperties.SetErrorText(required, "Enter an email address");
		stack.Add(required);
		var readOnly = new Entry { Text = "Read only value", IsReadOnly = true, AutomationId = "conf-readonly" };
		SemanticProperties.SetDescription(readOnly, "Account id");
		stack.Add(readOnly);
		var editor = new Editor
		{
			Text = "First line of notes.\nשורה שנייה בעברית.\nFamily 👨‍👩‍👧 emoji.",
			HeightRequest = 96,
			AutomationId = "conf-editor",
		};
		SemanticProperties.SetDescription(editor, "Notes");
		stack.Add(editor);
		var caption = new Label { Text = "Email address", AutomationId = "conf-email-caption" };
#pragma warning disable CS0618 // AutomationProperties.LabeledBy, Name and HelpText are obsolete but still honored.
		var email = new Entry { Placeholder = "you@example.com", AutomationId = "conf-email" };
		AutomationProperties.SetLabeledBy(email, caption);
		stack.Add(caption);
		stack.Add(email);
		var legacy = new Button { Text = "↻", AutomationId = "conf-legacy" };
		AutomationProperties.SetName(legacy, "Refresh");
		AutomationProperties.SetHelpText(legacy, "Reloads the list");
#pragma warning restore CS0618
		stack.Add(legacy);
		stack.Add(new Label
		{
			Text = "A long label that wraps over several lines so a screen reader can read it by line and by word, and a bridge can map each line to its bounds.",
			AutomationId = "conf-long-label",
		});

		// ── Images ──────────────────────────────────────────────────────────
		var image = new Image { HeightRequest = 32, WidthRequest = 32, HorizontalOptions = LayoutOptions.Start, AutomationId = "conf-image" };
		SemanticProperties.SetDescription(image, "Company logo");
		var decorative = new Image { HeightRequest = 32, WidthRequest = 32, HorizontalOptions = LayoutOptions.Start, AutomationId = "conf-image-decorative" };
		stack.Add(Row(image, decorative));

		// ── Hidden and excluded ─────────────────────────────────────────────
		var hidden = new Label { Text = "Not in the tree", AutomationId = "conf-hidden" };
		AutomationProperties.SetIsInAccessibleTree(hidden, false);
		var excluded = new VerticalStackLayout { AutomationId = "conf-excluded", Children = { new Label { Text = "Excluded with children" }, new Button { Text = "Excluded button" } } };
		AutomationProperties.SetExcludedWithChildren(excluded, true);
		stack.Add(hidden);
		stack.Add(excluded);

		// ── Grouping, tap-only views, custom actions ────────────────────────
		stack.Add(Heading("Groups and actions", SemanticHeadingLevel.Level2, "conf-groups"));
		var group = new Border
		{
			Padding = 8,
			AutomationId = "conf-group",
			Content = new VerticalStackLayout { Children = { new Label { Text = "Pro plan" }, new Label { Text = "Everything in Free, plus sync" } } },
		};
		SemanticProperties.SetDescription(group, "Pro plan card");
		stack.Add(group);

		var tapCard = new Border
		{
			Padding = 8,
			AutomationId = "conf-tap-card",
			Content = new VerticalStackLayout { Children = { new Label { Text = "Order #1042" }, new Label { Text = "Shipped today" } } },
		};
		var tapped = 0;
		tapCard.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => _status!.Text = $"Card tapped {++tapped}") });
		stack.Add(tapCard);

		var tapGroup = new Border
		{
			Padding = 8,
			AutomationId = "conf-tap-group",
			Content = new VerticalStackLayout { Children = { new Label { Text = "Invoice" }, new Button { Text = "Pay", AutomationId = "conf-tap-group-pay" } } },
		};
		tapGroup.GestureRecognizers.Add(new TapGestureRecognizer());
		stack.Add(tapGroup);

		var swipe = new SwipeView
		{
			AutomationId = "conf-swipe",
			HeightRequest = 44,
			RightItems = new SwipeItems { new SwipeItem { Text = "Archive" }, new SwipeItem { Text = "Delete" } },
			Content = new Label { Text = "Message from Ada", VerticalTextAlignment = TextAlignment.Center },
		};
		stack.Add(swipe);

		var details = new Label { Text = "Ships in 2 days.", IsVisible = false, AutomationId = "conf-details" };
		var expander = new Button { Text = "Shipping details", AutomationId = "conf-expander" };
		BackendSemanticProperties.SetIsExpanded(expander, false);
		expander.Clicked += (_, _) =>
		{
			details.IsVisible = !details.IsVisible;
			BackendSemanticProperties.SetIsExpanded(expander, details.IsVisible);
		};
		stack.Add(expander);
		stack.Add(details);

		// ── Lists ───────────────────────────────────────────────────────────
		stack.Add(Heading("Lists", SemanticHeadingLevel.Level2, "conf-lists"));
		var list = new CollectionView
		{
			AutomationId = "conf-list",
			HeightRequest = 200,
			SelectionMode = SelectionMode.Single,
			ItemsSource = Enumerable.Range(1, 200).Select(i => $"Item {i}").ToList(),
			ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label { HeightRequest = 40, Padding = new Thickness(12, 0), VerticalTextAlignment = TextAlignment.Center };
				label.SetBinding(Label.TextProperty, static (string s) => s);
				return label;
			}),
		};
		SemanticProperties.SetDescription(list, "Inbox");
		stack.Add(list);
		var grid = new CollectionView
		{
			AutomationId = "conf-grid",
			HeightRequest = 180,
			ItemsLayout = new GridItemsLayout(3, ItemsLayoutOrientation.Vertical),
			ItemsSource = Enumerable.Range(1, 12).Select(i => $"Photo {i}").ToList(),
			ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label { HeightRequest = 56, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
				label.SetBinding(Label.TextProperty, static (string s) => s);
				return label;
			}),
		};
		SemanticProperties.SetDescription(grid, "Photos");
		stack.Add(grid);

		// ── Live region and announcements ───────────────────────────────────
		stack.Add(Heading("Live region", SemanticHeadingLevel.Level2, "conf-live"));
		_status = new Label { Text = "Status: idle", AutomationId = "conf-status" };
		BackendSemanticProperties.SetLiveSetting(_status, BackendLiveSetting.Polite);
		var update = new Button { Text = "Update status", AutomationId = "conf-update" };
		update.Clicked += (_, _) => _status.Text = $"Status: update {++_updates}";
		var announce = new Button { Text = "Announce", AutomationId = "conf-announce" };
		announce.Clicked += (_, _) => SemanticScreenReader.Default.Announce("Saved");
		stack.Add(_status);
		stack.Add(Row(update, announce));

		// ── Keyboard: Tab order, tab stops, semantic focus ──────────────────
		stack.Add(Heading("Keyboard", SemanticHeadingLevel.Level2, "conf-keyboard"));
		var third = new Button { Text = "Third", AutomationId = "conf-tab-3" };
		var first = new Button { Text = "First", AutomationId = "conf-tab-1" };
		var second = new Button { Text = "Second", AutomationId = "conf-tab-2" };
		BackendSemanticProperties.SetTabIndex(third, 3);
		BackendSemanticProperties.SetTabIndex(first, 1);
		BackendSemanticProperties.SetTabIndex(second, 2);
		var skipped = new Button { Text = "Not a tab stop", AutomationId = "conf-no-tab" };
		BackendSemanticProperties.SetIsTabStop(skipped, false);
		stack.Add(Row(third, first, second, skipped));
		var focusTarget = Heading("Semantic focus target", SemanticHeadingLevel.Level3, "conf-focus-target");
		var focus = new Button { Text = "Move screen reader focus", AutomationId = "conf-set-focus" };
#if SKIA
		focus.Clicked += (_, _) => Microsoft.Maui.Platform.Skia.SkiaSemanticExtensions.SetSkiaSemanticFocus(focusTarget);
#elif IMPELLER
		focus.Clicked += (_, _) => Microsoft.Maui.Platform.Impeller.ImpellerSemanticExtensions.SetImpellerSemanticFocus(focusTarget);
#else
		focus.Clicked += (_, _) => Microsoft.Maui.Platform.MauiGraphics.MgSemanticExtensions.SetMgSemanticFocus(focusTarget);
#endif
		stack.Add(focus);
		stack.Add(focusTarget);

		// ── Modal and dialog ────────────────────────────────────────────────
		stack.Add(Heading("Dialogs", SemanticHeadingLevel.Level2, "conf-dialogs"));
		var alert = new Button { Text = "Show alert", AutomationId = "conf-alert" };
		alert.Clicked += async (_, _) => await DisplayAlertAsync("Delete draft?", "This can't be undone.", "Delete", "Cancel");
		var modal = new Button { Text = "Open modal", AutomationId = "conf-modal" };
		modal.Clicked += async (_, _) => await Navigation.PushModalAsync(ModalPage());
		stack.Add(Row(alert, modal));

		// ── A landmark, and something far below the fold ────────────────────
		var search = new SearchBar { Placeholder = "Search orders", AutomationId = "conf-search" };
		BackendSemanticProperties.SetLandmark(search, BackendLandmark.Search);
		stack.Add(search);
		stack.Add(new BoxView { HeightRequest = 600, Color = Colors.Transparent });
		stack.Add(new Button { Text = "Offscreen target", AutomationId = "conf-offscreen" });

		Content = new ScrollView { Content = stack, AutomationId = "conf-scroll" };
	}

	static Label Heading(string text, SemanticHeadingLevel level, string id)
	{
		var label = new Label { Text = text, FontAttributes = FontAttributes.Bold, AutomationId = id };
		SemanticProperties.SetHeadingLevel(label, level);
		return label;
	}

	static HorizontalStackLayout Row(params View[] views)
	{
		var row = new HorizontalStackLayout { Spacing = 8 };
		foreach (var view in views)
			row.Add(view);
		return row;
	}

	static ContentPage ModalPage()
	{
		var page = new ContentPage { Title = "Modal sheet", AutomationId = "conf-modal-page" };
		var close = new Button { Text = "Close", AutomationId = "conf-modal-close" };
		close.Clicked += async (_, _) => await page.Navigation.PopModalAsync();
		page.Content = new VerticalStackLayout
		{
			Padding = 24,
			Spacing = 12,
			Children = { Heading("Modal sheet", SemanticHeadingLevel.Level1, "conf-modal-heading"), close },
		};
		return page;
	}
}
#endif
