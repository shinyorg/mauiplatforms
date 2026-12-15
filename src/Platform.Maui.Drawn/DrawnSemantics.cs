namespace Microsoft.Maui.Platform.Drawn;

/// <summary>What a drawn control is, for screen readers. The description and hint come from MAUI's SemanticProperties.</summary>
public enum DrawnSemanticRole
{
	None,
	Text,
	Button,
	TextField,
	CheckBox,
	Switch,
	Slider,
	ProgressBar,
	Image,
	Header,
	Link,
	List,
	ListItem,
	Tab,
	RadioButton,
	Group,
	Grid,
	Cell,
	Stepper,
	ComboBox,
}

/// <summary>An action a screen reader asks a control to perform.</summary>
public enum DrawnSemanticAction
{
	/// <summary>A double tap (VoiceOver, TalkBack) or Enter / Space (Narrator, Orca): the control's main action.</summary>
	Activate,
	/// <summary>Swipe up on an adjustable control (a slider, a stepper).</summary>
	Increment,
	/// <summary>Swipe down on an adjustable control.</summary>
	Decrement,
}
