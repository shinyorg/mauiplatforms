// Compiled into each drawn backend's Windows host (Skia, Impeller, Maui.Graphics) as an internal type, and into the
// Skia Windows tests: the platform-neutral half of the OLE drop target (Win32DropTarget).
using System.Runtime.InteropServices;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.Win32;

/// <summary>
/// The OLE drag and drop ABI the windows' drop target uses: IDataObject's vtable slots, the clipboard formats, the
/// FORMATETC / STGMEDIUM / POINTL layouts, DROPEFFECT, and how the operation a view accepts becomes the effect shown
/// to the drag's source (the cursor). Checked against the mingw-w64 headers by the Skia Windows tests.
/// </summary>
static class OleDropAbi
{
	public static readonly Guid IID_IDropTarget = new("00000122-0000-0000-C000-000000000046");
	public static readonly Guid IID_IDataObject = new("0000010e-0000-0000-C000-000000000046");

	/// <summary>IDataObject's slots (after IUnknown's three).</summary>
	public static class DataObject
	{
		public const int GetData = 3;
		public const int QueryGetData = 5;
	}

	public const ushort CF_UNICODETEXT = 13;
	public const ushort CF_HDROP = 15;
	public const uint DVASPECT_CONTENT = 1;
	public const uint TYMED_HGLOBAL = 1;

	public const uint DROPEFFECT_NONE = 0;
	public const uint DROPEFFECT_COPY = 1;
	public const uint DROPEFFECT_MOVE = 2;
	public const uint DROPEFFECT_LINK = 4;

	/// <summary>grfKeyState's Shift and Control bits (MK_SHIFT, MK_CONTROL).</summary>
	public const uint MK_SHIFT = 0x4;
	public const uint MK_CONTROL = 0x8;

	/// <summary>The window message a drop sends when the window took files with DragAcceptFiles instead (the fallback).</summary>
	public const uint WM_DROPFILES = 0x0233;

	[StructLayout(LayoutKind.Sequential)]
	public struct POINTL
	{
		public int X;
		public int Y;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct FORMATETC
	{
		public ushort Format;
		public nint TargetDevice;
		public uint Aspect;
		public int Index;
		public uint Tymed;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct STGMEDIUM
	{
		public uint Tymed;
		/// <summary>The union: an HGLOBAL for TYMED_HGLOBAL.</summary>
		public nint Handle;
		public nint UnknownForRelease;
	}

	/// <summary>The FORMATETC asking for <paramref name="format"/> in global memory.</summary>
	public static FORMATETC Format(ushort format) => new()
	{
		Format = format,
		Aspect = DVASPECT_CONTENT,
		Index = -1,
		Tymed = TYMED_HGLOBAL,
	};

	/// <summary>
	/// The DROPEFFECT for the operation the view under the pointer accepted, out of those the source allows. A view
	/// accepting both copy and move gets move with Shift held (Explorer's convention), copy otherwise; one the source
	/// doesn't allow is none, so the cursor shows the drop won't happen.
	/// </summary>
	public static uint Effect(DataPackageOperation accepted, uint allowed, uint keyState)
	{
		var wanted = (uint)accepted & (DROPEFFECT_COPY | DROPEFFECT_MOVE);
		var possible = wanted & allowed;
		if (possible == (DROPEFFECT_COPY | DROPEFFECT_MOVE))
			return (keyState & MK_SHIFT) != 0 && (keyState & MK_CONTROL) == 0 ? DROPEFFECT_MOVE : DROPEFFECT_COPY;
		return possible;
	}

	/// <summary>CF_UNICODETEXT's text: up to its terminating NUL, or the whole block when it has none.</summary>
	public static string Text(ReadOnlySpan<char> block)
	{
		var end = block.IndexOf('\0');
		return new string(end < 0 ? block : block[..end]);
	}
}
