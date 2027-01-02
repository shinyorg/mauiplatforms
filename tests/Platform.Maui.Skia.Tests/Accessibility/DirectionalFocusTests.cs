using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;

namespace Platform.Maui.Skia.Tests.Accessibility;

/// <summary>
/// SkiaRoot.MoveFocus(direction): focus moved by a directional remote or pad (the tvOS host's Siri Remote). Only hosts
/// call it: the arrow keys keep their meaning.
/// </summary>
[Collection("Skia app")]
public class DirectionalFocusTests
{
	static (SkiaRoot Root, SkiaView Content) Scene()
	{
		var host = new TestWindowHost(600, 600);
		var root = new SkiaRoot(host);
		host.Attach(root);
		root.OnHostResized();
		var content = new SkiaView();
		root.SetContent(content, null);
		return (root, content);
	}

	static SkiaButtonView Button(SkiaView parent, string text, Rect frame)
	{
		var button = new SkiaButtonView { Text = text };
		parent.Add(button);
		button.Frame = frame;
		return button;
	}

	static string Move(SkiaRoot root, SkiaFocusDirection direction)
	{
		root.MoveFocus(direction);
		return (root.FocusedView as SkiaButtonView)?.Text ?? "(none)";
	}

	/// <summary>A 3×3 grid of buttons, named by row and column ("11" is the middle).</summary>
	static SkiaButtonView[,] Grid(SkiaView content)
	{
		var grid = new SkiaButtonView[3, 3];
		for (var row = 0; row < 3; row++)
		{
			for (var column = 0; column < 3; column++)
				grid[row, column] = Button(content, $"{row}{column}", new Rect(column * 150, row * 100, 100, 50));
		}
		return grid;
	}

	[Fact]
	public void WithNothingFocusedTheFirstInTabOrderGetsFocus()
	{
		var (root, content) = Scene();
		Grid(content);
		root.UpdateLayout();
		Assert.Equal("00", Move(root, SkiaFocusDirection.Down));
		Assert.True(root.ShowFocusRings);
	}

	[Fact]
	public void MovesToTheNeighbourInLineInEachDirection()
	{
		var (root, content) = Scene();
		var grid = Grid(content);
		root.UpdateLayout();
		root.Focus(grid[1, 1]);
		Assert.Equal("12", Move(root, SkiaFocusDirection.Right));
		Assert.Equal("02", Move(root, SkiaFocusDirection.Up));
		Assert.Equal("01", Move(root, SkiaFocusDirection.Left));
		Assert.Equal("11", Move(root, SkiaFocusDirection.Down));
	}

	[Fact]
	public void StaysPutAtTheEdge()
	{
		var (root, content) = Scene();
		var grid = Grid(content);
		root.UpdateLayout();
		root.Focus(grid[0, 0]);
		Assert.False(root.MoveFocus(SkiaFocusDirection.Up));
		Assert.False(root.MoveFocus(SkiaFocusDirection.Left));
		Assert.Same(grid[0, 0], root.FocusedView);
	}

	[Fact]
	public void PrefersAViewInLineOverANearerOneOffToTheSide()
	{
		var (root, content) = Scene();
		var from = Button(content, "From", new Rect(0, 0, 100, 50));
		// Nearer, but below and to the right of the row.
		Button(content, "Diagonal", new Rect(120, 80, 100, 50));
		// Further, but in the same row.
		Button(content, "InLine", new Rect(300, 0, 100, 50));
		root.UpdateLayout();
		root.Focus(from);
		Assert.Equal("InLine", Move(root, SkiaFocusDirection.Right));
	}

	[Fact]
	public void SkipsDisabledAndNonTabStops()
	{
		var (root, content) = Scene();
		var from = Button(content, "From", new Rect(0, 0, 100, 50));
		var disabled = Button(content, "Disabled", new Rect(150, 0, 100, 50));
		disabled.IsEnabled = false;
		var notStop = Button(content, "NotStop", new Rect(300, 0, 100, 50));
		notStop.IsTabStop = false;
		Button(content, "Next", new Rect(450, 0, 100, 50));
		root.UpdateLayout();
		root.Focus(from);
		Assert.Equal("Next", Move(root, SkiaFocusDirection.Right));
	}

	[Fact]
	public void NothingIsBesideAFullWidthRow()
	{
		// A list row across the page: the control above and to the right is Up, not Right.
		var (root, content) = Scene();
		Button(content, "AboveRight", new Rect(400, 0, 100, 50));
		var row = Button(content, "Row", new Rect(0, 100, 600, 50));
		root.UpdateLayout();
		root.Focus(row);
		Assert.False(root.MoveFocus(SkiaFocusDirection.Right));
		Assert.Equal("AboveRight", Move(root, SkiaFocusDirection.Up));
	}

	[Fact]
	public void ArrowKeysDontMoveFocusBetweenButtons()
	{
		// MoveFocus is for hosts to call: an arrow key on a focused button still does nothing, as before.
		var (root, content) = Scene();
		var grid = Grid(content);
		root.UpdateLayout();
		root.Focus(grid[1, 1]);
		Assert.False(root.OnKeyDown("ArrowRight", SkiaKeyModifiers.None));
		Assert.Same(grid[1, 1], root.FocusedView);
	}
}
