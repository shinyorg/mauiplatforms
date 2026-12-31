using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Win32;

namespace Platform.Maui.Skia.Windows.Tests;

/// <summary>
/// The drawn backends' OLE drop target (src/Shared/Windows): its ABI against the mingw-w64 headers, the effect the cursor
/// shows for what a view accepts, and, on Windows, its IDropTarget reading files and text from real shell data objects.
/// </summary>
public unsafe partial class OleDropTests
{
	static readonly Lazy<WindowsHeaders> Sdk = new(WindowsHeaders.Load);

	[Fact]
	public void InterfaceIdsMatchTheHeaders()
	{
		Assert.Equal(Sdk.Value.Interfaces["IDropTarget"].Id, OleDropAbi.IID_IDropTarget);
		Assert.Equal(Sdk.Value.Interfaces["IDataObject"].Id, OleDropAbi.IID_IDataObject);
	}

	// IOleDropTarget declares DragEnter, DragOver, DragLeave, Drop in this order: the generated vtable follows it.
	[Fact]
	public void DropTargetSlotsMatchTheHeaders()
		=> Assert.Equal(["QueryInterface", "AddRef", "Release", "DragEnter", "DragOver", "DragLeave", "Drop"], Sdk.Value.Slots("IDropTarget"));

	[Fact]
	public void DataObjectSlotsMatchTheHeaders()
	{
		Assert.Equal("GetData", Sdk.Value.Slots("IDataObject")[OleDropAbi.DataObject.GetData]);
		Assert.Equal("QueryGetData", Sdk.Value.Slots("IDataObject")[OleDropAbi.DataObject.QueryGetData]);
	}

	[Fact]
	public void ConstantsMatchTheHeaders()
	{
		Assert.Equal(Sdk.Value.Constants["DROPEFFECT_NONE"], OleDropAbi.DROPEFFECT_NONE);
		Assert.Equal(Sdk.Value.Constants["DROPEFFECT_COPY"], OleDropAbi.DROPEFFECT_COPY);
		Assert.Equal(Sdk.Value.Constants["DROPEFFECT_MOVE"], OleDropAbi.DROPEFFECT_MOVE);
		Assert.Equal(Sdk.Value.Constants["DROPEFFECT_LINK"], OleDropAbi.DROPEFFECT_LINK);
		Assert.Equal(Sdk.Value.Constants["TYMED_HGLOBAL"], OleDropAbi.TYMED_HGLOBAL);
		// MAUI's operations are DROPEFFECT's bits.
		Assert.Equal(OleDropAbi.DROPEFFECT_COPY, (uint)DataPackageOperation.Copy);
		Assert.Equal(OleDropAbi.DROPEFFECT_MOVE, (uint)DataPackageOperation.Move);
	}

	[Fact]
	public void FormatEtcMatchesTheHeaders()
	{
		Assert.Equal(
			[("cfFormat", "CLIPFORMAT"), ("ptd", "DVTARGETDEVICE*"), ("dwAspect", "DWORD"), ("lindex", "LONG"), ("tymed", "DWORD")],
			Sdk.Value.Fields("tagFORMATETC"));
		// CLIPFORMAT is a WORD; on 64-bit the pointer after it is 8-aligned.
		Assert.Equal(32, sizeof(OleDropAbi.FORMATETC));
		Assert.Equal(8, (int)Marshal.OffsetOf<OleDropAbi.FORMATETC>(nameof(OleDropAbi.FORMATETC.TargetDevice)));
		Assert.Equal(24, sizeof(OleDropAbi.STGMEDIUM));
		Assert.Equal(8, sizeof(OleDropAbi.POINTL));
		var format = OleDropAbi.Format(OleDropAbi.CF_HDROP);
		Assert.Equal((OleDropAbi.CF_HDROP, -1, OleDropAbi.TYMED_HGLOBAL, 1u), (format.Format, format.Index, format.Tymed, format.Aspect));
	}

