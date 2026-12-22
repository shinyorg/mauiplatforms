using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Windows.Accessibility;

namespace Platform.Maui.Skia.Windows.Tests;

/// <summary>The UI Automation bridge's platform-neutral mapping (the COM providers only convert what it returns).</summary>
public class UiaMappingTests
{
	static SkiaSemanticNode Node(string id, SkiaSemanticRole role, string label = "", string? value = null, bool? isChecked = null,
		bool? selected = null, int heading = 0, bool enabled = true, string? placeholder = null)
		=> new(id, role, label, null, value, isChecked, selected, heading, enabled, placeholder, new Rect(0, 0, 10, 10));

	[Theory]
	[InlineData(SkiaSemanticRole.Button, 50000)]
	[InlineData(SkiaSemanticRole.TextField, 50004)]
	[InlineData(SkiaSemanticRole.CheckBox, 50002)]
	[InlineData(SkiaSemanticRole.Switch, 50000)]
	[InlineData(SkiaSemanticRole.Slider, 50015)]
	[InlineData(SkiaSemanticRole.List, 50008)]
	[InlineData(SkiaSemanticRole.ListItem, 50007)]
	[InlineData(SkiaSemanticRole.Tab, 50019)]
	[InlineData(SkiaSemanticRole.TabList, 50018)]
	[InlineData(SkiaSemanticRole.ComboBox, 50003)]
	[InlineData(SkiaSemanticRole.Stepper, 50016)]
	[InlineData(SkiaSemanticRole.Dialog, 50032)]
	[InlineData(SkiaSemanticRole.ScrollView, 50033)]
	[InlineData(SkiaSemanticRole.Header, 50020)]
	public void ControlTypes(SkiaSemanticRole role, int controlType)
		=> Assert.Equal(controlType, UiaMapping.ControlType(Node("1", role)));

	[Fact]
	public void SwitchesAndHeadingsSayWhatTheyAre()
	{
		Assert.Equal("toggle switch", UiaMapping.LocalizedControlType(Node("1", SkiaSemanticRole.Switch)));
		Assert.Equal("toggle button", UiaMapping.LocalizedControlType(Node("1", SkiaSemanticRole.Button, isChecked: false)));
		Assert.Null(UiaMapping.LocalizedControlType(Node("1", SkiaSemanticRole.Button)));
		var heading = Node("1", SkiaSemanticRole.Header, "Title", heading: 2);
		Assert.Equal(UiaConst.HeadingLevel1 + 1, UiaMapping.Property(heading, UiaProperty.HeadingLevel));
		Assert.Equal(UiaConst.HeadingLevelNone, UiaMapping.Property(Node("2", SkiaSemanticRole.Text, "Body"), UiaProperty.HeadingLevel));
	}

	[Fact]
	public void PatternsFollowTheRole()
	{
		var button = Node("1", SkiaSemanticRole.Button, "OK") with { Capabilities = SkiaSemanticCapabilities.Activate };
		Assert.Equal(UiaPatterns.Invoke, UiaMapping.Patterns(button));

		var checkBox = Node("2", SkiaSemanticRole.CheckBox, "Agree", isChecked: true) with { Capabilities = SkiaSemanticCapabilities.Activate };
		Assert.Equal(UiaPatterns.Toggle, UiaMapping.Patterns(checkBox));
		Assert.Equal(UiaConst.ToggleOn, UiaMapping.ToggleState(checkBox));

		var field = Node("3", SkiaSemanticRole.TextField, "Name", "Ada") with { Capabilities = SkiaSemanticCapabilities.SetText | SkiaSemanticCapabilities.Focus };
		Assert.Equal(UiaPatterns.Value | UiaPatterns.Text, UiaMapping.Patterns(field));
		Assert.False(UiaMapping.ValueIsReadOnly(field));
		Assert.True(UiaMapping.ValueIsReadOnly(field with { IsReadOnly = true }));

		var slider = Node("4", SkiaSemanticRole.Slider, "Volume") with
		{
			Range = new SkiaSemanticRange(0, 10, 3),
			Capabilities = SkiaSemanticCapabilities.Increment | SkiaSemanticCapabilities.Decrement,
		};
		Assert.Equal(UiaPatterns.RangeValue, UiaMapping.Patterns(slider));
		Assert.False(UiaMapping.RangeIsReadOnly(slider));
		var progress = Node("5", SkiaSemanticRole.ProgressBar, "Loading") with { Range = new SkiaSemanticRange(0, 1, 0.5) };
		Assert.True(UiaMapping.RangeIsReadOnly(progress));

		var picker = Node("6", SkiaSemanticRole.ComboBox, "Plan", "Pro") with
		{
			Expanded = false,
			Capabilities = SkiaSemanticCapabilities.Activate | SkiaSemanticCapabilities.ExpandCollapse,
		};
		Assert.Equal(UiaPatterns.Value | UiaPatterns.ExpandCollapse, UiaMapping.Patterns(picker));
		Assert.Equal(UiaConst.Collapsed, UiaMapping.ExpandCollapseState(picker));

		var radio = Node("7", SkiaSemanticRole.RadioButton, "Small", isChecked: true) with { Capabilities = SkiaSemanticCapabilities.Activate };
		Assert.Equal(UiaPatterns.SelectionItem, UiaMapping.Patterns(radio));
		Assert.True(UiaMapping.IsSelected(radio));

		var pane = Node("8", SkiaSemanticRole.ScrollView) with { Scroll = SkiaSemanticScroll.Container | SkiaSemanticScroll.Forward };
		Assert.Equal(UiaPatterns.Scroll, UiaMapping.Patterns(pane));
	}

