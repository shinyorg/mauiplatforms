using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Sample.Features.Agents;
using Sample.Features.AnimatedBackgrounds;
using Sample.Features.Avatars;
using Sample.Features.Badge;
using Sample.Features.BorderAnimations;
using Sample.Features.ButtonGroups;
using Sample.Features.Buttons;
using Sample.Features.Chat;
using Sample.Features.Chips;
using Sample.Features.Confetti;
using Sample.Features.DataGrid;
using Sample.Features.Diagram;
using Sample.Features.Diagrams;
using Sample.Features.Dialogs;
using Sample.Features.Docking;
using Sample.Features.Expanders;
using Sample.Features.Fab;
using Sample.Features.FloatingPanel;
using Sample.Features.Gantt;
using Sample.Features.ImageViewer;
using Sample.Features.Kanban;
using Sample.Features.Keyframe;
using Sample.Features.Gauges;
using Sample.Features.Marquee;
using Sample.Features.Overlay;
using Sample.Features.Office;
using Sample.Features.Media;
using Sample.Features.PasswordStrength;
using Sample.Features.Pills;
using Sample.Features.ProgressBar;
using Sample.Features.RangePickers;
using Sample.Features.Scheduler;
using Sample.Features.SignaturePad;
using Sample.Features.TableView;
using Sample.Features.Skeleton;
using Sample.Features.Slider;
using Sample.Features.Tags;
using Sample.Features.TextEntry;
using Sample.Features.Timeline;
using Sample.Features.Toast;
using Sample.Features.TreeView;
using Sample.Features.Walkthrough;
using Sample.Features.AutoComplete;
using Sample.Features.Barcodes;
using Sample.Features.ColorPicker;
using Sample.Features.CountryAddress;
using Sample.Features.CarouselGallery;
using Sample.Features.FileDrop;
using Sample.Features.KeyboardShortcuts;
using Sample.Features.StaggeredGrid;
using Sample.Features.VirtualizedGrid;
using Sample.Features.CoverFlow;
using Sample.Features.Flex;
using Sample.Features.FloatingToolbar;
using Sample.Features.FloorPlan;
using Sample.Features.Flyout;
using Sample.Features.FrostedGlass;
using Sample.Features.Gamepad;
using Sample.Features.Images;
using Sample.Features.ImageEditor;
using Sample.Features.Markdown;
using Sample.Features.MotionIcons;
using Sample.Features.Navigation;
using Sample.Features.ParallaxCollectionView;
using Sample.Features.Pickers;
using Sample.Features.ProgressLine;
using Sample.Features.QuickEntry;
using Sample.Features.Resizable;
using Sample.Features.Ribbon;
using Sample.Features.ScratchCard;
using Sample.Features.SecurityPin;
using Sample.Features.Tabs;
using Sample.Features.Transitions;
using Sample.Features.Wizard;
using Sample.Features.Yoga;
using Sample.Features.ZoomPan;

namespace SampleWeb.Pages.Shiny;

