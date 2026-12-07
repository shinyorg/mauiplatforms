using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Sample;
using Shiny;
using Shiny.Controls.Keyboard;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Dialogs;
using Shiny.Maui.Controls.Images;
using Shiny.Maui.Controls.Scheduler;
using Shiny.Maui.Controls.Toast;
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

namespace SampleSkia.Pages.Shiny;

/// <summary>
/// The menu's Shiny Controls tab, as in the MAUI web sample. CameraView, MediaElement and VideoText draw their video
/// inside the scene (Shiny.Maui.Controls.Camera.Skia, Shiny.Maui.Controls.MediaElement.Skia). The pages are copied from the Shiny controls sample
/// (shinyorg/controls, samples/Sample/Features) and run against the published packages, with the Skia pieces
/// from this repo: Shiny.Maui.Controls.Skia, Shiny.Maui.Controls.Office.Skia and, in the browser,
/// Shiny.Maui.Controls.Skia.Web.
/// </summary>
public static class ShinyGallery
{
	public static IReadOnlyList<GalleryGroup> Groups { get; } =
	[
		new("Media",
		[
			new("🔍", "Image Viewer", () => Bind(new ImageViewerPage(), static _ => new ImageViewerViewModel())),
			new("🖼️", "Image Gallery", () => Bind(new ImageGalleryPage(), static _ => new ImageGalleryViewModel())),
			new("🏞️", "Images", () => Bind(new ImagesPage(), static sp => new ImagesViewModel(sp.GetRequiredService<IImageService>()))),
			new("🖌️", "Image Editor", () => Bind(new ImageEditorPage(), static sp => new ImageEditorViewModel(sp.GetRequiredService<IDialogs>()))),
			new("📷", "CameraView", () => new CameraPage()),
			new("🎬", "MediaElement", () => new MediaElementPage()),
			new("🔠", "VideoText", () => new VideoTextPage()),
			new("📸", "Media Picker", () => Bind(new MediaPickerPage(), static _ => new MediaPickerViewModel())),
			new("🎠", "Carousel Gallery", () => Bind(new CarouselGalleryPage(), static _ => new CarouselGalleryViewModel())),
			new("💿", "Cover Flow", () => Bind(new CoverFlowPage(), static _ => new CoverFlowViewModel())),
			new("🔎", "Zoom & Pan", () => Bind(new ZoomPanPage(), static _ => new ZoomPanViewModel())),
		]),
		new("Buttons & Indicators",
		[
			new("🔘", "ShinyButton", () => Bind(new ButtonsPage(), static _ => new ButtonsViewModel())),
			new("🎚️", "ButtonGroup", () => Bind(new ButtonGroupPage(), static _ => new ButtonGroupViewModel())),
			new("➕", "FAB & FabMenu", () => Bind(new FabPage(), static _ => new FabViewModel())),
			new("🏷️", "Chips", () => Bind(new ChipGroupPage(), static _ => new ChipGroupViewModel())),
			new("💊", "Pills", () => Bind(new PillPage(), static _ => new PillViewModel())),
			new("🔴", "Badge", () => Bind(new BadgePage(), static _ => new BadgeViewModel())),
			new("🧑", "Avatar", () => new AvatarPage()),
			new("⏱️", "Gauge", () => Bind(new GaugePage(), static _ => new GaugeViewModel())),
			new("📶", "Progress Bar", () => Bind(new ProgressBarPage(), static _ => new ProgressBarViewModel())),
			new("💡", "Tooltip", () => Bind(new TooltipPage(), static _ => new TooltipViewModel())),
			new("➖", "Progress Line", () => Bind(new ProgressLinePage(), static sp => new ProgressLineViewModel(sp.GetRequiredService<IProgressLineService>()))),
			new("🌀", "Motion Icons", () => new MotionIconsPage()),
		]),
		new("Input & Pickers",
		[
			new("⌨️", "Text Entry", () => Bind(new TextEntryPage(), static _ => new TextEntryViewModel())),
			new("🔖", "TagEntry", () => Bind(new TagEntryPage(), static _ => new TagEntryViewModel())),
			new("🔐", "Password Strength", () => Bind(new PasswordStrengthPage(), static _ => new PasswordStrengthViewModel())),
			new("🎛️", "Slider", () => Bind(new SliderPage(), static _ => new SliderViewModel())),
			new("↔️", "Range Slider", () => Bind(new RangeSliderPage(), static _ => new RangeSliderViewModel())),
			new("⏳", "Range Pickers", () => new RangePickersPage()),
			new("✍️", "Signature Pad", () => Bind(new SignaturePadPage(), static _ => new SignaturePadViewModel())),
			new("🔤", "AutoComplete", () => Bind(new AutoCompletePage(), static _ => new AutoCompleteViewModel())),
			new("🎨", "Color Picker", () => Bind(new ColorPickerPage(), static _ => new ColorPickerViewModel())),
			new("🌍", "Country & Address", () => Bind(new CountryAddressPage(), static _ => new CountryAddressViewModel())),
			new("⏲️", "Duration Picker", () => Bind(new DurationPickerPage(), static _ => new DurationPickerViewModel())),
			new("🔡", "Font Picker", () => Bind(new FontPickerPage(), static _ => new FontPickerViewModel())),
			new("🔢", "Security PIN", () => Bind(new SecurityPinPage(), static sp => new SecurityPinViewModel(sp.GetRequiredService<AppSettings>()))),
			new("⌘", "Keyboard Shortcuts", () => Bind(new KeyboardShortcutsPage(), static sp => new KeyboardShortcutsViewModel(sp.GetRequiredService<IKeyboardShortcutService>()))),
			new("📥", "File Drop", () => Bind(new FileDropPage(), static sp => new FileDropViewModel(sp))),
			new("⚡", "Quick Entry", () => new QuickEntryPage(new QuickEntryViewModel(Services))),
			new("🪙", "Scratch Card", () => new ScratchCardPage()),
		]),
		new("Feedback & Dialogs",
		[
			new("🍞", "Toast", () => Bind(new ToastPage(), static sp => new ToastViewModel(sp.GetRequiredService<IToaster>()))),
			new("🗨️", "Dialogs", () => Bind(new DialogsPage(), static sp => new DialogsViewModel(sp.GetRequiredService<IDialogService>()))),
			new("👣", "Walkthrough", () => Bind(new WalkthroughPage(), static _ => new WalkthroughViewModel())),
			new("🧙", "Wizard", () => Bind(new WizardPage(), static _ => new WizardViewModel())),
			new("🚦", "State View", () => Bind(new StateViewPage(), static _ => new StateViewViewModel())),
		]),
		new("Navigation & Layout",
		[
			new("🗂️", "Tabbed Page", () => new TabsDemoPage()),
			new("🧭", "Navigation Page", () => new NavigationDemoPage()),
			new("📂", "Flyout Page", () => Launcher("ShinyFlyoutPage", "A ShinyFlyoutPage is a page container of its own, so it opens full screen here rather than inside the gallery's flyout.", () => new FlyoutDemoPage())),
			new("🗄️", "Flyout Drawer", () => new FlyoutDrawerPage()),
			new("🔀", "Page Transitions", () => new PageTransitionsPage()),
			new("🎀", "Ribbon", () => Bind(new RibbonPage(), static _ => new RibbonViewModel())),
			new("🧰", "Floating Toolbar", () => Bind(new FloatingToolbarPage(), static _ => new FloatingToolbarViewModel())),
			new("↘️", "Resizable", () => new ResizablePage()),
			new("📐", "Flex Layout", () => new FlexLayoutPage()),
			new("🧘", "Yoga Layout", () => new YogaLayoutPage()),
			new("🧱", "Staggered Grid", () => Bind(new StaggeredGridPage(), static _ => new StaggeredGridViewModel())),
			new("🔲", "Virtualized Grid", () => Bind(new VirtualizedGridPage(), static _ => new VirtualizedGridViewModel())),
			new("🌄", "Parallax CollectionView", () => Bind(new ParallaxCollectionViewPage(), static _ => new ParallaxCollectionViewModel())),
		]),
		new("Sheets, Panels & Overlays",
		[
			new("🪟", "Floating Panel", () => Bind(new SheetPage(), static _ => new SheetViewModel())),
			new("🔝", "Top Sheet", () => Bind(new TopSheetPage(), static _ => new TopSheetViewModel())),
			new("🗂️", "Dual Panels", () => Bind(new DualPanelPage(), static _ => new DualPanelViewModel())),
			new("🎵", "Minimized Sheet", () => Bind(new MinimizedSheetStandalonePage(), static _ => new MinimizedSheetViewModel())),
			new("🪄", "Overlay", () => Bind(new OverlayPage(), static _ => new OverlayViewModel())),
			new("🔽", "Expander", () => Bind(new ExpanderPage(), static _ => new ExpanderViewModel())),
			new("▨", "Docking", () => new DockingPage()),
		]),
		new("Scheduling",
		[
			new("📅", "Scheduler Calendar", () => Bind(new CalendarPage(), static sp => new CalendarViewModel(sp.GetRequiredService<ISchedulerEventProvider>()))),
			new("🗓️", "Scheduler Agenda", () => Bind(new AgendaPage(), static sp => new AgendaViewModel(sp.GetRequiredService<ISchedulerEventProvider>()))),
			new("📋", "Scheduler List", () => Bind(new CalendarListPage(), static sp => new CalendarListViewModel(sp.GetRequiredService<ISchedulerEventProvider>()))),
			new("📆", "Agenda + Calendar Picker", () => Bind(new AgendaCalendarPickerPage(), static sp => new AgendaCalendarPickerViewModel(sp.GetRequiredService<ISchedulerEventProvider>()))),
			new("📈", "Gantt", () => Bind(new GanttPage(), static _ => new GanttViewModel())),
			new("🕘", "Timeline", () => new TimelinePage()),
		]),
		new("Data",
		[
			new("⚙️", "TableView Settings", () => Bind(new BasicSettingsPage(), static sp => new BasicSettingsViewModel(sp.GetRequiredService<IDialogService>()))),
			new("🎡", "TableView Pickers", () => Bind(new PickerDemoPage(), static _ => new PickerDemoViewModel())),
			new("🧷", "TableView Dynamic", () => Bind(new DynamicSectionsPage(), static _ => new DynamicSectionsViewModel())),
			new("↕️", "TableView Drag Sort", () => Bind(new DragSortPage(), static _ => new DragSortViewModel())),
			new("💅", "TableView Styling", () => new StylingPage()),
			new("🌳", "Tree View", () => new TreeViewPage()),
			new("▦", "Data Grid", () => Bind(new DataGridPage(), static _ => new DataGridViewModel())),
			new("🌲", "Tree Data Grid", () => Bind(new TreeDataGridPage(), static _ => new TreeDataGridViewModel())),
			new("🧮", "Grid Grouping", () => Bind(new DataGridGroupingPage(), static _ => new DataGridGroupingViewModel())),
			new("🖍️", "Grid Formatting", () => Bind(new DataGridFormattingPage(), static _ => new DataGridFormattingViewModel())),
			new("🗃️", "Kanban", () => Bind(new KanbanPage(), static _ => new KanbanViewModel())),
			new("🏢", "Floor Plan", () => new FloorPlanPage()),
			new("💺", "Seating Chart", () => new SeatingChartPage()),
			new("▥", "Barcodes", () => new BarcodeGalleryPage()),
			new("🔳", "QR Code", () => Bind(new QRCodePage(), static _ => new QRCodeViewModel())),
		]),
		new("Diagrams",
		[
			new("🧭", "Diagram", () => Bind(new DiagramPage(), static _ => new DiagramViewModel())),
			new("🧜", "Mermaid Flowchart", () => new BasicFlowchartPage()),
			new("↪️", "Mermaid Directions", () => new DirectionsPage()),
			new("🧩", "Mermaid Subgraphs", () => new SubgraphsPage()),
			new("🎨", "Mermaid Themes", () => new ThemesPage()),
			new("✏️", "Mermaid Editor", () => new InteractiveEditorPage()),
		]),
		// Shiny.Maui.Controls.Office, drawn through Platform.Maui.Skia.SkiaSharp; the editors' and the Spreadsheet's keys
		// come from Shiny.Maui.Controls.Skia.Handlers, and the File menu's browser dialogs from Shiny.Maui.Controls.Skia.Web.
		//
		// CarouselGallery, StaggeredGrid, VirtualizedGrid and FrostedGlass run on Shiny.Maui.Controls.Skia.Handlers,
		// KeyboardShortcuts on Shiny.Maui.Controls.Skia; FileDrop on Shiny.Maui.Controls.Skia.Web (in the browser).
		new("Office",
		[
			new("📊", "Spreadsheet", () => OfficeFonts.With(new SpreadsheetPage())),
			new("📝", "Document Editor", () => OfficeFonts.With(new DocumentEditorPage())),
			new("🖼️", "Slide Editor", () => OfficeFonts.With(new SlideEditorPage())),
			new("📓", "Notebook Editor", () => OfficeFonts.With(new NotebookEditorPage())),
			new("📄", "Document Viewer", () => OfficeFonts.With(new DocumentViewerPage())),
			new("📽️", "Slide Viewer", () => OfficeFonts.With(new SlideViewerPage())),
		]),
		new("Effects & Animation",
		[
			new("🦴", "Skeleton", () => Bind(new SkeletonPage(), static _ => new SkeletonViewModel())),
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
			new("💬", "ChatView", () => Bind(new ChatPage(), static sp => new ChatViewModel(sp.GetRequiredService<InMemoryChatSessionProvider>()))),
			new("🧾", "Chat Templates", () => Bind(new ChatTemplatePage(), static _ => new ChatTemplateViewModel())),
			new("Ⓜ️", "Markdown View", () => Bind(new MarkdownViewPage(), static _ => new MarkdownViewViewModel())),
			new("📝", "Markdown Editor", () => Bind(new MarkdownEditorPage(), static _ => new MarkdownEditorViewModel())),
			new("🤖", "Agent View", () => new AgentViewPage()),
			new("🧱", "A2UI Gallery", () => new A2UIGalleryPage()),
		]),
	];

	/// <summary>Every entry, in menu order.</summary>
	public static IReadOnlyList<GalleryItem> Items { get; } = GalleryGroup.Flatten(Groups);

	static IServiceProvider Services => IPlatformApplication.Current?.Services
		?? throw new InvalidOperationException("The app has not started.");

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

	// In the controls sample, Shiny Shell creates each page's view model through DI and binds it. This sample has no
	// reflection, so each entry constructs its view model itself, with the services it needs from the app's container.
	static Page Bind(Page page, Func<IServiceProvider, object> viewModel)
	{
		page.BindingContext = viewModel(Services);
		return page;
	}
}