	public static TheoryData<DataPackageOperation, uint, uint, uint> EffectCases => new()
	{
		// What the view accepts, what the source allows, the keys held: the cursor.
		{ DataPackageOperation.None, 7, 0, OleDropAbi.DROPEFFECT_NONE },
		{ DataPackageOperation.Copy, 7, 0, OleDropAbi.DROPEFFECT_COPY },
		{ DataPackageOperation.Move, 7, 0, OleDropAbi.DROPEFFECT_MOVE },
		{ DataPackageOperation.Copy | DataPackageOperation.Move, 7, 0, OleDropAbi.DROPEFFECT_COPY },
		{ DataPackageOperation.Copy | DataPackageOperation.Move, 7, OleDropAbi.MK_SHIFT, OleDropAbi.DROPEFFECT_MOVE },
		{ DataPackageOperation.Copy | DataPackageOperation.Move, 7, OleDropAbi.MK_SHIFT | OleDropAbi.MK_CONTROL, OleDropAbi.DROPEFFECT_COPY },
		{ DataPackageOperation.Copy | DataPackageOperation.Move, OleDropAbi.DROPEFFECT_MOVE, 0, OleDropAbi.DROPEFFECT_MOVE },
		// The source doesn't allow what the view takes: no drop.
		{ DataPackageOperation.Copy, OleDropAbi.DROPEFFECT_MOVE | OleDropAbi.DROPEFFECT_LINK, 0, OleDropAbi.DROPEFFECT_NONE },
		{ DataPackageOperation.Move, OleDropAbi.DROPEFFECT_COPY, 0, OleDropAbi.DROPEFFECT_NONE },
	};

	[Theory]
	[MemberData(nameof(EffectCases))]
	public void EffectIsWhatTheViewAcceptsAndTheSourceAllows(DataPackageOperation accepted, uint allowed, uint keys, uint effect)
		=> Assert.Equal(effect, OleDropAbi.Effect(accepted, allowed, keys));

	[Fact]
	public void TextStopsAtItsTerminator()
	{
		Assert.Equal("héllo", OleDropAbi.Text("héllo\0\0garbage"));
		Assert.Equal("no terminator", OleDropAbi.Text("no terminator"));
		Assert.Equal("", OleDropAbi.Text("\0"));
	}

	// ── On Windows: the real IDropTarget, given shell data objects ──────────

	sealed class Sink : IWin32DropSink
	{
		public DataPackageOperation Accept = DataPackageOperation.Copy;
		public List<string> Calls { get; } = [];
		public string? Text;
		public IReadOnlyList<string> Paths = [];

		public void DragEnter(string? text, IReadOnlyList<string> paths)
		{
			Calls.Add($"enter {text ?? "-"} {paths.Count}");
			Text = text;
			Paths = paths;
		}

		public DataPackageOperation DragOver(int x, int y)
		{
			Calls.Add($"over {x},{y}");
			return Accept;
		}

		public void DragLeave() => Calls.Add("leave");

		public void Drop(int x, int y, string? text, IReadOnlyList<string> paths, bool accept)
		{
			Calls.Add($"drop {x},{y} {accept}");
			Text = text;
			Paths = paths;
		}
	}

	/// <summary>Runs <paramref name="test"/> with a window on a new thread (an STA, which OLE needs), on Windows only.</summary>
	static void OnWindow(Action<nint> test, ApartmentState apartment = ApartmentState.STA)
	{
		if (!OperatingSystem.IsWindows())
			return;
		Exception? failure = null;
		var thread = new Thread(() =>
		{
			var hwnd = CreateWindowExW(0, "STATIC", "drop test", 0x10000000 /* WS_VISIBLE */, 100, 100, 200, 200, 0, 0, 0, 0);
			try
			{
				test(hwnd);
			}
			catch (Exception ex)
			{
				failure = ex;
			}
			finally
			{
				DestroyWindow(hwnd);
			}
		});
		thread.SetApartmentState(apartment);
		thread.Start();
		thread.Join();
		if (failure is not null)
			throw new Xunit.Sdk.XunitException(failure.ToString());
	}

	[Fact]
	public void RegistersWithOleOnAnStaThread() => OnWindow(hwnd =>
	{
		var target = Win32DropTarget.Attach(hwnd, new Sink());
		Assert.True(target.IsOle);
		target.Detach();
	});

	[Fact]
	public void FallsBackToDropFilesOffAnSta() => OnWindow(hwnd =>
	{
		var target = Win32DropTarget.Attach(hwnd, new Sink());
		Assert.False(target.IsOle);
		// DragAcceptFiles set WS_EX_ACCEPTFILES.
		Assert.NotEqual(0, GetWindowLongW(hwnd, -20 /* GWL_EXSTYLE */) & 0x10);
		target.Detach();
	}, ApartmentState.MTA);

