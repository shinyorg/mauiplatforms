using System.Runtime.InteropServices;
using Microsoft.Maui.Platform.Impeller.Windows.Interop;

namespace Microsoft.Maui.Platform.Impeller.Windows;

/// <summary>
/// The system's fonts through DirectWrite's system font collection, as Windows apps find them: a family, weight and
/// style resolve to a font file and face index (for a variable font such as Segoe UI Variable, the weight is set on its
/// wght axis), and characters the chosen font lacks come from the faces Windows itself falls back to for each script
/// (Segoe UI Emoji, Segoe UI Symbol, Microsoft YaHei, Yu Gothic, Malgun Gothic, Nirmala UI...), then any installed
/// family that has the character.
/// </summary>
public sealed unsafe partial class WindowsFontProvider : IImpellerFontProvider
{
	// IDWriteFactory
	static readonly Guid IID_IDWriteFactory = new("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
	// IDWriteLocalFontFileLoader
	static readonly Guid IID_IDWriteLocalFontFileLoader = new("b2d9f3ec-c9fe-4a11-a2ec-d86208f7c0a2");

	const int DWRITE_FONT_STRETCH_NORMAL = 5;
	const int DWRITE_FONT_STYLE_NORMAL = 0;
	const int DWRITE_FONT_STYLE_ITALIC = 2;

	/// <summary>The fallback faces Windows uses (its font linking and DirectWrite's fallback), in that order.</summary>
	static readonly string[] FallbackFamilies =
	[
		"Segoe UI", "Segoe UI Emoji", "Segoe UI Symbol", "Segoe UI Historic", "Microsoft YaHei UI", "Microsoft YaHei",
		"Microsoft JhengHei UI", "Yu Gothic UI", "Meiryo UI", "Malgun Gothic", "Nirmala UI", "Leelawadee UI", "Ebrima",
		"Gadugi", "Javanese Text", "Myanmar Text", "Mongolian Baiti", "Microsoft Himalaya", "Microsoft Yi Baiti",
		"Microsoft New Tai Lue", "Microsoft Tai Le", "Sylfaen", "Cambria Math", "Segoe Fluent Icons",
		"Segoe MDL2 Assets", "SimSun-ExtB", "Arial Unicode MS",
	];

	readonly object _gate = new();
	readonly Dictionary<(string Family, int Weight, bool Italic), Typeface?> _families = new();
	readonly Dictionary<(string Path, int Index, int Weight), Typeface?> _files = new();
	readonly Dictionary<(int Codepoint, int Weight, bool Italic), Typeface?> _characters = new();
	nint _factory;
	nint _collection;

	public Typeface? MatchFamily(string? family, int weight, bool italic)
	{
		var name = Generic(family ?? "sans-serif");
		var key = (name, weight, italic);
		lock (_gate)
		{
			if (_families.TryGetValue(key, out var cached))
				return cached;
			var font = FindFont(name, weight, italic);
			var result = font == 0 ? null : LoadFont(font, weight);
			Com.Release(font);
			_families[key] = result;
			return result;
		}
	}

	public Typeface? MatchCharacter(int codepoint, int weight, bool italic)
	{
		var key = (codepoint, weight, italic);
		lock (_gate)
		{
			if (_characters.TryGetValue(key, out var cached))
				return cached;
			var result = FallbackFamilies
				.Select(family => CharacterFace(FindFont(family, weight, italic), codepoint, weight))
				.FirstOrDefault(face => face is not null)
				?? Enumerable.Range(0, FamilyCount())
					.Select(i => CharacterFace(FirstMatching(GetFamily(_collection, (uint)i), weight, italic), codepoint, weight))
					.FirstOrDefault(face => face is not null);
			if (result is not null && !result.ContainsGlyph(codepoint))
				result = null;
			_characters[key] = result;
			return result;
		}
	}

	/// <summary>Whether the system collection has a family by this name.</summary>
	public bool HasFamily(string family)
	{
		lock (_gate)
		{
			var font = FindFont(family, 400, false);
			Com.Release(font);
			return font != 0;
		}
	}

	static string Generic(string family) => family switch
	{
		"sans-serif" or "system-ui" or "ui-sans-serif" => "Segoe UI",
		"serif" or "ui-serif" => "Times New Roman",
		"monospace" or "ui-monospace" => "Consolas",
		"cursive" => "Comic Sans MS",
		"fantasy" => "Impact",
		"emoji" => "Segoe UI Emoji",
		_ => family,
	};

	/// <summary>The font of <paramref name="font"/> (released here) as a typeface when it has the character, else null.</summary>
	Typeface? CharacterFace(nint font, int codepoint, int weight)
	{
		if (font == 0)
			return null;
		try
		{
			int exists = 0;
			var hr = ((delegate* unmanaged[Stdcall]<nint, uint, int*, int>)Com.Slot(font, 12))(font, (uint)codepoint, &exists);
			return hr >= 0 && exists != 0 ? LoadFont(font, weight) : null;
		}
		finally
		{
			Com.Release(font);
		}
	}

	nint Collection()
	{
		if (_collection != 0)
			return _collection;
		nint factory = 0;
		var iid = IID_IDWriteFactory;
		if (DWriteCreateFactory(0 /* DWRITE_FACTORY_TYPE_SHARED */, &iid, &factory) < 0 || factory == 0)
			return 0;
		nint collection = 0;
		// IDWriteFactory::GetSystemFontCollection (slot 3)
		if (((delegate* unmanaged[Stdcall]<nint, nint*, int, int>)Com.Slot(factory, 3))(factory, &collection, 0) < 0)
		{
			Com.Release(factory);
			return 0;
		}
		_factory = factory;
		_collection = collection;
		return collection;
	}

	/// <summary>The best face of a family for the weight and style (an IDWriteFont the caller releases), or 0.</summary>
	nint FindFont(string family, int weight, bool italic)
	{
		var collection = Collection();
		if (collection == 0)
			return 0;
		uint index = 0;
		int exists = 0;
		fixed (char* name = family)
		{
			// IDWriteFontCollection::FindFamilyName (slot 5)
			if (((delegate* unmanaged[Stdcall]<nint, char*, uint*, int*, int>)Com.Slot(collection, 5))(collection, name, &index, &exists) < 0 || exists == 0)
				return 0;
		}
		nint fontFamily = 0;
		// IDWriteFontCollection::GetFontFamily (slot 4)
		if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Com.Slot(collection, 4))(collection, index, &fontFamily) < 0)
			return 0;
		return FirstMatching(fontFamily, weight, italic);
	}

	/// <summary>IDWriteFontFamily::GetFirstMatchingFont (slot 7) of <paramref name="fontFamily"/> (released here).</summary>
	static nint FirstMatching(nint fontFamily, int weight, bool italic)
	{
		if (fontFamily == 0)
			return 0;
		nint font = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, int, int, int, nint*, int>)Com.Slot(fontFamily, 7))(
			fontFamily, Math.Clamp(weight, 1, 999), DWRITE_FONT_STRETCH_NORMAL, italic ? DWRITE_FONT_STYLE_ITALIC : DWRITE_FONT_STYLE_NORMAL, &font);
		Com.Release(fontFamily);
		return hr >= 0 ? font : 0;
	}

	/// <summary>How many families the system collection has (IDWriteFontCollection::GetFontFamilyCount, slot 3).</summary>
	int FamilyCount()
	{
		var collection = Collection();
		return collection == 0 ? 0 : (int)((delegate* unmanaged[Stdcall]<nint, uint>)Com.Slot(collection, 3))(collection);
	}

	static nint GetFamily(nint collection, uint index)
	{
		nint family = 0;
		return ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Com.Slot(collection, 4))(collection, index, &family) >= 0 ? family : 0;
	}

	/// <summary>The file and face index of an IDWriteFont, loaded as a typeface (a variable one at the asked weight).</summary>
	Typeface? LoadFont(nint font, int weight)
	{
		nint face = 0;
		// IDWriteFont::CreateFontFace (slot 13)
		if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Slot(font, 13))(font, &face) < 0 || face == 0)
			return null;
		try
		{
			// IDWriteFontFace::GetFiles (slot 4), GetIndex (slot 5)
			uint fileCount = 0;
			var getFiles = (delegate* unmanaged[Stdcall]<nint, uint*, nint*, int>)Com.Slot(face, 4);
			if (getFiles(face, &fileCount, null) < 0 || fileCount == 0)
				return null;
			var files = stackalloc nint[(int)fileCount];
			if (getFiles(face, &fileCount, files) < 0)
				return null;
			var index = (int)((delegate* unmanaged[Stdcall]<nint, uint>)Com.Slot(face, 5))(face);
			var path = FilePath(files[0]);
			for (var i = 0; i < fileCount; i++)
				Com.Release(files[i]);
			return path is null ? null : Load(path, index, weight);
		}
		finally
		{
			Com.Release(face);
		}
	}

	/// <summary>A local font file's path (IDWriteFontFile → its loader as IDWriteLocalFontFileLoader), or null.</summary>
	static string? FilePath(nint file)
	{
		void* key;
		uint keySize;
		// IDWriteFontFile::GetReferenceKey (slot 3), GetLoader (slot 4)
		if (((delegate* unmanaged[Stdcall]<nint, void**, uint*, int>)Com.Slot(file, 3))(file, &key, &keySize) < 0)
			return null;
		nint loader = 0;
		if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Slot(file, 4))(file, &loader) < 0 || loader == 0)
			return null;
		try
		{
			if (Com.QueryInterface(loader, IID_IDWriteLocalFontFileLoader, out var local) < 0 || local == 0)
				return null;
			try
			{
				// IDWriteLocalFontFileLoader::GetFilePathLengthFromKey (slot 4), GetFilePathFromKey (slot 5)
				uint length = 0;
				if (((delegate* unmanaged[Stdcall]<nint, void*, uint, uint*, int>)Com.Slot(local, 4))(local, key, keySize, &length) < 0 || length == 0)
					return null;
				var buffer = new char[length + 1];
				fixed (char* p = buffer)
				{
					if (((delegate* unmanaged[Stdcall]<nint, void*, uint, char*, uint, int>)Com.Slot(local, 5))(local, key, keySize, p, length + 1) < 0)
						return null;
				}
				return new string(buffer, 0, (int)length);
			}
			finally
			{
				Com.Release(local);
			}
		}
		finally
		{
			Com.Release(loader);
		}
	}

	/// <summary>A font file (the face of a collection) as a typeface; a variable one at the asked weight.</summary>
	Typeface? Load(string path, int index, int weight)
	{
		var key = (path, index, weight);
		if (_files.TryGetValue(key, out var cached))
			return cached;
		Typeface? result = null;
		try
		{
			if (File.Exists(path))
				result = Typeface.FromData(File.ReadAllBytes(path), index);
		}
		catch (IOException ex)
		{
			Console.Error.WriteLine($"[maui-impeller] Couldn't read the font {path}: {ex.Message}");
		}
		catch (UnauthorizedAccessException ex)
		{
			Console.Error.WriteLine($"[maui-impeller] Couldn't read the font {path}: {ex.Message}");
		}
		const uint Wght = 0x77676874;
		if (result is not null && result.VariationDesignParameters.Any(a => a.Tag == Wght))
			result = result.Clone([new TypefaceCoordinate(Wght, weight)]);
		_files[key] = result;
		return result;
	}

	[LibraryImport("dwrite.dll")]
	private static partial int DWriteCreateFactory(int factoryType, Guid* iid, nint* factory);
}