/// <summary>
/// The menu's Shiny Controls tab. Camera and MediaElement are web-specific demos of this repo's
/// Shiny.Maui.Controls.*.Web backends; the rest are copied from the Shiny controls sample
/// (shinyorg/controls, samples/Sample/Features) and run unchanged against the published packages.
/// </summary>
public static class ShinyGallery
{
	public static IReadOnlyList<GalleryGroup> Groups { get; } =
	[
		new("Media",
		[
			new("📷", "CameraView", () => new CameraWebPage()),
			new("🎬", "MediaElement", () => new MediaElementWebPage()),
			new("🔠", "VideoText", () => new VideoTextPage()),
			new("🔍", "Image Viewer", Bound<ImageViewerPage, ImageViewerViewModel>),
			new("🖼️", "Image Gallery", Bound<ImageGalleryPage, ImageGalleryViewModel>),
			new("🏞️", "Images", Bound<ImagesPage, ImagesViewModel>),
			new("🖌️", "Image Editor", Bound<ImageEditorPage, ImageEditorViewModel>),
			new("📸", "Media Picker", Bound<MediaPickerPage, MediaPickerViewModel>),
			new("🎠", "Carousel Gallery", Bound<CarouselGalleryPage, CarouselGalleryViewModel>),
			new("💿", "Cover Flow", Bound<CoverFlowPage, CoverFlowViewModel>),
			new("🔎", "Zoom & Pan", Bound<ZoomPanPage, ZoomPanViewModel>),
		]),
		new("Buttons & Indicators",
		[
			new("🔘", "ShinyButton", Bound<ButtonsPage, ButtonsViewModel>),
			new("🎚️", "ButtonGroup", Bound<ButtonGroupPage, ButtonGroupViewModel>),
			new("➕", "FAB & FabMenu", Bound<FabPage, FabViewModel>),
			new("🏷️", "Chips", Bound<ChipGroupPage, ChipGroupViewModel>),
			new("💊", "Pills", Bound<PillPage, PillViewModel>),
			new("🔴", "Badge", Bound<BadgePage, BadgeViewModel>),
			new("🧑", "Avatar", () => new AvatarPage()),
			new("⏱️", "Gauge", Bound<GaugePage, GaugeViewModel>),
			new("📶", "Progress Bar", Bound<ProgressBarPage, ProgressBarViewModel>),
			new("💡", "Tooltip", Bound<TooltipPage, TooltipViewModel>),
			new("➖", "Progress Line", Bound<ProgressLinePage, ProgressLineViewModel>),
			new("🌀", "Motion Icons", () => new MotionIconsPage()),
		]),
		new("Input & Pickers",
		[
			new("⌨️", "Text Entry", Bound<TextEntryPage, TextEntryViewModel>),
			new("🔖", "TagEntry", Bound<TagEntryPage, TagEntryViewModel>),
			new("🔐", "Password Strength", Bound<PasswordStrengthPage, PasswordStrengthViewModel>),
			new("🎛️", "Slider", Bound<SliderPage, SliderViewModel>),
			new("↔️", "Range Slider", Bound<RangeSliderPage, RangeSliderViewModel>),
			new("⏳", "Range Pickers", () => new RangePickersPage()),
			new("✍️", "Signature Pad", Bound<SignaturePadPage, SignaturePadViewModel>),
			new("🔤", "AutoComplete", Bound<AutoCompletePage, AutoCompleteViewModel>),
			new("🎨", "Color Picker", Bound<ColorPickerPage, ColorPickerViewModel>),
			new("🌍", "Country & Address", Bound<CountryAddressPage, CountryAddressViewModel>),
			new("⏲️", "Duration Picker", Bound<DurationPickerPage, DurationPickerViewModel>),
			new("🔡", "Font Picker", Bound<FontPickerPage, FontPickerViewModel>),
			new("🔢", "Security PIN", Bound<SecurityPinPage, SecurityPinViewModel>),
			new("⌘", "Keyboard Shortcuts", Bound<KeyboardShortcutsPage, KeyboardShortcutsViewModel>),
			new("📥", "File Drop", Bound<FileDropPage, FileDropViewModel>),
			new("⚡", "Quick Entry", () => new QuickEntryPage(Create<QuickEntryViewModel>())),
			new("🪙", "Scratch Card", () => new ScratchCardPage()),
		]),
		new("Feedback & Dialogs",
		[
			new("🍞", "Toast", Bound<ToastPage, ToastViewModel>),
			new("🗨️", "Dialogs", Bound<DialogsPage, DialogsViewModel>),
			new("👣", "Walkthrough", Bound<WalkthroughPage, WalkthroughViewModel>),
			new("🧙", "Wizard", Bound<WizardPage, WizardViewModel>),
			new("🚦", "State View", Bound<StateViewPage, StateViewViewModel>),
		]),
		new("Navigation & Layout",
		[
			new("🗂️", "Tabbed Page", () => new TabsDemoPage()),
			new("🧭", "Navigation Page", () => new NavigationDemoPage()),
			new("📂", "Flyout Page", () => Launcher("ShinyFlyoutPage", "A ShinyFlyoutPage is a page container of its own, so it opens full screen here rather than inside the gallery's flyout.", () => new FlyoutDemoPage())),
			new("🗄️", "Flyout Drawer", () => new FlyoutDrawerPage()),
			new("🔀", "Page Transitions", () => new PageTransitionsPage()),
			new("🎀", "Ribbon", Bound<RibbonPage, RibbonViewModel>),
			new("🧰", "Floating Toolbar", Bound<FloatingToolbarPage, FloatingToolbarViewModel>),
			new("↘️", "Resizable", () => new ResizablePage()),
			new("📐", "Flex Layout", () => new FlexLayoutPage()),
			new("🧘", "Yoga Layout", () => new YogaLayoutPage()),
			new("🧱", "Staggered Grid", Bound<StaggeredGridPage, StaggeredGridViewModel>),
			new("🔲", "Virtualized Grid", Bound<VirtualizedGridPage, VirtualizedGridViewModel>),
			new("🌄", "Parallax CollectionView", Bound<ParallaxCollectionViewPage, ParallaxCollectionViewModel>),
		]),
		new("Sheets, Panels & Overlays",
		[
			new("🪟", "Floating Panel", Bound<SheetPage, SheetViewModel>),
			new("🔝", "Top Sheet", Bound<TopSheetPage, TopSheetViewModel>),
			new("🗂️", "Dual Panels", Bound<DualPanelPage, DualPanelViewModel>),
			new("🎵", "Minimized Sheet", Bound<MinimizedSheetStandalonePage, MinimizedSheetViewModel>),
			new("🪄", "Overlay", Bound<OverlayPage, OverlayViewModel>),
			new("🔽", "Expander", Bound<ExpanderPage, ExpanderViewModel>),
			new("▨", "Docking", () => new DockingPage()),
		]),
		new("Scheduling",
		[
			new("📅", "Scheduler Calendar", Bound<CalendarPage, CalendarViewModel>),
			new("🗓️", "Scheduler Agenda", Bound<AgendaPage, AgendaViewModel>),
			new("📋", "Scheduler List", Bound<CalendarListPage, CalendarListViewModel>),
			new("📆", "Agenda + Calendar Picker", Bound<AgendaCalendarPickerPage, AgendaCalendarPickerViewModel>),
			new("📈", "Gantt", Bound<GanttPage, GanttViewModel>),
			new("🕘", "Timeline", () => new TimelinePage()),
		]),
		new("Data",
		[
			new("⚙️", "TableView Settings", Bound<BasicSettingsPage, BasicSettingsViewModel>),
			new("🎡", "TableView Pickers", Bound<PickerDemoPage, PickerDemoViewModel>),
			new("🧷", "TableView Dynamic", Bound<DynamicSectionsPage, DynamicSectionsViewModel>),
			new("↕️", "TableView Drag Sort", Bound<DragSortPage, DragSortViewModel>),
			new("💅", "TableView Styling", () => new StylingPage()),
			new("🌳", "Tree View", () => new TreeViewPage()),
			new("▦", "Data Grid", Bound<DataGridPage, DataGridViewModel>),
			new("🌲", "Tree Data Grid", Bound<TreeDataGridPage, TreeDataGridViewModel>),
			new("🧮", "Grid Grouping", Bound<DataGridGroupingPage, DataGridGroupingViewModel>),
			new("🖍️", "Grid Formatting", Bound<DataGridFormattingPage, DataGridFormattingViewModel>),
			new("🗃️", "Kanban", Bound<KanbanPage, KanbanViewModel>),
			new("🏢", "Floor Plan", () => new FloorPlanPage()),
			new("💺", "Seating Chart", () => new SeatingChartPage()),
			new("▥", "Barcodes", () => new BarcodeGalleryPage()),
			new("🔳", "QR Code", Bound<QRCodePage, QRCodeViewModel>),
		]),
		new("Diagrams",
		[
			new("🧭", "Diagram", Bound<DiagramPage, DiagramViewModel>),
			new("🧜", "Mermaid Flowchart", () => new BasicFlowchartPage()),
			new("↪️", "Mermaid Directions", () => new DirectionsPage()),
			new("🧩", "Mermaid Subgraphs", () => new SubgraphsPage()),
			new("🎨", "Mermaid Themes", () => new ThemesPage()),
			new("✏️", "Mermaid Editor", () => new InteractiveEditorPage()),
		]),
		// Shiny.Maui.Controls.Office, drawn by Skia through Platform.Maui.Web.SkiaSharp; the editors'
		// keys come from Shiny.Maui.Controls.Office.Web.
		//
		// CarouselGallery, StaggeredGrid, VirtualizedGrid, FileDrop and KeyboardShortcuts run on
		// Shiny.Maui.Controls.Web.
		new("Office",
		[
			new("📊", "Spreadsheet", () => OfficeWebFonts.With(new SpreadsheetPage())),
			new("📝", "Document Editor", () => OfficeWebFonts.With(new DocumentEditorPage())),
			new("🖼️", "Slide Editor", () => OfficeWebFonts.With(new SlideEditorPage())),
			new("📓", "Notebook Editor", () => OfficeWebFonts.With(new NotebookEditorPage())),
			new("📄", "Document Viewer", () => OfficeWebFonts.With(new DocumentViewerPage())),
			new("📽️", "Slide Viewer", () => OfficeWebFonts.With(new SlideViewerPage())),
		]),
		new("Effects & Animation",
		[
			new("🦴", "Skeleton", Bound<SkeletonPage, SkeletonViewModel>),
			new("📜", "Marquee", () => new MarqueePage()),
			new("🎞️", "Keyframe Animation", () => new KeyframePage()),
			new("✨", "Border Animations", () => new BorderAnimationsPage()),
			new("🌌", "Animated Backgrounds", () => new AnimatedBackgroundsPage()),
			new("🎉", "Confetti", () => new ConfettiPage()),
			new("🧊", "Frosted Glass", () => new FrostedGlassPage()),
			new("🎮", "Gamepad", () => new GamepadPage()),
			new("🖌", "Theme Packs", () => new ThemePacksPage()),
		]),
		new("AI & Chat",
		[
			new("💬", "ChatView", Bound<ChatPage, ChatViewModel>),
			new("🧾", "Chat Templates", Bound<ChatTemplatePage, ChatTemplateViewModel>),
			new("Ⓜ️", "Markdown View", Bound<MarkdownViewPage, MarkdownViewViewModel>),
			new("📝", "Markdown Editor", Bound<MarkdownEditorPage, MarkdownEditorViewModel>),
			new("🤖", "Agent View", () => new AgentViewPage()),
			new("🧱", "A2UI Gallery", () => new A2UIGalleryPage()),
		]),
	];