	[Fact]
	public void ListsSelectAndCountTheirItems()
	{
		var list = Node("10", SkiaSemanticRole.List, "Fruit") with
		{
			Collection = new SkiaSemanticCollection(200, 200, 1, SkiaSemanticSelectionMode.Multiple),
		};
		Assert.True(UiaMapping.Patterns(list).HasFlag(UiaPatterns.Selection));
		Assert.True(UiaMapping.CanSelectMultiple(list));
		Assert.False(UiaMapping.IsSelectionRequired(list));
		var plain = list with { Collection = new SkiaSemanticCollection(200, 200, 1) };
		Assert.False(UiaMapping.Patterns(plain).HasFlag(UiaPatterns.Selection));

		var item = Node("11", SkiaSemanticRole.ListItem, "Apple", selected: true) with
		{
			ParentId = "10",
			CollectionItem = new SkiaSemanticCollectionItem(4, 200),
			Capabilities = SkiaSemanticCapabilities.Activate,
		};
		Assert.Equal(UiaPatterns.Invoke | UiaPatterns.SelectionItem, UiaMapping.Patterns(item));
		Assert.Equal(5, UiaMapping.Property(item, UiaProperty.PositionInSet));
		Assert.Equal(200, UiaMapping.Property(item, UiaProperty.SizeOfSet));
		Assert.Null(UiaMapping.Property(list, UiaProperty.PositionInSet));

		var nodes = new[] { list, item };
		Assert.Same(list, UiaMapping.SelectionContainer(item, id => nodes.FirstOrDefault(n => n.Id == id)));
	}

	[Fact]
	public void FieldsAreNamedByTheirLabelNotTheirText()
	{
		var field = Node("1", SkiaSemanticRole.TextField, "Ada", "Ada", placeholder: "Your name");
		Assert.Equal("Your name", UiaMapping.Property(field, UiaProperty.Name));
		var labeled = Node("2", SkiaSemanticRole.TextField, "Name", "Ada", placeholder: "Your name");
		Assert.Equal("Name", UiaMapping.Property(labeled, UiaProperty.Name));
		Assert.Equal("Your name", UiaMapping.Property(labeled, UiaProperty.HelpText));
		var password = Node("3", SkiaSemanticRole.TextField, "Password", "") with { IsPassword = true, TextLength = 4 };
		Assert.Equal("●●●●", UiaMapping.Value(password));
	}

	[Fact]
	public void DialogsAndOtherProperties()
	{
		var dialog = Node("1", SkiaSemanticRole.Dialog, "Delete?") with { IsModal = true };
		Assert.Equal(true, UiaMapping.Property(dialog, UiaProperty.IsDialog));
		Assert.Equal("dialog", UiaMapping.Property(dialog, UiaProperty.LocalizedControlType));
		var busy = Node("2", SkiaSemanticRole.ProgressBar, "Loading") with { IsBusy = true };
		Assert.Equal("busy", UiaMapping.Property(busy, UiaProperty.ItemStatus));
		var nav = Node("3", SkiaSemanticRole.TabList, "Tabs") with { Landmark = SkiaLandmark.Navigation };
		Assert.Equal(UiaConst.NavigationLandmark, UiaMapping.Property(nav, UiaProperty.LandmarkType));
		var live = Node("4", SkiaSemanticRole.Text, "Saved") with { LiveSetting = SkiaLiveSetting.Assertive };
		Assert.Equal(2, UiaMapping.Property(live, UiaProperty.LiveSetting));
		Assert.Equal(false, UiaMapping.Property(Node("5", SkiaSemanticRole.Button, "Off", enabled: false), UiaProperty.IsEnabled));
		Assert.Equal("MauiSkia", UiaMapping.Property(dialog, UiaProperty.FrameworkId));
		Assert.Equal(false, UiaMapping.Property(Node("6", SkiaSemanticRole.Group), UiaProperty.IsContentElement));
	}

