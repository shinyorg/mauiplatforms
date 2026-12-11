using System.Runtime.InteropServices;
using Microsoft.Maui.Platform.MauiGraphics.Windows.Interop;

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>The Win32 calls only the Essentials need (the host's interop covers windows, input and the shell).</summary>
static unsafe partial class EssentialsInterop
{
	[LibraryImport("kernel32.dll")]
	public static partial int GetSystemPowerStatus(SYSTEM_POWER_STATUS* status);

	[LibraryImport("kernel32.dll")]
	public static partial uint SetThreadExecutionState(uint flags);

	[LibraryImport("gdi32.dll")]
	public static partial int GetDeviceCaps(nint hdc, int index);

	[LibraryImport("crypt32.dll", SetLastError = true)]
	public static partial int CryptProtectData(DATA_BLOB* dataIn, char* description, DATA_BLOB* entropy, nint reserved, nint prompt, uint flags, DATA_BLOB* dataOut);

	[LibraryImport("crypt32.dll", SetLastError = true)]
	public static partial int CryptUnprotectData(DATA_BLOB* dataIn, char** description, DATA_BLOB* entropy, nint reserved, nint prompt, uint flags, DATA_BLOB* dataOut);

	[LibraryImport("kernel32.dll")]
	public static partial nint LocalFree(nint memory);

	[LibraryImport("user32.dll")]
	public static partial nint GetForegroundWindow();

	[LibraryImport("comdlg32.dll")]
	public static partial int GetOpenFileNameW(OPENFILENAMEW* dialog);

	[LibraryImport("comdlg32.dll")]
	public static partial uint CommDlgExtendedError();

	public const uint ES_CONTINUOUS = 0x80000000;
	public const uint ES_DISPLAY_REQUIRED = 0x00000002;
	public const uint ES_SYSTEM_REQUIRED = 0x00000001;
	public const int VREFRESH = 116;
	public const uint CRYPTPROTECT_UI_FORBIDDEN = 0x1;

	/// <summary>Opens a URI or file with its default handler (the shell's "open" verb).</summary>
	public static bool ShellOpen(string target)
	{
		// ShellExecute returns a value greater than 32 on success.
		var result = Shell32.ShellExecuteW(0, "open", target, null, null, WinApi.SW_SHOWNORMAL);
		return result > 32;
	}

	/// <summary>DPAPI, scoped to the current user: only this Windows account can decrypt.</summary>
	public static byte[]? Protect(byte[] data, bool protect)
	{
		fixed (byte* bytes = data)
		{
			var input = new DATA_BLOB { Size = (uint)data.Length, Data = bytes };
			var output = new DATA_BLOB();
			var ok = protect
				? CryptProtectData(&input, null, null, 0, 0, CRYPTPROTECT_UI_FORBIDDEN, &output)
				: CryptUnprotectData(&input, null, null, 0, 0, CRYPTPROTECT_UI_FORBIDDEN, &output);
			if (ok == 0)
				return null;
			try
			{
				return new ReadOnlySpan<byte>(output.Data, (int)output.Size).ToArray();
			}
			finally
			{
				LocalFree((nint)output.Data);
			}
		}
	}
}

[StructLayout(LayoutKind.Sequential)]
struct SYSTEM_POWER_STATUS
{
	public byte ACLineStatus;
	public byte BatteryFlag;
	public byte BatteryLifePercent;
	public byte SystemStatusFlag;
	public uint BatteryLifeTime;
	public uint BatteryFullLifeTime;
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct DATA_BLOB
{
	public uint Size;
	public byte* Data;
}