	/// <summary>Every entry, in menu order.</summary>
	public static IReadOnlyList<GalleryItem> Items { get; } = GalleryGroup.Flatten(Groups);

	static T Create<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>()
	{
		var services = IPlatformApplication.Current?.Services
			?? throw new InvalidOperationException("The app has not started.");
		return ActivatorUtilities.CreateInstance<T>(services);
	}

	// A page that is itself a container (FlyoutPage) can't be the gallery's detail, so it opens modally.
	static Page Launcher(string title, string description, Func<Page> create)
	{
		var open = new Button { Text = $"Open {title}", HorizontalOptions = LayoutOptions.Start, AutomationId = "LauncherOpen" };
		var page = new ContentPage
		{
			Title = title,
			Content = new VerticalStackLayout
			{
				Padding = 24,
				Spacing = 14,
				Children = { new Label { Text = description }, open }
			}
		};
		open.Clicked += (_, _) => _ = page.Navigation.PushModalAsync(create());
		return page;
	}

	// In the controls sample, Shiny Shell creates each page's view model through DI and binds it;
	// this does the same for the gallery's plain FlyoutPage.
	static Page Bound<TPage, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TViewModel>()
		where TPage : Page, new()
	{
		var services = IPlatformApplication.Current?.Services
			?? throw new InvalidOperationException("The app has not started.");
		return new TPage { BindingContext = ActivatorUtilities.CreateInstance<TViewModel>(services) };
	}
}
