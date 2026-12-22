using Microsoft.Maui.Platform.Skia;
using SampleGallery.Pages;

namespace Platform.Maui.Skia.Tests.Accessibility;

/// <summary>
/// The conformance page (samples/SampleGallery/Pages/AccessibilityConformancePage.cs, compiled in here as
/// it is) read by the core into its normalized tree, compared with tests/a11y/conformance.expected.json. Set
/// UPDATE_A11Y_GOLDEN=1 to rewrite the golden file after an intended change (and review the diff).
/// </summary>
[Collection("Skia app")]
public class ConformanceTreeTests
{
	static readonly string GoldenPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "a11y", "conformance.expected.json"));

	static (SkiaRoot Root, IReadOnlyList<SkiaSemanticNode> Nodes) Read()
	{
		var root = TestSkiaApplication.Instance.Open(() => new AccessibilityConformancePage());
		return (root, SkiaAccessibility.Collect(root, new SkiaSemanticsOptions(IncludeScrollContainers: false, IncludeOffscreen: true)));
	}

	static SkiaSemanticNode ById(IReadOnlyList<SkiaSemanticNode> nodes, string automationId)
		=> nodes.Single(n => n.AutomationId == automationId && n.VirtualIndex < 0);

	[Fact]
	public void TreeMatchesGoldenFile()
	{
		var (root, _) = Read();
		var actual = SkiaAccessibility.DumpTree(root);
		if (Environment.GetEnvironmentVariable("UPDATE_A11Y_GOLDEN") == "1")
		{
			Directory.CreateDirectory(Path.GetDirectoryName(GoldenPath)!);
			File.WriteAllText(GoldenPath, actual);
		}
		Assert.True(File.Exists(GoldenPath), $"Golden file missing: {GoldenPath} (run with UPDATE_A11Y_GOLDEN=1 to create it)");
		var expected = File.ReadAllText(GoldenPath).Replace("\r\n", "\n");
		if (expected != actual)
			File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "conformance.actual.json"), actual);
		Assert.Equal(expected, actual);
	}

	[Fact]
	public void ListCountsComeFromTheItemsSource()
	{
		var (_, nodes) = Read();
		var list = ById(nodes, "conf-list");
		Assert.Equal(SkiaSemanticRole.List, list.Role);
		Assert.Equal(new SkiaSemanticCollection(200, 200, 1, SkiaSemanticSelectionMode.Single), list.Collection);
		var items = nodes.Where(n => n.ParentId == list.Id).ToList();
		Assert.NotEmpty(items);
		Assert.True(items.Count < 200, "only realized items are nodes");
		Assert.All(items, i => Assert.Equal(SkiaSemanticRole.ListItem, i.Role));
		Assert.Equal("Item 1", items[0].Label);
		Assert.Equal(new SkiaSemanticCollectionItem(0, 200), items[0].CollectionItem);
		Assert.True(items[0].Capabilities.HasFlag(SkiaSemanticCapabilities.Activate));
		Assert.Equal(false, items[0].Selected);
	}

	[Fact]
	public void NestingKeepsListsAndTheirItems()
	{
		var (_, nodes) = Read();
		var nested = SkiaAccessibility.Nest(nodes);
		var list = ById(nodes, "conf-list");
		var listEntry = nested.Single(n => n.Node.Id == list.Id);
		Assert.True(listEntry.HasChildren);
		var items = nested.Where(n => n.ParentId == list.Id).ToList();
		Assert.NotEmpty(items);
		Assert.All(items, i => Assert.Equal(SkiaSemanticRole.ListItem, i.Node.Role));
		// Containers that only structure the tree are gone, and every parent named is in the result, before its items.
		Assert.DoesNotContain(nested, n => n.Node.Role is SkiaSemanticRole.Group or SkiaSemanticRole.ScrollView && SkiaAccessibility.IsStructural(n.Node));
		var seen = new HashSet<string>();
		foreach (var entry in nested)
		{
			Assert.True(entry.ParentId is null || seen.Contains(entry.ParentId), $"{entry.Node.Id} comes after its parent");
			seen.Add(entry.Node.Id);
		}
		// The tap view holding a button keeps it.
		var group = ById(nodes, "conf-tap-group");
		Assert.Contains(nested, n => n.ParentId == group.Id && n.Node.AutomationId == "conf-tap-group-pay");
	}

	[Fact]
	public void GridItemsHaveRowsAndColumns()
	{
		var (_, nodes) = Read();
		var grid = ById(nodes, "conf-grid");
		Assert.Equal(SkiaSemanticRole.Grid, grid.Role);
		Assert.Equal(12, grid.Collection!.Value.ItemCount);
		Assert.Equal(4, grid.Collection!.Value.RowCount);
		Assert.Equal(3, grid.Collection!.Value.ColumnCount);
		var fifth = nodes.Single(n => n.ParentId == grid.Id && n.Label == "Photo 5");
		Assert.Equal(SkiaSemanticRole.Cell, fifth.Role);
		Assert.Equal(new SkiaSemanticCollectionItem(4, 12, 1, 1), fifth.CollectionItem);
	}

	[Fact]
	public void TapOnlyCardReadsAsOneButtonWithItsTexts()
	{
		var (root, nodes) = Read();
		var card = ById(nodes, "conf-tap-card");
		Assert.Equal(SkiaSemanticRole.Button, card.Role);
		Assert.Equal("Order #1042, Shipped today", card.Label);
		Assert.DoesNotContain(nodes, n => n.ParentId == card.Id);
		Assert.True(card.IsFocusable);
		Assert.True(SkiaAccessibility.Perform(root, card.Id, SkiaSemanticAction.Activate));
		Assert.Equal("Card tapped 1", ById(SkiaAccessibility.Collect(root, includeScrollContainers: false, includeOffscreen: true), "conf-status").Label);
	}

	[Fact]
	public void TapViewWithAControlInsideStaysAGroupThatActivates()
	{
		var (_, nodes) = Read();
		var group = ById(nodes, "conf-tap-group");
		Assert.Equal(SkiaSemanticRole.Group, group.Role);
		Assert.True(group.Capabilities.HasFlag(SkiaSemanticCapabilities.Activate));
		Assert.Contains(nodes, n => n.ParentId == group.Id && n.AutomationId == "conf-tap-group-pay");
	}

	[Fact]
	public void SwipeItemsAndContextMenuAreCustomActions()
	{
		var (root, nodes) = Read();
		var swipe = ById(nodes, "conf-swipe");
		Assert.Equal(["Archive", "Delete"], swipe.CustomActions.Select(a => a.Label));
		Assert.Equal("Message from Ada", swipe.Label);
		var more = ById(nodes, "conf-context");
		Assert.Equal(["Copy", "Share"], more.CustomActions.Select(a => a.Label));
		Assert.True(more.Capabilities.HasFlag(SkiaSemanticCapabilities.ShowMenu));
		Assert.True(SkiaAccessibility.PerformCustomAction(root, swipe.Id, 1));
		Assert.False(SkiaAccessibility.PerformCustomAction(root, swipe.Id, 5));
	}

	[Fact]
	public void StatesAndValues()
	{
		var (_, nodes) = Read();
		Assert.Equal(true, ById(nodes, "conf-checkbox").Checked);
		Assert.False(ById(nodes, "conf-disabled").Enabled);
		Assert.Equal(new SkiaSemanticRange(0, 50, 10, 5), ById(nodes, "conf-stepper").Range);
		Assert.True(ById(nodes, "conf-busy").IsBusy);
		var picker = ById(nodes, "conf-picker");
		Assert.Equal(SkiaSemanticRole.ComboBox, picker.Role);
		Assert.Equal(false, picker.Expanded);
		Assert.Equal("Plan", picker.Label);
		Assert.Equal("Pro", picker.Value);
		Assert.Equal(false, ById(nodes, "conf-expander").Expanded);
		var required = ById(nodes, "conf-required");
		Assert.True(required.IsRequired);
		Assert.Equal("Enter an email address", required.ErrorText);
		Assert.True(ById(nodes, "conf-readonly").IsReadOnly);
		Assert.True(ById(nodes, "conf-password").IsPassword);
		Assert.Null(ById(nodes, "conf-password").Value);
		Assert.Equal(SkiaLiveSetting.Polite, ById(nodes, "conf-status").LiveSetting);
		Assert.Equal(SkiaLandmark.Search, ById(nodes, "conf-search").Landmark);
	}

	[Fact]
	public void RadioButtonsKnowTheirPlaceInTheGroup()
	{
		var (_, nodes) = Read();
		Assert.Equal(new SkiaSemanticCollectionItem(1, 3), ById(nodes, "conf-radio-medium").CollectionItem);
		Assert.Equal(true, ById(nodes, "conf-radio-medium").Checked);
	}

	[Fact]
	public void NamesFromDescriptionLabeledByAndLegacyProperties()
	{
		var (_, nodes) = Read();
		var email = ById(nodes, "conf-email");
		Assert.Equal("Email address", email.Label);
		Assert.Equal(ById(nodes, "conf-email-caption").Id, email.LabeledById);
		Assert.Equal("Refresh", ById(nodes, "conf-legacy").Label);
		Assert.Equal("Reloads the list", ById(nodes, "conf-legacy").Hint);
		Assert.Equal("Search the docs", ById(nodes, "conf-entry-placeholder").Label);
		Assert.DoesNotContain(nodes, n => n.AutomationId is "conf-hidden" or "conf-excluded" or "conf-image-decorative");
		Assert.DoesNotContain(nodes, n => n.Label == "Excluded button");
		Assert.Equal("Company logo", ById(nodes, "conf-image").Label);
		Assert.Equal(3, ById(nodes, "conf-h3").HeadingLevel);
	}

	[Fact]
	public void OffscreenContentIsReadWithIncludeOffscreen()
	{
		var (root, nodes) = Read();
		Assert.True(ById(nodes, "conf-offscreen").IsOffscreen);
		var onScreenOnly = SkiaAccessibility.Collect(root, includeScrollContainers: false, includeOffscreen: false);
		Assert.DoesNotContain(onScreenOnly, n => n.AutomationId == "conf-offscreen");
	}

	[Fact]
	public void LabelTextCanBeReadByWordAndLine()
	{
		var (root, nodes) = Read();
		var label = ById(nodes, "conf-long-label");
		var text = SkiaAccessibility.Text(root, label.Id);
		Assert.NotNull(text);
		Assert.True(text!.SemanticLineCount > 1);
		Assert.Equal((0, 2), text.GetBoundary(0, SkiaTextGranularity.Word));
		var (lineStart, lineEnd) = text.GetBoundary(0, SkiaTextGranularity.Line);
		Assert.Equal(0, lineStart);
		Assert.True(lineEnd > 0 && lineEnd < text.SemanticTextValue.Length);
		Assert.True(text.GetRangeRects(0, text.SemanticTextValue.Length).Length > 1);
	}
}
