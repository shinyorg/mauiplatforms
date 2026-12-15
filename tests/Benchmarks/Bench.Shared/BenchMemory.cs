using System.Globalization;
using System.Runtime.InteropServices;

namespace Bench;

/// <summary>
/// The process's memory: the physical footprint on Apple platforms (task_info TASK_VM_INFO phys_footprint, what Xcode
/// and the OS's memory limits use), the resident set on Android and Linux (VmRSS), plus the managed heap everywhere.
/// </summary>
public static class BenchMemory
{
	public static string SnapshotJson()
	{
		var managed = GC.GetTotalMemory(false);
		var heap = GC.GetGCMemoryInfo().HeapSizeBytes;
		var process = ProcessBytes();
		return string.Create(CultureInfo.InvariantCulture,
			$"{{\"processMB\":{BenchTrace.Json(process / 1048576.0)},\"managedMB\":{BenchTrace.Json(managed / 1048576.0)},\"gcHeapMB\":{BenchTrace.Json(heap / 1048576.0)}}}");
	}

	static double ProcessBytes()
	{
		try
		{
			if (OperatingSystem.IsIOS() || OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsTvOS())
				return ApplePhysFootprint();
			if (OperatingSystem.IsAndroid() || OperatingSystem.IsLinux())
				return LinuxRss();
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[bench] memory: {ex.Message}");
		}
		return double.NaN;
	}

	static double LinuxRss() => File.ReadLines("/proc/self/status")
		.Where(l => l.StartsWith("VmRSS:", StringComparison.Ordinal))
		.Select(l => double.Parse(l["VmRSS:".Length..].Replace("kB", "").Trim(), CultureInfo.InvariantCulture) * 1024)
		.DefaultIfEmpty(double.NaN)
		.First();

	const string LibSystem = "/usr/lib/libSystem.dylib";

	static double ApplePhysFootprint()
	{
		const int TASK_VM_INFO = 22, PhysFootprintOffset = 144;
		var lib = NativeLibrary.Load(LibSystem);
		var task = Marshal.ReadInt32(NativeLibrary.GetExport(lib, "mach_task_self_"));
		var buffer = Marshal.AllocHGlobal(1024);
		try
		{
			var count = 1024 / 4;
			if (task_info(task, TASK_VM_INFO, buffer, ref count) != 0 || count * 4 < PhysFootprintOffset + 8)
				return double.NaN;
			return Marshal.ReadInt64(buffer, PhysFootprintOffset);
		}
		finally
		{
			Marshal.FreeHGlobal(buffer);
		}
	}

	[DllImport(LibSystem)]
	static extern int task_info(int task, int flavor, nint info, ref int count);
}
