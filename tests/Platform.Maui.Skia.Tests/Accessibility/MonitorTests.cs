using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Text;

namespace Platform.Maui.Skia.Tests.Accessibility;

/// <summary>The monitor's change records on hand-built scenes (no MAUI app needed).</summary>
[Collection("Skia app")]
public class MonitorTests
{
	sealed class Scene
	{
		public readonly SkiaRoot Root;
		public readonly SkiaView Content = new();
		public readonly SkiaSemanticsMonitor Monitor;

		public Scene()
		{
			var host = new TestWindowHost(400, 600);
			Root = new SkiaRoot(host);
			host.Attach(Root);
			Root.OnHostResized();
			Root.SetContent(Content, null);
			Monitor = new SkiaSemanticsMonitor(Root, new SkiaSemanticsOptions());
		}

		public T Add<T>(T view, double y, double height = 40) where T : SkiaView
		{
			Content.Add(view);
			view.Frame = new Rect(0, y, 300, height);
			return view;
		}

		/// <summary>Reads the tree as the bridge last saw it (the baseline).</summary>
		public void Baseline()
		{
			Root.UpdateLayout();
			Monitor.Flush();
		}

		public SkiaSemanticChanges Changes()
		{
			Root.UpdateLayout();
			return Monitor.Flush() ?? new SkiaSemanticChanges();
		}

		public string Id(SkiaView view) => SkiaAccessibility.IdOf(view);
	}

	static SkiaLabelView Label(string text)
	{
		var label = new SkiaLabelView();
		label.SetText(text, new TextStyle());
		return label;
	}

	[Fact]
	public void LabelChangeIsANameChange()
	{
		var scene = new Scene();
		var label = scene.Add(Label("Before"), 0);
		scene.Baseline();
		label.SetText("After", new TextStyle());
		var change = scene.Changes().Of(scene.Id(label));
		Assert.NotNull(change);
		Assert.True(change!.Value.Kind.HasFlag(SkiaSemanticChangeKind.Name));
		Assert.False(change.Value.Kind.HasFlag(SkiaSemanticChangeKind.LiveRegion));
		Assert.Equal("After", change.Value.Node.Label);
	}

	[Fact]
	public void LiveRegionChangesAreFlagged()
	{
		var scene = new Scene();
		var label = scene.Add(Label("Status: idle"), 0);
		label.Semantics.LiveSetting = SkiaLiveSetting.Assertive;
		scene.Baseline();
		label.SetText("Status: saved", new TextStyle());
		var change = scene.Changes().Of(scene.Id(label))!.Value;
		Assert.True(change.Kind.HasFlag(SkiaSemanticChangeKind.LiveRegion));
		Assert.Equal(SkiaLiveSetting.Assertive, change.Node.LiveSetting);
	}

	[Fact]
	public void CheckedIsAStateChange()
	{
		var scene = new Scene();
		var box = scene.Add(new SkiaCheckBoxView { IsChecked = false }, 0);
		box.Semantics.Description = "Accept";
		scene.Baseline();
		box.IsChecked = true;
		var changes = scene.Changes();
		var change = changes.Of(scene.Id(box))!.Value;
		Assert.True(change.Kind.HasFlag(SkiaSemanticChangeKind.State));
		Assert.Contains(change.Node, changes.ValueChanged);
		Assert.Empty(changes.Added);
		Assert.Empty(changes.ChildrenChanged);
	}

	[Fact]
	public void AddedAndRemovedItemsChangeTheirParentsChildren()
	{
		var scene = new Scene();
		var group = scene.Add(new SkiaView(), 0, 200);
		group.Semantics.Description = "Card";
		var first = Label("One");
		group.Add(first);
		first.Frame = new Rect(0, 0, 100, 20);
		scene.Baseline();
		var second = Label("Two");
		group.Add(second);
		second.Frame = new Rect(0, 30, 100, 20);
		var changes = scene.Changes();
		Assert.Equal([scene.Id(second)], changes.Added);
		Assert.Equal([scene.Id(group)], changes.ChildrenChanged);
		Assert.True(changes.StructureChanged);

		group.Remove(first);
		changes = scene.Changes();
		Assert.Equal([scene.Id(first)], changes.Removed);
		Assert.Equal([scene.Id(group)], changes.ChildrenChanged);
	}

	[Fact]
	public void FocusMoves()
	{
		var scene = new Scene();
		var a = scene.Add(new SkiaButtonView { Text = "A" }, 0);
		var b = scene.Add(new SkiaButtonView { Text = "B" }, 50);
		scene.Baseline();
		scene.Root.Focus(b);
		var changes = scene.Changes();
		Assert.True(changes.FocusMoved);
		Assert.Equal(scene.Id(b), changes.FocusMovedTo?.Id);
		Assert.False(changes.StructureChanged);
		_ = a;
	}