	[Fact]
	public void DragAndDropReadFilesFromAShellDataObject() => OnWindow(hwnd =>
	{
		// The shell may give the folder in another case (C:\Windows for %TEMP%'s C:\WINDOWS): paths compare without it.
		var folder = Directory.CreateTempSubdirectory("drop");
		var first = Path.Combine(folder.FullName, "first.txt");
		var second = Path.Combine(folder.FullName, "sécond file.png");
		File.WriteAllText(first, "1");
		File.WriteAllText(second, "2");
		var data = ShellDataObject(folder.FullName, ["first.txt", "sécond file.png"]);
		try
		{
			var sink = new Sink();
			var target = Win32DropTarget.Attach(hwnd, sink);
			var drop = DropTargetPointer(target);
			var client = Screen(hwnd, 30, 40);

			uint effect = 7;
			Assert.Equal(0, DragEnter(drop, data, 0, client, &effect));
			Assert.Equal(OleDropAbi.DROPEFFECT_COPY, effect);
			Assert.Equal([first, second], sink.Paths, StringComparer.OrdinalIgnoreCase);

			sink.Accept = DataPackageOperation.None;
			effect = 7;
			DragOver(drop, 0, client, &effect);
			Assert.Equal(OleDropAbi.DROPEFFECT_NONE, effect);

			sink.Accept = DataPackageOperation.Copy;
			effect = 7;
			Drop(drop, data, 0, client, &effect);
			Assert.Equal(OleDropAbi.DROPEFFECT_COPY, effect);
			Assert.Equal([first, second], sink.Paths, StringComparer.OrdinalIgnoreCase);
			Assert.Equal(["enter - 2", "over 30,40", "over 30,40", "over 30,40", "drop 30,40 True"], sink.Calls);

			Marshal.Release(drop);
			target.Detach();
		}
		finally
		{
			Marshal.Release(data);
			folder.Delete(recursive: true);
		}
	});

	[Fact]
	public void DropReadsText() => OnWindow(hwnd =>
	{
		var data = TextDataObject("dropped text ✓");
		try
		{
			var sink = new Sink();
			var target = Win32DropTarget.Attach(hwnd, sink);
			var drop = DropTargetPointer(target);
			var client = Screen(hwnd, 5, 6);
			uint effect = OleDropAbi.DROPEFFECT_COPY;
			DragEnter(drop, data, 0, client, &effect);
			Assert.Equal("dropped text ✓", sink.Text);
			Assert.Empty(sink.Paths);
			Assert.Equal(0, ((delegate* unmanaged[Stdcall]<nint, int>)Slot(drop, 5))(drop));
			effect = OleDropAbi.DROPEFFECT_COPY;
			Drop(drop, data, 0, client, &effect);
			Assert.Equal("dropped text ✓", sink.Text);
			Assert.Equal(["enter dropped text ✓ 0", "over 5,6", "leave", "over 5,6", "drop 5,6 True"], sink.Calls);
			Marshal.Release(drop);
			target.Detach();
		}
		finally
		{
			Marshal.Release(data);
		}
	});

	// ── Helpers: the target's IDropTarget, shell data objects, raw vtable calls ──

	static readonly StrategyBasedComWrappers Wrappers = new();

	static nint DropTargetPointer(Win32DropTarget target)
	{
		var unknown = Wrappers.GetOrCreateComInterfaceForObject(target, CreateComInterfaceFlags.None);
		Assert.Equal(0, Marshal.QueryInterface(unknown, in OleDropAbi.IID_IDropTarget, out var drop));
		Marshal.Release(unknown);
		return drop;
	}

	static OleDropAbi.POINTL Screen(nint hwnd, int x, int y)
	{
		var point = new OleDropAbi.POINTL { X = x, Y = y };
		ClientToScreen(hwnd, &point);
		return point;
	}

	static void* Slot(nint instance, int slot) => (*(void***)instance)[slot];

	static int DragEnter(nint drop, nint data, uint keys, OleDropAbi.POINTL point, uint* effect)
		=> ((delegate* unmanaged[Stdcall]<nint, nint, uint, OleDropAbi.POINTL, uint*, int>)Slot(drop, 3))(drop, data, keys, point, effect);

