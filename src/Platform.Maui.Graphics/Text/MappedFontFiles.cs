using System.IO.MemoryMappedFiles;

namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>
/// Font files mapped into memory, read in place: a system font (San Francisco, Roboto, Noto CJK) isn't copied into the
/// managed heap and again into native memory. Mapped pages are clean (backed by the file), so they don't count
/// against the app's footprint, and only the pages HarfBuzz and the renderer touch are read. A file stays mapped for
/// the life of the app, as the copies it replaces did.
/// </summary>
internal static unsafe class MappedFontFiles
{
	sealed record Mapping(MemoryMappedFile File, MemoryMappedViewAccessor View, nint Pointer, int Length);

	static readonly Dictionary<string, Mapping?> s_files = new(StringComparer.Ordinal);
	static readonly object s_lock = new();

	/// <summary>The file's bytes in place, or false when it can't be mapped (a browser, an empty or huge file).</summary>
	public static bool TryMap(string path, out nint pointer, out int length)
	{
		lock (s_lock)
		{
			if (!s_files.TryGetValue(path, out var mapping))
				s_files[path] = mapping = Map(path);
			pointer = mapping?.Pointer ?? 0;
			length = mapping?.Length ?? 0;
			return mapping is not null;
		}
	}

	static Mapping? Map(string path)
	{
		if (OperatingSystem.IsBrowser())
			return null;
		// The size comes from the open handle (fstat): FileInfo also reads the file's attributes, which throws an
		// OverflowException for the iOS simulator's system fonts (the runtime's group check of the file's owner).
		var handle = default(Microsoft.Win32.SafeHandles.SafeFileHandle);
		try
		{
			handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			var size = RandomAccess.GetLength(handle);
			if (size is <= 0 or > int.MaxValue)
			{
				handle.Dispose();
				return null;
			}
			var file = MemoryMappedFile.CreateFromFile(handle, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: false);
			var view = file.CreateViewAccessor(0, size, MemoryMappedFileAccess.Read);
			byte* pointer = null;
			view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
			return new Mapping(file, view, (nint)(pointer + view.PointerOffset), (int)size);
		}
		catch (Exception)
		{
			// Whatever stops the mapping, the caller reads the file instead.
			handle?.Dispose();
			return null;
		}
	}
}