	[Fact]
	public void RuntimeIdsAreUniquePerViewAndPart()
	{
		Assert.Equal([3, 12, 0], UiaMapping.RuntimeId("12")!);
		Assert.Equal([3, 12, 1], UiaMapping.RuntimeId("12.0")!);
		Assert.Equal([3, 12, 4], UiaMapping.RuntimeId("12.3")!);
		Assert.Null(UiaMapping.RuntimeId("menu"));
		Assert.Null(UiaMapping.RuntimeId("12.x"));
	}

	[Fact]
	public void NavigationFollowsTheTree()
	{
		var group = Node("1", SkiaSemanticRole.Group, "Form");
		var a = Node("2", SkiaSemanticRole.Button, "A") with { ParentId = "1" };
		var b = Node("3", SkiaSemanticRole.Button, "B") with { ParentId = "1" };
		var top = Node("4", SkiaSemanticRole.Text, "Footer");
		var nodes = new[] { group, a, b, top };
		IReadOnlyList<SkiaSemanticNode> ChildrenOf(string? parent) => nodes.Where(n => n.ParentId == parent).ToList();
		SkiaSemanticNode? ById(string id) => nodes.FirstOrDefault(n => n.Id == id);

		Assert.Same(group, UiaMapping.Navigate(null, UiaNavigate.FirstChild, ChildrenOf, ById, out _));
		Assert.Same(top, UiaMapping.Navigate(null, UiaNavigate.LastChild, ChildrenOf, ById, out _));
		Assert.Same(a, UiaMapping.Navigate(group, UiaNavigate.FirstChild, ChildrenOf, ById, out _));
		Assert.Same(b, UiaMapping.Navigate(a, UiaNavigate.NextSibling, ChildrenOf, ById, out _));
		Assert.Null(UiaMapping.Navigate(b, UiaNavigate.NextSibling, ChildrenOf, ById, out _));
		Assert.Same(a, UiaMapping.Navigate(b, UiaNavigate.PreviousSibling, ChildrenOf, ById, out _));
		Assert.Same(top, UiaMapping.Navigate(group, UiaNavigate.NextSibling, ChildrenOf, ById, out _));
		Assert.Same(group, UiaMapping.Navigate(a, UiaNavigate.Parent, ChildrenOf, ById, out var toRoot));
		Assert.False(toRoot);
		Assert.Null(UiaMapping.Navigate(group, UiaNavigate.Parent, ChildrenOf, ById, out toRoot));
		Assert.True(toRoot);
		Assert.Null(UiaMapping.Navigate(a, UiaNavigate.FirstChild, ChildrenOf, ById, out _));
	}

	[Fact]
	public void ScrollPercentsFromThePagePosition()
	{
		var vertical = SkiaSemanticScroll.Container | SkiaSemanticScroll.Forward | SkiaSemanticScroll.Backward;
		Assert.Equal(50, UiaMapping.ScrollPercent(vertical, horizontal: false, (2, 3)));
		Assert.Equal(UiaConst.NoScroll, UiaMapping.ScrollPercent(vertical, horizontal: true, (2, 3)));
		Assert.Equal(0, UiaMapping.ScrollPercent(SkiaSemanticScroll.Container | SkiaSemanticScroll.Forward, horizontal: false, null));
		Assert.Equal(100, UiaMapping.ScrollPercent(SkiaSemanticScroll.Container | SkiaSemanticScroll.Backward, horizontal: false, null));
		Assert.Equal(UiaConst.NoScroll, UiaMapping.ScrollPercent(SkiaSemanticScroll.Container, horizontal: false, null));
		Assert.True(UiaMapping.Scrollable(vertical, horizontal: false));
		Assert.False(UiaMapping.Scrollable(SkiaSemanticScroll.Container, horizontal: false));
		Assert.Equal(SkiaSemanticAction.ScrollForward, UiaMapping.ScrollAction(UiaScrollAmount.LargeIncrement, horizontal: false));
		Assert.Equal(SkiaSemanticAction.ScrollLeft, UiaMapping.ScrollAction(UiaScrollAmount.SmallDecrement, horizontal: true));
		Assert.Null(UiaMapping.ScrollAction(UiaScrollAmount.NoAmount, horizontal: true));
	}
}