	static int DragOver(nint drop, uint keys, OleDropAbi.POINTL point, uint* effect)
		=> ((delegate* unmanaged[Stdcall]<nint, uint, OleDropAbi.POINTL, uint*, int>)Slot(drop, 4))(drop, keys, point, effect);

	static int Drop(nint drop, nint data, uint keys, OleDropAbi.POINTL point, uint* effect)
		=> ((delegate* unmanaged[Stdcall]<nint, nint, uint, OleDropAbi.POINTL, uint*, int>)Slot(drop, 6))(drop, data, keys, point, effect);

	/// <summary>The data object Explorer would drag for files in a folder (CF_HDROP among its formats).</summary>
	static nint ShellDataObject(string folder, string[] names)
	{
		Assert.Equal(0, SHParseDisplayName(folder, 0, out var parent, 0, out _));
		var children = new nint[names.Length];
		try
		{
			for (var i = 0; i < names.Length; i++)
			{
				Assert.Equal(0, SHParseDisplayName(Path.Combine(folder, names[i]), 0, out var full, 0, out _));
				children[i] = ILClone(ILFindLastID(full));
				Marshal.FreeCoTaskMem(full);
			}
			nint data = 0;
			fixed (nint* items = children)
			{
				var iid = OleDropAbi.IID_IDataObject;
				Assert.Equal(0, SHCreateDataObject(parent, (uint)names.Length, items, 0, &iid, &data));
			}
			return data;
		}
		finally
		{
			children.Where(c => c != 0).ToList().ForEach(Marshal.FreeCoTaskMem);
			Marshal.FreeCoTaskMem(parent);
		}
	}

	/// <summary>An empty shell data object given CF_UNICODETEXT, as a browser drags selected text.</summary>
	static nint TextDataObject(string text)
	{
		nint data = 0;
		var iid = OleDropAbi.IID_IDataObject;
		Assert.Equal(0, SHCreateDataObject(0, 0, null, 0, &iid, &data));
		var bytes = (text.Length + 1) * 2;
		var global = GlobalAlloc(0x0002 /* GMEM_MOVEABLE */, (nuint)bytes);
		var memory = (char*)GlobalLock(global);
		text.AsSpan().CopyTo(new Span<char>(memory, text.Length));
		memory[text.Length] = '\0';
		GlobalUnlock(global);
		var format = OleDropAbi.Format(OleDropAbi.CF_UNICODETEXT);
		var medium = new OleDropAbi.STGMEDIUM { Tymed = OleDropAbi.TYMED_HGLOBAL, Handle = global };
		// IDataObject::SetData (slot 7), the object taking the memory (fRelease).
		var hr = ((delegate* unmanaged[Stdcall]<nint, OleDropAbi.FORMATETC*, OleDropAbi.STGMEDIUM*, int, int>)Slot(data, 7))(data, &format, &medium, 1);
		Assert.Equal(0, hr);
		return data;
	}

	[LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
	private static partial nint CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

	[LibraryImport("user32.dll")]
	private static partial int DestroyWindow(nint hwnd);

	[LibraryImport("user32.dll")]
	private static partial int GetWindowLongW(nint hwnd, int index);

	[LibraryImport("user32.dll")]
	private static partial int ClientToScreen(nint hwnd, OleDropAbi.POINTL* point);

	[LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
	private static partial int SHParseDisplayName(string name, nint bindContext, out nint pidl, uint attributesIn, out uint attributesOut);

	[LibraryImport("shell32.dll")]
	private static partial nint ILFindLastID(nint pidl);

	[LibraryImport("shell32.dll")]
	private static partial nint ILClone(nint pidl);

	[LibraryImport("shell32.dll")]
	private static partial int SHCreateDataObject(nint folder, uint count, nint* children, nint inner, Guid* iid, nint* data);

	[LibraryImport("kernel32.dll")]
	private static partial nint GlobalAlloc(uint flags, nuint bytes);

	[LibraryImport("kernel32.dll")]
	private static partial nint GlobalLock(nint memory);

	[LibraryImport("kernel32.dll")]
	private static partial int GlobalUnlock(nint memory);
}
