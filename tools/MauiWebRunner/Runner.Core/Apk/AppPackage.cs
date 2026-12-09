using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace MauiApkRunner.Apk;

/// <summary>
/// The parts of a packaged .NET MAUI app the runner needs: its managed assemblies, its raw assets and fonts
/// (MauiAsset / MauiFont) and its images (MauiImage). Reads Android APKs and iOS IPAs.
/// </summary>
public sealed class AppPackage
{
	static readonly string[] AbiPreference = ["arm64-v8a", "x86_64", "armeabi-v7a", "x86"];

	// res/drawable-<density>: the densest one wins, as the browser scales down well.
	static readonly string[] DensityPreference = ["xxxhdpi", "xxhdpi", "xhdpi", "hdpi", "mdpi", "nodpi", ""];

	public Dictionary<string, byte[]> Assemblies { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Files to serve next to the page, by the name the app asks for (e.g. "OpenSans-Regular.ttf", "dotnet_bot.png").</summary>
	public Dictionary<string, byte[]> WebFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Where the assemblies came from (an assembly store, loose files...), for the log.</summary>
	public string AssemblySource { get; private set; } = "none";

	public string? Abi { get; private set; }

	/// <summary>"APK" or "IPA".</summary>
	public string Kind { get; private set; } = "APK";

	public static AppPackage Read(byte[] file)
	{
		using var zip = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
		var package = new AppPackage();

		var appBundle = FindAppBundle(zip);
		if (appBundle is not null)
		{
			package.Kind = "IPA";
			package.ReadIpa(zip, appBundle);
			return package;
		}

		package.ReadAssemblies(zip);
		package.ReadAssets(zip);
		package.ReadImages(zip);
		return package;
	}

	// An IPA is a zip with the app bundle at Payload/<Name>.app/.
	static string? FindAppBundle(ZipArchive zip) => zip.Entries
		.Select(e => e.FullName)
		.Where(n => n.StartsWith("Payload/", StringComparison.Ordinal))
		.Select(n => n.IndexOf(".app/", StringComparison.Ordinal) is var i and > 0 ? n[..(i + 5)] : null)
		.FirstOrDefault(n => n is not null && n.IndexOf('/', "Payload/".Length) == n.Length - 1);

	// Bundle files that are iOS machinery, not the app's MauiAsset / MauiFont / MauiImage items.
	static readonly string[] IpaSkipExtensions = [".dll", ".plist", ".car", ".xcprivacy", ".mobileprovision", ".pdb"];

	void ReadIpa(ZipArchive zip, string bundle)
	{
		// .NET for iOS keeps loose assemblies at the bundle root (CoreCLR ReadyToRun on .NET 11: IL plus a
		// composite native image in Frameworks/<App>.r2r.framework). Satellite assemblies sit in culture folders.
		var rootFiles = zip.Entries
			.Where(e => e.FullName.StartsWith(bundle, StringComparison.Ordinal) && e.Length > 0)
			.Select(e => (Entry: e, Path: e.FullName[bundle.Length..]))
			.ToList();

		foreach (var (entry, path) in rootFiles.Where(f => f.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && !f.Path.StartsWith("Frameworks/", StringComparison.Ordinal)))
			Assemblies[path] = ReadAll(entry);
		AssemblySource = $"{bundle}*.dll";

		// Everything else at the root that isn't iOS machinery: fonts, raw assets, images. Folders (lproj,
		// storyboards, frameworks, culture folders, _CodeSignature) and the executable (no extension) are skipped.
		var files = rootFiles
			.Where(f => !f.Path.Contains('/'))
			.Where(f => Path.HasExtension(f.Path))
			.Where(f => !IpaSkipExtensions.Contains(Path.GetExtension(f.Path), StringComparer.OrdinalIgnoreCase))
			.ToList();

		// MauiImage items come as name.png, name@2x.png and name@3x.png (and ~ipad variants): the densest is served as name.png.
		var images = files
			.Where(f => IsRaster(f.Path))
			.Select(f => (f.Entry, Name: IpaImageName(f.Path, out var scale), Scale: scale))
			.GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
			.Select(g => g.OrderByDescending(x => x.Scale).First());
		foreach (var image in images)
		{
			var bytes = ReadAll(image.Entry);
			// Xcode crushes PNGs into Apple's CgBI variant, which only Apple's decoder reads.
			WebFiles[image.Name] = CgbiPng.IsCgbi(bytes) ? CgbiPng.ToStandard(bytes) : bytes;
		}

		foreach (var (entry, path) in files.Where(f => !IsRaster(f.Path) && f.Path != "AboutAssets.txt" && f.Path != "PkgInfo"))
			WebFiles[path] = ReadAll(entry);
	}

	// "dotnet_bot@3x.png" -> "dotnet_bot.png" (scale 3); "appicon76x76@2x~ipad.png" -> "appicon76x76.png" (scale 2).
	static string IpaImageName(string file, out int scale)
	{
		var ext = Path.GetExtension(file);
		var name = Path.GetFileNameWithoutExtension(file);
		var tilde = name.IndexOf('~');
		if (tilde >= 0)
			name = name[..tilde];
		scale = 1;
		var at = name.LastIndexOf('@');
		if (at >= 0 && name.EndsWith('x') && int.TryParse(name.AsSpan(at + 1, name.Length - at - 2), out var s))
		{
			scale = s;
			name = name[..at];
		}
		return name + ext;
	}

	void ReadAssemblies(ZipArchive zip)
	{
		var entries = zip.Entries.ToDictionary(e => e.FullName, StringComparer.Ordinal);

		// .NET 9+: one assembly store per ABI, an ELF shared library whose "payload" section is the store
		// (lib/<abi>/libassembly-store.so on .NET 11, lib/<abi>/libassemblies.<abi>.blob.so on .NET 9/10).
		var abi = AbiPreference.FirstOrDefault(a => entries.Keys.Any(k => IsStoreEntry(k, a)));
		if (abi is not null)
		{
			var entry = entries.First(e => IsStoreEntry(e.Key, abi)).Value;
			Abi = abi;
			AssemblySource = entry.FullName;
			AssemblyStore.Read(ReadAll(entry), Assemblies);
			return;
		}

		// .NET 8 and earlier: assemblies/assemblies.blob, or loose assemblies/*.dll (optionally XALZ-compressed).
		if (entries.TryGetValue("assemblies/assemblies.blob", out var blob))
		{
			AssemblySource = blob.FullName;
			AssemblyStore.Read(ReadAll(blob), Assemblies);
			var abiBlob = AbiPreference
				.Select(a => $"assemblies/assemblies.{a}.blob")
				.FirstOrDefault(entries.ContainsKey);
			if (abiBlob is not null)
				AssemblyStore.Read(ReadAll(entries[abiBlob]), Assemblies);
			return;
		}

		var loose = zip.Entries
			.Where(e => e.FullName.StartsWith("assemblies/", StringComparison.Ordinal))
			.Where(e => e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
			.ToList();
		AssemblySource = loose.Count > 0 ? "assemblies/*.dll" : "none";
		foreach (var e in loose)
			Assemblies[e.FullName["assemblies/".Length..]] = AssemblyStore.Decompress(ReadAll(e));
	}

	static bool IsStoreEntry(string name, string abi) =>
		name.StartsWith($"lib/{abi}/", StringComparison.Ordinal) &&
		(name.EndsWith("/libassembly-store.so", StringComparison.Ordinal) ||
		 (name.Contains("/libassemblies.", StringComparison.Ordinal) && name.EndsWith(".blob.so", StringComparison.Ordinal)));

	void ReadAssets(ZipArchive zip)
	{
		// MauiAsset and MauiFont items land in assets/ under their logical names.
		var assets = zip.Entries
			.Where(e => e.FullName.StartsWith("assets/", StringComparison.Ordinal) && e.Length > 0)
			.Where(e => !e.FullName.EndsWith("/AboutAssets.txt", StringComparison.Ordinal))
			// Pre-.NET 9 assembly blobs live here too.
			.Where(e => !e.FullName.EndsWith(".blob", StringComparison.Ordinal));
		foreach (var e in assets)
			WebFiles[e.FullName["assets/".Length..]] = ReadAll(e);
	}

	void ReadImages(ZipArchive zip)
	{
		// MauiImage items are rasterised by Resizetizer into res/drawable-<density>/<name>.png. The app asks for
		// "<name>.png" whatever the source was (an SVG included), so that is the name they are served under.
		var candidates = zip.Entries
			.Where(e => e.FullName.StartsWith("res/drawable", StringComparison.Ordinal) || e.FullName.StartsWith("res/mipmap", StringComparison.Ordinal))
			.Where(e => IsRaster(e.Name))
			.Select(e => (Entry: e, Rank: DensityRank(e.FullName)))
			.GroupBy(x => x.Entry.Name, StringComparer.OrdinalIgnoreCase);

		foreach (var group in candidates)
		{
			var best = group.OrderBy(x => x.Rank).First().Entry;
			WebFiles.TryAdd(best.Name, ReadAll(best));
		}
	}

	static bool IsRaster(string name) =>
		name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
		name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
		name.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) ||
		name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);

