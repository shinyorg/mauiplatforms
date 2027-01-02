namespace Microsoft.Maui.Platform.Impeller.Windows.Accessibility;

// UI Automation's numeric ids, from UIAutomationClient.h / UIAutomationCoreApi.h (Windows SDK). Platform-neutral so the
// mapping that uses them is unit-tested on any OS.

static class UiaControlType
{
	public const int Button = 50000;
	public const int Calendar = 50001;
	public const int CheckBox = 50002;
	public const int ComboBox = 50003;
	public const int Edit = 50004;
	public const int Hyperlink = 50005;
	public const int Image = 50006;
	public const int ListItem = 50007;
	public const int List = 50008;
	public const int Menu = 50009;
	public const int MenuBar = 50010;
	public const int MenuItem = 50011;
	public const int ProgressBar = 50012;
	public const int RadioButton = 50013;
	public const int Slider = 50015;
	public const int Spinner = 50016;
	public const int Tab = 50018;
	public const int TabItem = 50019;
	public const int Text = 50020;
	public const int ToolBar = 50021;
	public const int Custom = 50025;
	public const int Group = 50026;
	public const int DataGrid = 50028;
	public const int DataItem = 50029;
	public const int Window = 50032;
	public const int Pane = 50033;
}

static class UiaProperty
{
	public const int RuntimeId = 30000;
	public const int BoundingRectangle = 30001;
	public const int ControlType = 30003;
	public const int LocalizedControlType = 30004;
	public const int Name = 30005;
	public const int HasKeyboardFocus = 30008;
	public const int IsKeyboardFocusable = 30009;
	public const int IsEnabled = 30010;
	public const int AutomationId = 30011;
	public const int ClassName = 30012;
	public const int HelpText = 30013;
	public const int IsControlElement = 30016;
	public const int IsContentElement = 30017;
	public const int LabeledBy = 30018;
	public const int IsPassword = 30019;
	public const int IsOffscreen = 30022;
	public const int Orientation = 30023;
	public const int FrameworkId = 30024;
	public const int IsRequiredForForm = 30025;
	public const int ItemStatus = 30026;
	public const int ValueValue = 30045;
	public const int ValueIsReadOnly = 30046;
	public const int RangeValueValue = 30047;
	public const int ExpandCollapseState = 30070;
	public const int SelectionItemIsSelected = 30079;
	public const int ToggleState = 30086;
	public const int IsDataValidForForm = 30103;
	public const int LiveSetting = 30135;
	public const int PositionInSet = 30152;
	public const int SizeOfSet = 30153;
	public const int LandmarkType = 30157;
	public const int FullDescription = 30159;
	public const int HeadingLevel = 30173;
	public const int IsDialog = 30174;
}

static class UiaPattern
{
	public const int Invoke = 10000;
	public const int Selection = 10001;
	public const int Value = 10002;
	public const int RangeValue = 10003;
	public const int Scroll = 10004;
	public const int ExpandCollapse = 10005;
	public const int SelectionItem = 10010;
	public const int Text = 10014;
	public const int Toggle = 10015;
	public const int ScrollItem = 10017;
}

static class UiaEvent
{
	public const int StructureChanged = 20002;
	public const int AutomationFocusChanged = 20005;
	public const int TextSelectionChanged = 20014;
	public const int TextChanged = 20015;
	public const int WindowOpened = 20016;
	public const int LiveRegionChanged = 20024;
}

static class UiaConst
{
	/// <summary>WM_GETOBJECT's lParam when UI Automation asks a window for its provider.</summary>
	public const int RootObjectId = -25;

	/// <summary>The first element of a fragment's runtime id: "append to the host window's".</summary>
	public const int AppendRuntimeId = 3;

	public const int HeadingLevelNone = 80050;
	public const int HeadingLevel1 = 80051;

	public const int CustomLandmark = 80000;
	public const int FormLandmark = 80001;
	public const int MainLandmark = 80002;
	public const int NavigationLandmark = 80003;
	public const int SearchLandmark = 80004;

	/// <summary>A scroll percentage along an axis that doesn't scroll.</summary>
	public const double NoScroll = -1;

	public const int ServerSideProvider = 0x2;
	public const int UseComThreading = 0x20;

	public const int ChildrenInvalidated = 2;

	public const int NotificationKindOther = 4;
	public const int NotificationProcessingImportantAll = 0;
	public const int NotificationProcessingAll = 2;

	public const int ToggleOff = 0;
	public const int ToggleOn = 1;
	public const int ToggleIndeterminate = 2;

	public const int Collapsed = 0;
	public const int Expanded = 1;

	public const int SupportedTextSelectionSingle = 1;

	public const int OrientationHorizontal = 1;

	public const int TextAttributeIsReadOnly = 40015;
}

static class UiaError
{
	public const int Ok = 0;
	public const int False = 1;
	public const int InvalidArg = unchecked((int)0x80070057);
	public const int ElementNotEnabled = unchecked((int)0x80040200);
	public const int ElementNotAvailable = unchecked((int)0x80040201);
	public const int NotSupported = unchecked((int)0x80040204);
	public const int InvalidOperation = unchecked((int)0x80131509);
}

enum UiaNavigate
{
	Parent = 0,
	NextSibling = 1,
	PreviousSibling = 2,
	FirstChild = 3,
	LastChild = 4,
}

enum UiaTextUnit
{
	Character = 0,
	Format = 1,
	Word = 2,
	Line = 3,
	Paragraph = 4,
	Page = 5,
	Document = 6,
}

enum UiaScrollAmount
{
	LargeDecrement = 0,
	SmallDecrement = 1,
	NoAmount = 2,
	LargeIncrement = 3,
	SmallIncrement = 4,
}

/// <summary>The control patterns an element supports (see <see cref="UiaMapping.Patterns"/>).</summary>
[Flags]
enum UiaPatterns
{
	None = 0,
	Invoke = 1,
	Toggle = 2,
	Value = 4,
	RangeValue = 8,
	Selection = 16,
	SelectionItem = 32,
	ExpandCollapse = 64,
	Scroll = 128,
	ScrollItem = 256,
	Text = 512,
}
