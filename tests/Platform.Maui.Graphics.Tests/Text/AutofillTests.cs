using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.MauiGraphics;
using Microsoft.Maui.Platform.MauiGraphics.Controls;
using Platform.Maui.Graphics.Tests.Hosting;

namespace Platform.Maui.Graphics.Tests.Text;

/// <summary>
/// Password AutoFill: a login form's username and password fields told apart by the fields around them, and the
/// platform's fill landing in the focused field or the one beside it.
/// </summary>
public class AutofillTests
{
	static (MgRoot Root, TestWindowHost Host, MgView Content) Scene()
	{
		var host = new TestWindowHost(400, 600);
		var root = new MgRoot(host);
		host.Attach(root);
		root.OnHostResized();
		var content = new MgView();
		root.SetContent(content, null);
		return (root, host, content);
	}

	static MgTextBoxView Field(MgView parent, double y, bool password = false, bool multiline = false)
	{
		var field = new MgTextBoxView { IsPassword = password, IsMultiline = multiline };
		parent.Add(field);
		field.Frame = new Rect(0, y, 200, 30);
		return field;
	}

	static MgTextContentKind KindOf(MgRoot root, TestWindowHost host, MgTextBoxView field)
	{
		root.Focus(field);
		return host.TextInput!.ContentKind;
	}

	[Fact]
	public void TheFieldBeforeAPasswordIsItsUsername()
	{
		var (root, host, content) = Scene();
		var search = Field(content, 0);
		var user = Field(content, 40);
		var password = Field(content, 80, password: true);
		var notes = Field(content, 120, multiline: true);
		root.UpdateLayout();
		Assert.Equal(MgTextContentKind.Text, KindOf(root, host, search));
		Assert.Equal(MgTextContentKind.Username, KindOf(root, host, user));
		Assert.Equal(MgTextContentKind.Password, KindOf(root, host, password));
		Assert.Equal(MgTextContentKind.Text, KindOf(root, host, notes));
	}

	[Fact]
	public void TwoPasswordFieldsInARowAreANewPassword()
	{
		var (root, host, content) = Scene();
		Field(content, 0);
		var password = Field(content, 40, password: true);
		var confirm = Field(content, 80, password: true);
		root.UpdateLayout();
		Assert.Equal(MgTextContentKind.NewPassword, KindOf(root, host, password));
		Assert.Equal(MgTextContentKind.NewPassword, KindOf(root, host, confirm));
	}

	[Fact]
	public void FillingFromThePasswordFieldFillsTheUsernameBeforeIt()
	{
		var (root, _, content) = Scene();
		var user = Field(content, 0);
		var password = Field(content, 40, password: true);
		password.Text = "old";
		root.UpdateLayout();
		var edits = new List<string>();
		user.TextEdited += (_, text) => edits.Add(text);
		root.Focus(password);
		root.OnAutofill(MgTextContentKind.Username, "allan@example.com");
		root.OnAutofill(MgTextContentKind.Password, "s3cret!");
		Assert.Equal("allan@example.com", user.Text);
		Assert.Equal("s3cret!", password.Text);
		Assert.Equal(["allan@example.com"], edits);
		Assert.Same(password, root.FocusedView);
	}

	[Fact]
	public void FillingFromTheUsernameFieldFillsThePasswordAfterIt()
	{
		var (root, _, content) = Scene();
		var user = Field(content, 0);
		var password = Field(content, 40, password: true);
		root.UpdateLayout();
		root.Focus(user);
		root.OnAutofill(MgTextContentKind.Password, "s3cret!");
		root.OnAutofill(MgTextContentKind.Username, "allan");
		Assert.Equal("allan", user.Text);
		Assert.Equal("s3cret!", password.Text);
	}

	[Fact]
	public void AFillForAFieldThatIsNotThereChangesNothing()
	{
		var (root, _, content) = Scene();
		var search = Field(content, 0);
		var other = Field(content, 40);
		root.UpdateLayout();
		root.Focus(search);
		root.OnAutofill(MgTextContentKind.Password, "s3cret!");
		Assert.Equal("", search.Text);
		Assert.Equal("", other.Text);
	}
}