	static int DensityRank(string path)
	{
		// res/drawable-xxhdpi-v4/x.png -> "xxhdpi"
		var folder = path.Split('/')[1];
		var qualifiers = folder.Split('-').Skip(1).ToArray();
		var index = Array.FindIndex(DensityPreference, d => d.Length > 0 && qualifiers.Contains(d));
		return index >= 0 ? index : DensityPreference.Length - 1;
	}

	static byte[] ReadAll(ZipArchiveEntry entry)
	{
		using var stream = entry.Open();
		var buffer = new byte[entry.Length];
		stream.ReadExactly(buffer);
		return buffer;
	}
}

/// <summary>
/// Reads Xamarin.Android / .NET for Android assembly stores ("XABA"): a header, a hash index, one
/// descriptor per assembly, the assembly names, then the assembly images, each optionally compressed
/// ("XALZ": LZ4 block, .NET 6-10; "XAZS": zstd frame, .NET 11).
/// </summary>
static class AssemblyStore
{
	const uint StoreMagic = 0x41424158;  // "XABA"
	const uint Lz4Magic = 0x5A4C4158;    // "XALZ"
	const uint ZstdMagic = 0x535A4158;   // "XAZS"
	const int HeaderSize = 20;
	const int DescriptorSize = 28;

	public static void Read(byte[] file, Dictionary<string, byte[]> into)
	{
		// In a .so the store sits in the ELF "payload" section, page-aligned: look for the magic.
		var start = FindStore(file);
		if (start < 0)
			throw new InvalidDataException("No assembly store (XABA) found.");

		var store = file.AsSpan(start);
		var version = BinaryPrimitives.ReadUInt32LittleEndian(store[4..]);
		var formatVersion = version & 0xFFFF;
		if (formatVersion < 2)
			throw new NotSupportedException($"Assembly store format v{formatVersion} (.NET 8 or earlier) isn't supported yet.");

		var entryCount = BinaryPrimitives.ReadInt32LittleEndian(store[8..]);
		var indexSize = BinaryPrimitives.ReadInt32LittleEndian(store[16..]);
		var descriptors = HeaderSize + indexSize;
		var names = descriptors + entryCount * DescriptorSize;

		var offset = names;
		for (var i = 0; i < entryCount; i++)
		{
			var length = BinaryPrimitives.ReadInt32LittleEndian(store[offset..]);
			var name = Encoding.UTF8.GetString(store.Slice(offset + 4, length));
			offset += 4 + length;

			var d = store[(descriptors + i * DescriptorSize)..];
			var dataOffset = BinaryPrimitives.ReadInt32LittleEndian(d[4..]);
			var dataSize = BinaryPrimitives.ReadInt32LittleEndian(d[8..]);
			// Images are decompressed lazily: most (the BCL, MAUI's Android build) are never needed.
			into[name] = store.Slice(dataOffset, dataSize).ToArray();
		}
	}

