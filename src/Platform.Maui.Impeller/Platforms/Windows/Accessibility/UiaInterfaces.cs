using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Microsoft.Maui.Platform.Impeller.Windows.Accessibility;

// UI Automation's provider interfaces (UIAutomationCore.idl), declared for the .NET COM source generator: the vtables
// are generated at compile time (no runtime COM interop, no reflection; trim and AOT safe). Every method keeps its
// HRESULT ([PreserveSig]) so providers can answer UIA_E_ELEMENTNOTAVAILABLE and friends; methods are in the IDL's
// vtable order, and propget accessors are the IDL's get_X methods. Interface pointers going out are nint (the
// providers make them with UiaCom.Pointer); interface pointers coming in are typed, so the generator unwraps our own
// objects back to the managed instance.

[StructLayout(LayoutKind.Sequential)]
struct UiaRect
{
	public double Left;
	public double Top;
	public double Width;
	public double Height;
}

/// <summary>
/// A VARIANT passed by value (the blittable shape: 16 bytes on 32-bit, 24 on 64-bit). By-pointer VARIANTs use
/// <see cref="ComVariant"/>; this has the same layout, so one converts to the other bit for bit.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
struct UiaVariant
{
	public ushort Type;
	public ushort Reserved1;
	public ushort Reserved2;
	public ushort Reserved3;
	public nint Data1;
	public nint Data2;

	public static unsafe UiaVariant From(ComVariant value)
	{
		UiaVariant result = default;
		*(ComVariant*)&result = value;
		return result;
	}
}

[StructLayout(LayoutKind.Sequential)]
struct UiaPoint
{
	public double X;
	public double Y;
}

[GeneratedComInterface]
[Guid("d6dd68d1-86fd-4332-8666-9abedea2d24c")]
internal unsafe partial interface IRawElementProviderSimple
{
	[PreserveSig] int get_ProviderOptions(int* options);
	[PreserveSig] int GetPatternProvider(int patternId, nint* provider);
	[PreserveSig] int GetPropertyValue(int propertyId, ComVariant* value);
	[PreserveSig] int get_HostRawElementProvider(nint* provider);
}

[GeneratedComInterface]
[Guid("f7063da8-8359-439c-9297-bbc5299a7d87")]
internal unsafe partial interface IRawElementProviderFragment
{
	[PreserveSig] int Navigate(int direction, nint* element);
	[PreserveSig] int GetRuntimeId(nint* runtimeId);
	[PreserveSig] int get_BoundingRectangle(UiaRect* rect);
	[PreserveSig] int GetEmbeddedFragmentRoots(nint* roots);
	[PreserveSig] int SetFocus();
	[PreserveSig] int get_FragmentRoot(nint* root);
}

[GeneratedComInterface]
[Guid("620ce2a5-ab8f-40a9-86cb-de3c75599b58")]
internal unsafe partial interface IRawElementProviderFragmentRoot
{
	[PreserveSig] int ElementProviderFromPoint(double x, double y, nint* element);
	[PreserveSig] int GetFocus(nint* element);
}

[GeneratedComInterface]
[Guid("54fcb24b-e18e-47a2-b4d3-eccbe77599a2")]
internal partial interface IInvokeProvider
{
	[PreserveSig] int Invoke();
}

[GeneratedComInterface]
[Guid("56d00bd0-c4f4-433c-a836-1a52a57e0892")]
internal unsafe partial interface IToggleProvider
{
	[PreserveSig] int Toggle();
	[PreserveSig] int get_ToggleState(int* state);
}

[GeneratedComInterface]
[Guid("c7935180-6fb3-4201-b174-7df73adbf64a")]
internal unsafe partial interface IValueProvider
{
	[PreserveSig] int SetValue(char* value);
	[PreserveSig] int get_Value(nint* bstr);
	[PreserveSig] int get_IsReadOnly(int* readOnly);
}

[GeneratedComInterface]
[Guid("36dc7aef-33e6-4691-afe1-2be7274b3d33")]
internal unsafe partial interface IRangeValueProvider
{
	[PreserveSig] int SetValue(double value);
	[PreserveSig] int get_Value(double* value);
	[PreserveSig] int get_IsReadOnly(int* readOnly);
	[PreserveSig] int get_Maximum(double* value);
	[PreserveSig] int get_Minimum(double* value);
	[PreserveSig] int get_LargeChange(double* value);
	[PreserveSig] int get_SmallChange(double* value);
}