	[Fact]
	public void TextEditsCarryTheEdit()
	{
		var scene = new Scene();
		var field = scene.Add(new SkiaTextBoxView { Text = "Hello world" }, 0);
		scene.Baseline();
		field.Text = "Hello brave world";
		var change = scene.Changes().Of(scene.Id(field))!.Value;
		Assert.True(change.Kind.HasFlag(SkiaSemanticChangeKind.Value));
		Assert.Equal(new SkiaTextChange(6, 0, 6, "Hello world"), change.Text);
	}

	[Fact]
	public void BoundsOnlyChanges()
	{
		var scene = new Scene();
		var label = scene.Add(Label("Moving"), 0);
		scene.Baseline();
		label.Frame = new Rect(0, 100, 300, 40);
		var changes = scene.Changes();
		Assert.True(changes.BoundsOnly);
		Assert.True(changes.BoundsChanged);
	}

	[Fact]
	public void DialogIsAScreenChangeWithItsTitle()
	{
		var scene = new Scene();
		scene.Add(new SkiaButtonView { Text = "Behind" }, 0);
		scene.Baseline();
		SkiaDialog.Show(scene.Root, "Delete draft?", "It can't be undone.", [("Cancel", false), ("Delete", true)], null, _ => { });
		var changes = scene.Changes();
		Assert.NotNull(changes.Screen);
		Assert.True(changes.Screen!.Opened);
		Assert.Equal("Delete draft?", changes.Screen.Title);
		var nodes = scene.Monitor.Nodes;
		var dialog = nodes[0];
		Assert.Equal(SkiaSemanticRole.Dialog, dialog.Role);
		Assert.True(dialog.IsModal);
		Assert.DoesNotContain(nodes, n => n.Label == "Behind");
		Assert.All(nodes.Skip(1), n => Assert.Equal(dialog.Id, n.ParentId));

		scene.Root.OnKeyDown("Escape", SkiaKeyModifiers.None);
		changes = scene.Changes();
		Assert.False(changes.Screen!.Opened);
		Assert.Contains(scene.Monitor.Nodes, n => n.Label == "Behind");
	}

	[Fact]
	public void AnnouncementsGoThroughTheMonitor()
	{
		var scene = new Scene();
		Assert.False(scene.Root.Announce("Saved"), "nobody listens yet");
		SkiaSemanticRequest? seen = null;
		scene.Monitor.Requested += (_, r) =>
		{
			seen = r;
			r.Handled = true;
		};
		Assert.True(scene.Root.Announce("Saved", SkiaLiveSetting.Assertive));
		Assert.Equal(SkiaSemanticRequestKind.Announce, seen!.Kind);
		Assert.Equal("Saved", seen.Text);
		Assert.Equal(SkiaLiveSetting.Assertive, seen.Politeness);
	}

	[Fact]
	public void SemanticFocusResolvesToTheNearestNodeInTheTree()
	{
		var scene = new Scene();
		var group = scene.Add(new SkiaView(), 0, 100);
		group.Semantics.ActivatesOnTap = true;
		var inside = Label("Inside a tap card");
		group.Add(inside);
		inside.Frame = new Rect(0, 0, 100, 20);
		SkiaSemanticRequest? seen = null;
		scene.Monitor.Requested += (_, r) => seen = r;
		scene.Root.RequestSemanticFocus(inside);
		Assert.Equal(SkiaSemanticRequestKind.MoveAccessibilityFocus, seen!.Kind);
		Assert.Equal(scene.Id(group), seen.NodeId);
		Assert.Equal("Inside a tap card", seen.Node!.Label);
	}

	[Fact]
	public void ChildrenOfAndHitTest()
	{
		var scene = new Scene();
		var group = scene.Add(new SkiaView(), 0, 200);
		group.Semantics.Description = "Card";
		var button = new SkiaButtonView { Text = "Go" };
		group.Add(button);
		button.Frame = new Rect(10, 10, 80, 30);
		scene.Root.UpdateLayout();
		Assert.Equal([scene.Id(button)], scene.Monitor.ChildrenOf(scene.Id(group)).Select(n => n.Id));
		Assert.Equal(scene.Id(group), scene.Monitor.ChildrenOf(null).Single().Id);
		Assert.Equal(scene.Id(button), scene.Monitor.HitTest(new Point(20, 20))?.Id);
	}
}
