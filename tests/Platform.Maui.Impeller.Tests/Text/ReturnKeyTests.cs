using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Text;

/// <summary>The return key a field asks for (MAUI's ReturnType), and Return on a Next field moving to the next text field.</summary>
public class ReturnKeyTests
{
	static (ImpellerRoot Root, TestWindowHost Host, ImpellerView Content) Scene()
	{
		// Text fields lay out their text: the test font is the fallback.
		_ = TestFonts.OpenSansFace;
		var host = new TestWindowHost(400, 600);
		var root = new ImpellerRoot(host);
		host.Attach(root);
		root.OnHostResized();
		var content = new ImpellerView();
		root.SetContent(content, null);
		return (root, host, content);
	}

	static T Add<T>(ImpellerView parent, T view, double y) where T : ImpellerView
	{
		parent.Add(view);
		view.Frame = new Rect(0, y, 200, 30);
		return view;
	}

	[Fact]
	public void TheHostIsToldTheReturnKey()
	{
		var (root, host, content) = Scene();
		var field = Add(content, new ImpellerTextBoxView { ReturnType = ReturnType.Search }, 0);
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
		var user = Add(content, new ImpellerTextBoxView { ReturnType = ReturnType.Next }, 0);
		Add(content, new ImpellerButtonView { Text = "Forgot password?" }, 40);
		var password = Add(content, new ImpellerTextBoxView { IsPassword = true, ReturnType = ReturnType.Go }, 80);
		root.UpdateLayout();
		var completed = 0;
		user.Completed += (_, _) => completed++;
		root.Focus(user);
		root.OnKeyDown("Enter", ImpellerKeyModifiers.None);
		Assert.Equal(1, completed);
		Assert.Same(password, root.FocusedView);
	}

	[Fact]
	public void ReturnOnTheLastNextFieldKeepsFocus()
	{
		var (root, _, content) = Scene();
		var only = Add(content, new ImpellerTextBoxView { ReturnType = ReturnType.Next }, 0);
		root.UpdateLayout();
		root.Focus(only);
		root.OnKeyDown("Enter", ImpellerKeyModifiers.None);
		Assert.Same(only, root.FocusedView);
	}

	[Fact]
	public void ReturnOnADoneFieldStays()
	{
		var (root, _, content) = Scene();
		var first = Add(content, new ImpellerTextBoxView { ReturnType = ReturnType.Done }, 0);
		Add(content, new ImpellerTextBoxView(), 40);
		root.UpdateLayout();
		root.Focus(first);
		root.OnKeyDown("Enter", ImpellerKeyModifiers.None);
		Assert.Same(first, root.FocusedView);
	}

	[Fact]
	public void NextFollowsTheTabOrder()
	{
		var (root, _, content) = Scene();
		var second = Add(content, new ImpellerTextBoxView { TabIndex = 2 }, 0);
		var first = Add(content, new ImpellerTextBoxView { ReturnType = ReturnType.Next, TabIndex = 1 }, 40);
		root.UpdateLayout();
		root.Focus(first);
		root.OnKeyDown("Enter", ImpellerKeyModifiers.None);
		Assert.Same(second, root.FocusedView);
	}
}
