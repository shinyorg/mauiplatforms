using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Platform.Maui.Impeller.Tests.Accessibility;

/// <summary>The monitor's change records on hand-built scenes (no MAUI app needed).</summary>
[Collection("Impeller app")]
public class MonitorTests
{
	sealed class Scene
	{
		public readonly ImpellerRoot Root;
		public readonly ImpellerView Content = new();
		public readonly ImpellerSemanticsMonitor Monitor;

		public Scene()
		{
			var host = new TestWindowHost(400, 600);
			Root = new ImpellerRoot(host);
			host.Attach(Root);
			Root.OnHostResized();
			Root.SetContent(Content, null);
			Monitor = new ImpellerSemanticsMonitor(Root, new ImpellerSemanticsOptions());
		}

		public T Add<T>(T view, double y, double height = 40) where T : ImpellerView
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

		public ImpellerSemanticChanges Changes()
		{
			Root.UpdateLayout();
			return Monitor.Flush() ?? new ImpellerSemanticChanges();
		}

		public string Id(ImpellerView view) => ImpellerAccessibility.IdOf(view);
	}

	static ImpellerLabelView Label(string text)
	{
		var label = new ImpellerLabelView();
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
		Assert.True(change!.Value.Kind.HasFlag(ImpellerSemanticChangeKind.Name));
		Assert.False(change.Value.Kind.HasFlag(ImpellerSemanticChangeKind.LiveRegion));
		Assert.Equal("After", change.Value.Node.Label);
	}

	[Fact]
	public void LiveRegionChangesAreFlagged()
	{
		var scene = new Scene();
		var label = scene.Add(Label("Status: idle"), 0);
		label.Semantics.LiveSetting = ImpellerLiveSetting.Assertive;
		scene.Baseline();
		label.SetText("Status: saved", new TextStyle());
		var change = scene.Changes().Of(scene.Id(label))!.Value;
		Assert.True(change.Kind.HasFlag(ImpellerSemanticChangeKind.LiveRegion));
		Assert.Equal(ImpellerLiveSetting.Assertive, change.Node.LiveSetting);
	}

	[Fact]
	public void CheckedIsAStateChange()
	{
		var scene = new Scene();
		var box = scene.Add(new ImpellerCheckBoxView { IsChecked = false }, 0);
		box.Semantics.Description = "Accept";
		scene.Baseline();
		box.IsChecked = true;
		var changes = scene.Changes();
		var change = changes.Of(scene.Id(box))!.Value;
		Assert.True(change.Kind.HasFlag(ImpellerSemanticChangeKind.State));
		Assert.Contains(change.Node, changes.ValueChanged);
		Assert.Empty(changes.Added);
		Assert.Empty(changes.ChildrenChanged);
	}

	[Fact]
	public void AddedAndRemovedItemsChangeTheirParentsChildren()
	{
		var scene = new Scene();
		var group = scene.Add(new ImpellerView(), 0, 200);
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
		var a = scene.Add(new ImpellerButtonView { Text = "A" }, 0);
		var b = scene.Add(new ImpellerButtonView { Text = "B" }, 50);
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
		var field = scene.Add(new ImpellerTextBoxView { Text = "Hello world" }, 0);
		scene.Baseline();
		field.Text = "Hello brave world";
		var change = scene.Changes().Of(scene.Id(field))!.Value;
		Assert.True(change.Kind.HasFlag(ImpellerSemanticChangeKind.Value));
		Assert.Equal(new ImpellerTextChange(6, 0, 6, "Hello world"), change.Text);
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
		scene.Add(new ImpellerButtonView { Text = "Behind" }, 0);
		scene.Baseline();
		ImpellerDialog.Show(scene.Root, "Delete draft?", "It can't be undone.", [("Cancel", false), ("Delete", true)], null, _ => { });
		var changes = scene.Changes();
		Assert.NotNull(changes.Screen);
		Assert.True(changes.Screen!.Opened);
		Assert.Equal("Delete draft?", changes.Screen.Title);
		var nodes = scene.Monitor.Nodes;
		var dialog = nodes[0];
		Assert.Equal(ImpellerSemanticRole.Dialog, dialog.Role);
		Assert.True(dialog.IsModal);
		Assert.DoesNotContain(nodes, n => n.Label == "Behind");
		Assert.All(nodes.Skip(1), n => Assert.Equal(dialog.Id, n.ParentId));

		scene.Root.OnKeyDown("Escape", ImpellerKeyModifiers.None);
		changes = scene.Changes();
		Assert.False(changes.Screen!.Opened);
		Assert.Contains(scene.Monitor.Nodes, n => n.Label == "Behind");
	}

	[Fact]
	public void AnnouncementsGoThroughTheMonitor()
	{
		var scene = new Scene();
		Assert.False(scene.Root.Announce("Saved"), "nobody listens yet");
		ImpellerSemanticRequest? seen = null;
		scene.Monitor.Requested += (_, r) =>
		{
			seen = r;
			r.Handled = true;
		};
		Assert.True(scene.Root.Announce("Saved", ImpellerLiveSetting.Assertive));
		Assert.Equal(ImpellerSemanticRequestKind.Announce, seen!.Kind);
		Assert.Equal("Saved", seen.Text);
		Assert.Equal(ImpellerLiveSetting.Assertive, seen.Politeness);
	}

	[Fact]
	public void SemanticFocusResolvesToTheNearestNodeInTheTree()
	{
		var scene = new Scene();
		var group = scene.Add(new ImpellerView(), 0, 100);
		group.Semantics.ActivatesOnTap = true;
		var inside = Label("Inside a tap card");
		group.Add(inside);
		inside.Frame = new Rect(0, 0, 100, 20);
		ImpellerSemanticRequest? seen = null;
		scene.Monitor.Requested += (_, r) => seen = r;
		scene.Root.RequestSemanticFocus(inside);
		Assert.Equal(ImpellerSemanticRequestKind.MoveAccessibilityFocus, seen!.Kind);
		Assert.Equal(scene.Id(group), seen.NodeId);
		Assert.Equal("Inside a tap card", seen.Node!.Label);
	}

	[Fact]
	public void ChildrenOfAndHitTest()
	{
		var scene = new Scene();
		var group = scene.Add(new ImpellerView(), 0, 200);
		group.Semantics.Description = "Card";
		var button = new ImpellerButtonView { Text = "Go" };
		group.Add(button);
		button.Frame = new Rect(10, 10, 80, 30);
		scene.Root.UpdateLayout();
		Assert.Equal([scene.Id(button)], scene.Monitor.ChildrenOf(scene.Id(group)).Select(n => n.Id));
		Assert.Equal(scene.Id(group), scene.Monitor.ChildrenOf(null).Single().Id);
		Assert.Equal(scene.Id(button), scene.Monitor.HitTest(new Point(20, 20))?.Id);
	}
}
