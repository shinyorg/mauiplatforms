using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Platform.Maui.Skia.Tests.Accessibility;

namespace Platform.Maui.Skia.Tests.Text;

/// <summary>The return key a field asks for (MAUI's ReturnType), and Return on a Next field moving to the next text field.</summary>
public class ReturnKeyTests
{
	static (SkiaRoot Root, TestWindowHost Host, SkiaView Content) Scene()
	{
		var host = new TestWindowHost(400, 600);
		var root = new SkiaRoot(host);
		host.Attach(root);
		root.OnHostResized();
		var content = new SkiaView();
		root.SetContent(content, null);
		return (root, host, content);
	}

	static T Add<T>(SkiaView parent, T view, double y) where T : SkiaView
	{
		parent.Add(view);
		view.Frame = new Rect(0, y, 200, 30);
		return view;
	}

	[Fact]
	public void TheHostIsToldTheReturnKey()
	{
		var (root, host, content) = Scene();
		var field = Add(content, new SkiaTextBoxView { ReturnType = ReturnType.Search }, 0);
		root.UpdateLayout();
		root.Focus(field);
		Assert.Equal(ReturnType.Search, host.TextInput!.ReturnType);
		field.ReturnType = ReturnType.Send;
		Assert.Equal(ReturnType.Send, host.TextInput!.ReturnType);
	}

	[Fact]
	public void ReturnOnANextFieldCompletesAndMovesToTheNextTextField()
	{
		var (root, _, content) = Scene();
		var user = Add(content, new SkiaTextBoxView { ReturnType = ReturnType.Next }, 0);
		Add(content, new SkiaButtonView { Text = "Forgot password?" }, 40);
		var password = Add(content, new SkiaTextBoxView { IsPassword = true, ReturnType = ReturnType.Go }, 80);
		root.UpdateLayout();
		var completed = 0;
		user.Completed += (_, _) => completed++;
		root.Focus(user);
		root.OnKeyDown("Enter", SkiaKeyModifiers.None);
		Assert.Equal(1, completed);
		Assert.Same(password, root.FocusedView);
	}

	[Fact]
	public void ReturnOnTheLastNextFieldKeepsFocus()
	{
		var (root, _, content) = Scene();
		var only = Add(content, new SkiaTextBoxView { ReturnType = ReturnType.Next }, 0);
		root.UpdateLayout();
		root.Focus(only);
		root.OnKeyDown("Enter", SkiaKeyModifiers.None);
		Assert.Same(only, root.FocusedView);
	}

	[Fact]
	public void ReturnOnADoneFieldStays()
	{
		var (root, _, content) = Scene();
		var first = Add(content, new SkiaTextBoxView { ReturnType = ReturnType.Done }, 0);
		Add(content, new SkiaTextBoxView(), 40);
		root.UpdateLayout();
		root.Focus(first);
		root.OnKeyDown("Enter", SkiaKeyModifiers.None);
		Assert.Same(first, root.FocusedView);
	}

	[Fact]
	public void NextFollowsTheTabOrder()
	{
		var (root, _, content) = Scene();
		var second = Add(content, new SkiaTextBoxView { TabIndex = 2 }, 0);
		var first = Add(content, new SkiaTextBoxView { ReturnType = ReturnType.Next, TabIndex = 1 }, 40);
		root.UpdateLayout();
		root.Focus(first);
		root.OnKeyDown("Enter", SkiaKeyModifiers.None);
		Assert.Same(second, root.FocusedView);
	}
}