[GeneratedComInterface]
[Guid("fb8b03af-3bdf-48d4-bd36-1a65793be168")]
internal unsafe partial interface ISelectionProvider
{
	[PreserveSig] int GetSelection(nint* selection);
	[PreserveSig] int get_CanSelectMultiple(int* value);
	[PreserveSig] int get_IsSelectionRequired(int* value);
}

[GeneratedComInterface]
[Guid("2acad808-b2d4-452d-a407-91ff1ad167b2")]
internal unsafe partial interface ISelectionItemProvider
{
	[PreserveSig] int Select();
	[PreserveSig] int AddToSelection();
	[PreserveSig] int RemoveFromSelection();
	[PreserveSig] int get_IsSelected(int* value);
	[PreserveSig] int get_SelectionContainer(nint* container);
}

[GeneratedComInterface]
[Guid("d847d3a5-cab0-4a98-8c32-ecb45c59ad24")]
internal unsafe partial interface IExpandCollapseProvider
{
	[PreserveSig] int Expand();
	[PreserveSig] int Collapse();
	[PreserveSig] int get_ExpandCollapseState(int* state);
}

[GeneratedComInterface]
[Guid("b38b8077-1fc3-42a5-8cae-d40c2215055a")]
internal unsafe partial interface IScrollProvider
{
	[PreserveSig] int Scroll(int horizontalAmount, int verticalAmount);
	[PreserveSig] int SetScrollPercent(double horizontalPercent, double verticalPercent);
	[PreserveSig] int get_HorizontalScrollPercent(double* value);
	[PreserveSig] int get_VerticalScrollPercent(double* value);
	[PreserveSig] int get_HorizontalViewSize(double* value);
	[PreserveSig] int get_VerticalViewSize(double* value);
	[PreserveSig] int get_HorizontallyScrollable(int* value);
	[PreserveSig] int get_VerticallyScrollable(int* value);
}

[GeneratedComInterface]
[Guid("2360c714-4bf1-4b26-ba65-9b21316127eb")]
internal partial interface IScrollItemProvider
{
	[PreserveSig] int ScrollIntoView();
}

[GeneratedComInterface]
[Guid("3589c92c-63f3-4367-99bb-ada653b77cf2")]
internal unsafe partial interface ITextProvider
{
	[PreserveSig] int GetSelection(nint* ranges);
	[PreserveSig] int GetVisibleRanges(nint* ranges);
	[PreserveSig] int RangeFromChild(nint child, nint* range);
	[PreserveSig] int RangeFromPoint(UiaPoint point, nint* range);
	[PreserveSig] int get_DocumentRange(nint* range);
	[PreserveSig] int get_SupportedTextSelection(int* value);
}

[GeneratedComInterface]
[Guid("5347ad7b-c355-46f8-aff5-909033582f63")]
internal unsafe partial interface ITextRangeProvider
{
	[PreserveSig] int Clone(nint* range);
	[PreserveSig] int Compare(ITextRangeProvider? range, int* same);
	[PreserveSig] int CompareEndpoints(int endpoint, ITextRangeProvider? target, int targetEndpoint, int* result);
	[PreserveSig] int ExpandToEnclosingUnit(int unit);
	[PreserveSig] int FindAttribute(int attributeId, UiaVariant value, int backward, nint* range);
	[PreserveSig] int FindText(nint bstrText, int backward, int ignoreCase, nint* range);
	[PreserveSig] int GetAttributeValue(int attributeId, ComVariant* value);
	[PreserveSig] int GetBoundingRectangles(nint* rectangles);
	[PreserveSig] int GetEnclosingElement(nint* element);
	[PreserveSig] int GetText(int maxLength, nint* bstr);
	[PreserveSig] int Move(int unit, int count, int* moved);
	[PreserveSig] int MoveEndpointByUnit(int endpoint, int unit, int count, int* moved);
	[PreserveSig] int MoveEndpointByRange(int endpoint, ITextRangeProvider? target, int targetEndpoint);
	[PreserveSig] int Select();
	[PreserveSig] int AddToSelection();
	[PreserveSig] int RemoveFromSelection();
	[PreserveSig] int ScrollIntoView(int alignToTop);
	[PreserveSig] int GetChildren(nint* children);
}