	static int FindStore(byte[] file)
	{
		for (var i = 0; i + 4 <= file.Length; i += 4)
		{
			if (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(i)) == StoreMagic)
				return i;
		}
		return -1;
	}

	public static bool IsCompressed(byte[] data) =>
		data.Length >= 12 && BinaryPrimitives.ReadUInt32LittleEndian(data) is Lz4Magic or ZstdMagic;

	/// <summary>Returns the plain PE image for a (possibly compressed) store entry.</summary>
	public static byte[] Decompress(byte[] data)
	{
		if (!IsCompressed(data))
			return data;

		var magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
		// [magic][descriptor index][uncompressed length][payload]
		var length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8));
		var payload = data.AsSpan(12);
		var output = new byte[length];

		if (magic == ZstdMagic)
		{
			using var zstd = new ZstdSharp.Decompressor();
			var written = zstd.Unwrap(payload, output);
			if (written != length)
				throw new InvalidDataException($"zstd: expected {length} bytes, got {written}.");
		}
		else
		{
			Lz4.DecodeBlock(payload, output);
		}
		return output;
	}
}

/// <summary>An LZ4 block decoder (the raw block format, no frame), enough for XALZ entries.</summary>
static class Lz4
{
	public static void DecodeBlock(ReadOnlySpan<byte> src, Span<byte> dst)
	{
		int s = 0, d = 0;
		while (s < src.Length)
		{
			var token = src[s++];
			var literals = token >> 4;
			if (literals == 15)
				literals += ReadLength(src, ref s);
			src.Slice(s, literals).CopyTo(dst[d..]);
			s += literals;
			d += literals;
			if (s >= src.Length)
				break; // The last sequence has literals only.

			var matchOffset = src[s] | (src[s + 1] << 8);
			s += 2;
			var matchLength = token & 0xF;
			if (matchLength == 15)
				matchLength += ReadLength(src, ref s);
			matchLength += 4;

			// Overlapping copies are how LZ4 encodes runs: copy byte by byte.
			var from = d - matchOffset;
			for (var i = 0; i < matchLength; i++)
				dst[d++] = dst[from + i];
		}
		if (d != dst.Length)
			throw new InvalidDataException($"LZ4: expected {dst.Length} bytes, got {d}.");
	}

	static int ReadLength(ReadOnlySpan<byte> src, ref int s)
	{
		int total = 0, b;
		do
		{
			b = src[s++];
			total += b;
		} while (b == 255);
		return total;
	}
}