/// <summary>ITextRangeProvider's movement, over the core's own text boundaries.</summary>
public class UiaTextNavigationTests
{
	sealed class Plain(string value) : IUiaText
	{
		public string Text { get; } = value;

		public (int Start, int End) Boundary(int offset, SkiaTextGranularity unit) => SkiaTextNavigation.Boundary(Text, offset, unit);
	}

	static readonly Plain Words = new("Hello brave world");

	[Fact]
	public void ExpandsToTheEnclosingUnit()
	{
		Assert.Equal((6, 12), UiaTextNavigation.ExpandToEnclosingUnit(Words, 8, 8, UiaTextUnit.Word));
		Assert.Equal((8, 9), UiaTextNavigation.ExpandToEnclosingUnit(Words, 8, 8, UiaTextUnit.Character));
		Assert.Equal((0, 17), UiaTextNavigation.ExpandToEnclosingUnit(Words, 8, 8, UiaTextUnit.Document));
		Assert.Equal((0, 17), UiaTextNavigation.ExpandToEnclosingUnit(Words, 8, 8, UiaTextUnit.Format));
		// A caret at the very end reads the last unit.
		Assert.Equal((12, 17), UiaTextNavigation.ExpandToEnclosingUnit(Words, 17, 17, UiaTextUnit.Word));
	}

	[Fact]
	public void MovesARangeByWholeUnits()
	{
		int start = 0, end = 5;
		Assert.Equal(1, UiaTextNavigation.Move(Words, ref start, ref end, UiaTextUnit.Word, 1));
		Assert.Equal((6, 12), (start, end));
		Assert.Equal(1, UiaTextNavigation.Move(Words, ref start, ref end, UiaTextUnit.Word, 5));
		Assert.Equal((12, 17), (start, end));
		Assert.Equal(-2, UiaTextNavigation.Move(Words, ref start, ref end, UiaTextUnit.Word, -3));
		Assert.Equal((0, 6), (start, end));
		Assert.Equal(0, UiaTextNavigation.Move(Words, ref start, ref end, UiaTextUnit.Word, -1));
		Assert.Equal((0, 6), (start, end));
	}

	[Fact]
	public void MovesACaretToTheEndButNoFurther()
	{
		int start = 15, end = 15;
		Assert.Equal(2, UiaTextNavigation.Move(Words, ref start, ref end, UiaTextUnit.Character, 5));
		Assert.Equal((17, 17), (start, end));
		Assert.Equal(-1, UiaTextNavigation.Move(Words, ref start, ref end, UiaTextUnit.Character, -1));
		Assert.Equal((16, 16), (start, end));
	}

	[Fact]
	public void CharactersAreGraphemes()
	{
		var flags = new Plain("a🇨🇦b");
		int start = 1, end = 1;
		Assert.Equal(1, UiaTextNavigation.Move(flags, ref start, ref end, UiaTextUnit.Character, 1));
		Assert.Equal(5, start);
	}

	[Fact]
	public void MovesOneEndpoint()
	{
		int start = 0, end = 0;
		Assert.Equal(2, UiaTextNavigation.MoveEndpointByUnit(Words, ref start, ref end, moveStart: false, UiaTextUnit.Word, 2));
		Assert.Equal((0, 12), (start, end));
		// The start passing the end drags the end along.
		Assert.Equal(3, UiaTextNavigation.MoveEndpointByUnit(Words, ref start, ref end, moveStart: true, UiaTextUnit.Word, 3));
		Assert.Equal((17, 17), (start, end));
		Assert.Equal(-1, UiaTextNavigation.MoveEndpointByUnit(Words, ref start, ref end, moveStart: false, UiaTextUnit.Character, -1));
		Assert.Equal((16, 16), (start, end));
	}

	[Fact]
	public void ParagraphsAndEmptyText()
	{
		var lines = new Plain("one\ntwo\nthree");
		Assert.Equal((4, 8), UiaTextNavigation.ExpandToEnclosingUnit(lines, 5, 5, UiaTextUnit.Paragraph));
		var empty = new Plain("");
		int start = 0, end = 0;
		Assert.Equal(0, UiaTextNavigation.Move(empty, ref start, ref end, UiaTextUnit.Character, 1));
		Assert.Equal((0, 0), UiaTextNavigation.ExpandToEnclosingUnit(empty, 0, 0, UiaTextUnit.Word));
	}
}
