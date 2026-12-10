using System.Runtime.InteropServices;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;
using Microsoft.Win32;

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>
/// Windows' Open dialog (GetOpenFileName, which shows the Explorer-style common item dialog when no hook is given),
/// owned by the app's window and run on the UI thread after the current input message, so the window keeps painting
/// while it's open. The paths become <see cref="FileResult"/>s with their content type.
/// </summary>
static unsafe class OpenFileDialog
{
	const int MultipleBufferLength = 64 * 1024;
	const int SingleBufferLength = 1024;

	/// <summary>The chosen files; empty when the dialog was cancelled.</summary>
	public static Task<List<FileResult>> PickAsync(string? title, string? filter, bool multiple)
		=> AppWindows.PostAsync(() => Show(title, filter, multiple));

	static List<FileResult> Show(string? title, string? filter, bool multiple)
	{
		var buffer = new char[multiple ? MultipleBufferLength : SingleBufferLength];
		var flags = OFN_EXPLORER | OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR | OFN_HIDEREADONLY;
		if (multiple)
			flags |= OFN_ALLOWMULTISELECT;
		fixed (char* file = buffer)
		fixed (char* filterText = filter)
		fixed (char* titleText = title)
		{
			var dialog = new OPENFILENAMEW
			{
				lStructSize = (uint)sizeof(OPENFILENAMEW),
				hwndOwner = AppWindows.OwnerHandle,
				lpstrFilter = filterText,
				nFilterIndex = 1,
				lpstrFile = file,
				nMaxFile = (uint)buffer.Length,
				lpstrTitle = string.IsNullOrEmpty(title) ? null : titleText,
				Flags = flags,
			};
			if (EssentialsInterop.GetOpenFileNameW(&dialog) == 0)
			{
				// 0: cancelled; anything else is a real failure (FNERR_BUFFERTOOSMALL when too many files are chosen).
				var error = EssentialsInterop.CommDlgExtendedError();
				if (error != 0)
					throw new InvalidOperationException($"The Open dialog failed (CommDlgExtendedError 0x{error:X}).");
				return [];
			}
		}
		return EssentialsFormats.DialogResult(buffer)
			.Select(path => new FileResult(path, ContentType(path)))
			.ToList();
	}

	/// <summary>The file's MIME type as Windows registers it (HKCR\.ext "Content Type"), else from a table, else binary.</summary>
	public static string ContentType(string path)
	{
		var extension = Path.GetExtension(path);
		if (string.IsNullOrEmpty(extension))
			return "application/octet-stream";
		return Registered(extension) ?? EssentialsFormats.ContentType(extension) ?? "application/octet-stream";

		static string? Registered(string extension)
		{
			try
			{
				using var key = Registry.ClassesRoot.OpenSubKey(extension);
				return key?.GetValue("Content Type") as string is { Length: > 0 } type ? type : null;
			}
			catch (Exception)
			{
				return null;
			}
		}
	}

	const uint OFN_HIDEREADONLY = 0x4;
	const uint OFN_NOCHANGEDIR = 0x8;
	const uint OFN_ALLOWMULTISELECT = 0x200;
	const uint OFN_PATHMUSTEXIST = 0x800;
	const uint OFN_FILEMUSTEXIST = 0x1000;
	const uint OFN_EXPLORER = 0x80000;
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct OPENFILENAMEW
{
	public uint lStructSize;
	public nint hwndOwner;
	public nint hInstance;
	public char* lpstrFilter;
	public char* lpstrCustomFilter;
	public uint nMaxCustFilter;
	public uint nFilterIndex;
	public char* lpstrFile;
	public uint nMaxFile;
	public char* lpstrFileTitle;
	public uint nMaxFileTitle;
	public char* lpstrInitialDir;
	public char* lpstrTitle;
	public uint Flags;
	public ushort nFileOffset;
	public ushort nFileExtension;
	public char* lpstrDefExt;
	public nint lCustData;
	public nint lpfnHook;
	public char* lpTemplateName;
	public void* pvReserved;
	public uint dwReserved;
	public uint FlagsEx;
}

/// <summary>
/// Files through Windows' Open dialog. <see cref="PickOptions.FileTypes"/> are extensions on Windows (".pdf", "pdf"),
/// as in .NET MAUI's WinUI picker.
/// </summary>
/// <remarks>
/// The results open with <c>File.OpenRead(result.FullPath)</c>: .NET MAUI's portable <see cref="FileBase.OpenReadAsync"/>
/// is not implemented on plain net11.0 (it's internal to MAUI, so no host can supply it).
/// </remarks>
sealed class FilePickerImplementation : IFilePicker
{
	public async Task<FileResult?> PickAsync(PickOptions? options = null)
		=> (await OpenFileDialog.PickAsync(options?.PickerTitle, Filter(options), multiple: false)).FirstOrDefault();

	public async Task<IEnumerable<FileResult>?> PickMultipleAsync(PickOptions? options = null)
		=> await OpenFileDialog.PickAsync(options?.PickerTitle, Filter(options), multiple: true);

	static string? Filter(PickOptions? options)
	{
		if (options?.FileTypes is not { } types)
			return null;
		try
		{
			return EssentialsFormats.DialogFilter("Files", types.Value);
		}
		catch (PlatformNotSupportedException)
		{
			// File types given for other platforms only: any file.
			return null;
		}
	}
}

/// <summary>
/// Photos and videos through Windows' Open dialog, filtered to image or video files; several when
/// <see cref="MediaPickerOptions.SelectionLimit"/> isn't 1 (the dialog can't cap a selection, so the limit is applied
/// afterwards). The files come back as chosen: no resizing, recompression or rotation. There's no camera capture on
/// this host (<see cref="IsCaptureSupported"/> is false; capturing throws <see cref="FeatureNotSupportedException"/>).
/// </summary>
sealed class MediaPickerImplementation : IMediaPicker
{
	public bool IsCaptureSupported => false;

	[Obsolete("Switch to PickPhotosAsync which also allows multiple selections.")]
	public async Task<FileResult?> PickPhotoAsync(MediaPickerOptions? options = null)
		=> (await Pick("Images", EssentialsFormats.ImageExtensions, options, single: true)).FirstOrDefault();

	public Task<List<FileResult>> PickPhotosAsync(MediaPickerOptions? options = null)
		=> Pick("Images", EssentialsFormats.ImageExtensions, options, single: false);

	[Obsolete("Switch to PickVideosAsync which also allows multiple selections.")]
	public async Task<FileResult?> PickVideoAsync(MediaPickerOptions? options = null)
		=> (await Pick("Videos", EssentialsFormats.VideoExtensions, options, single: true)).FirstOrDefault();

	public Task<List<FileResult>> PickVideosAsync(MediaPickerOptions? options = null)
		=> Pick("Videos", EssentialsFormats.VideoExtensions, options, single: false);

	public Task<FileResult?> CapturePhotoAsync(MediaPickerOptions? options = null) => NoCamera();

	public Task<FileResult?> CaptureVideoAsync(MediaPickerOptions? options = null) => NoCamera();

	static Task<FileResult?> NoCamera()
		=> Task.FromException<FileResult?>(new FeatureNotSupportedException("Camera capture isn't available on this Windows host."));

	static async Task<List<FileResult>> Pick(string label, string[] extensions, MediaPickerOptions? options, bool single)
	{
		var limit = single ? 1 : options?.SelectionLimit ?? 1;
		var files = await OpenFileDialog.PickAsync(options?.Title, EssentialsFormats.DialogFilter(label, extensions), multiple: limit != 1);
		return limit > 0 ? files.Take(limit).ToList() : files;
	}
}
