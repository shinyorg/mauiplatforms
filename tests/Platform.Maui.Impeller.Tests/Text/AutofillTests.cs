using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Text;

/// <summary>
/// Password AutoFill: a login form's username and password fields told apart by the fields around them, and the
/// platform's fill landing in the focused field or the one beside it.
/// </summary>
public class AutofillTests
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

	static ImpellerTextBoxView Field(ImpellerView parent, double y, bool password = false, bool multiline = false)
	{
		var field = new ImpellerTextBoxView { IsPassword = password, IsMultiline = multiline };
		parent.Add(field);
		field.Frame = new Rect(0, y, 200, 30);
		return field;
	}

	static ImpellerTextContentKind KindOf(ImpellerRoot root, TestWindowHost host, ImpellerTextBoxView field)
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
		Assert.Equal(ImpellerTextContentKind.Text, KindOf(root, host, search));
		Assert.Equal(ImpellerTextContentKind.Username, KindOf(root, host, user));
		Assert.Equal(ImpellerTextContentKind.Password, KindOf(root, host, password));
		Assert.Equal(ImpellerTextContentKind.Text, KindOf(root, host, notes));
	}

	[Fact]
	public void TwoPasswordFieldsInARowAreANewPassword()
	{
		var (root, host, content) = Scene();
		Field(content, 0);
		var password = Field(content, 40, password: true);
		var confirm = Field(content, 80, password: true);
		root.UpdateLayout();
		Assert.Equal(ImpellerTextContentKind.NewPassword, KindOf(root, host, password));
		Assert.Equal(ImpellerTextContentKind.NewPassword, KindOf(root, host, confirm));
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
		root.OnAutofill(ImpellerTextContentKind.Username, "allan@example.com");
		root.OnAutofill(ImpellerTextContentKind.Password, "s3cret!");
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
		root.OnAutofill(ImpellerTextContentKind.Password, "s3cret!");
		root.OnAutofill(ImpellerTextContentKind.Username, "allan");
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
		root.OnAutofill(ImpellerTextContentKind.Password, "s3cret!");
		Assert.Equal("", search.Text);
		Assert.Equal("", other.Text);
	}
}
