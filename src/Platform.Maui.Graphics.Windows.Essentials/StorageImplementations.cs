using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>Where an unpackaged Win32 app keeps its files: %LOCALAPPDATA%\{ApplicationId}.</summary>
static class WindowsAppPaths
{
	public static string Data(IAppInfo appInfo)
	{
		var invalid = Path.GetInvalidFileNameChars();
		var name = new string(appInfo.PackageName.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray());
		var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), string.IsNullOrWhiteSpace(name) ? "app" : name);
		Directory.CreateDirectory(root);
		return root;
	}
}

/// <summary>
/// A JSON file of string values per preference set (preferences.json, or preferences.{sharedName}.json) in the app's
/// data folder, cached in memory and rewritten whole (through a temporary file) on every change. Values are stored as
/// invariant-culture strings and parsed back by the type of the default value, as MAUI's other implementations do.
/// Read and written with JsonDocument / Utf8JsonWriter: no serializer, no reflection.
/// </summary>
sealed class PreferencesImplementation(string folder) : IPreferences
{
	readonly object _lock = new();
	readonly Dictionary<string, Dictionary<string, string>> _sets = new();

	public bool ContainsKey(string key, string? sharedName = null)
	{
		lock (_lock)
			return Set(sharedName).ContainsKey(key);
	}

	public void Remove(string key, string? sharedName = null)
	{
		lock (_lock)
		{
			if (Set(sharedName).Remove(key))
				Save(sharedName);
		}
	}

	public void Clear(string? sharedName = null)
	{
		lock (_lock)
		{
			Set(sharedName).Clear();
			Save(sharedName);
		}
	}

	public void Set<T>(string key, T value, string? sharedName = null)
	{
		lock (_lock)
		{
			var set = Set(sharedName);
			var text = Format(value);
			if (text is null)
				set.Remove(key);
			else
				set[key] = text;
			Save(sharedName);
		}
	}

	public T Get<T>(string key, T defaultValue, string? sharedName = null)
	{
		string? text;
		lock (_lock)
		{
			if (!Set(sharedName).TryGetValue(key, out text))
				return defaultValue;
		}
		return Parse(text, defaultValue);
	}

	static string? Format<T>(T value) => value switch
	{
		null => null,
		string s => s,
		bool b => b ? "true" : "false",
		int i => i.ToString(CultureInfo.InvariantCulture),
		long l => l.ToString(CultureInfo.InvariantCulture),
		double d => d.ToString("R", CultureInfo.InvariantCulture),
		float f => f.ToString("R", CultureInfo.InvariantCulture),
		DateTime dt => dt.ToBinary().ToString(CultureInfo.InvariantCulture),
		DateTimeOffset dto => dto.ToString("O", CultureInfo.InvariantCulture),
		_ => throw new NotSupportedException("Preferences store strings, numbers, booleans and dates only."),
	};

	static T Parse<T>(string text, T defaultValue)
	{
		object? value = defaultValue switch
		{
			bool => text == "true",
			int => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : defaultValue,
			long => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l : defaultValue,
			double => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : defaultValue,
			float => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : defaultValue,
			DateTime => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var binary) ? DateTime.FromBinary(binary) : defaultValue,
			DateTimeOffset => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto) ? dto : defaultValue,
			_ => text,
		};
		return value is T result ? result : defaultValue;
	}

	string FilePath(string? sharedName)
	{
		if (string.IsNullOrWhiteSpace(sharedName))
			return Path.Combine(folder, "preferences.json");
		var invalid = Path.GetInvalidFileNameChars();
		var safe = new string(sharedName.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray());
		return Path.Combine(folder, $"preferences.{safe}.json");
	}

	Dictionary<string, string> Set(string? sharedName)
	{
		var name = sharedName ?? string.Empty;
		if (!_sets.TryGetValue(name, out var set))
		{
			set = Load(FilePath(sharedName));
			_sets[name] = set;
		}
		return set;
	}

	static Dictionary<string, string> Load(string path)
	{
		var set = new Dictionary<string, string>();
		if (!File.Exists(path))
			return set;
		try
		{
			using var document = JsonDocument.Parse(File.ReadAllBytes(path));
			foreach (var property in document.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String))
				set[property.Name] = property.Value.GetString()!;
		}
		catch (JsonException)
		{
			// A damaged file starts over empty rather than failing the app.
		}
		return set;
	}

	void Save(string? sharedName)
	{
		var path = FilePath(sharedName);
		using var buffer = new MemoryStream();
		using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
		{
			writer.WriteStartObject();
			foreach (var (key, value) in Set(sharedName))
				writer.WriteString(key, value);
			writer.WriteEndObject();
		}
		var temp = path + ".tmp";
		File.WriteAllBytes(temp, buffer.ToArray());
		File.Move(temp, path, overwrite: true);
	}
}

/// <summary>
/// Secure storage with DPAPI (CryptProtectData, current-user scope): each value is encrypted so only this Windows
/// account can read it, and the encrypted values are kept base64 in securestorage.json in the app's data folder.
/// </summary>
sealed class SecureStorageImplementation(string folder) : ISecureStorage
{
	readonly PreferencesImplementation _store = new(folder);
	const string SetName = "securestorage";

	public Task<string?> GetAsync(string key)
	{
		var encrypted = _store.Get<string?>(key, null, SetName);
		if (encrypted is null)
			return Task.FromResult<string?>(null);
		var bytes = EssentialsInterop.Protect(Convert.FromBase64String(encrypted), protect: false);
		return Task.FromResult(bytes is null ? null : Encoding.UTF8.GetString(bytes));
	}

	public Task SetAsync(string key, string value)
	{
		ArgumentNullException.ThrowIfNull(value);
		var bytes = EssentialsInterop.Protect(Encoding.UTF8.GetBytes(value), protect: true)
			?? throw new InvalidOperationException("DPAPI could not encrypt the value.");
		_store.Set(key, Convert.ToBase64String(bytes), SetName);
		return Task.CompletedTask;
	}

	public bool Remove(string key)
	{
		var existed = _store.ContainsKey(key, SetName);
		_store.Remove(key, SetName);
		return existed;
	}

	public void RemoveAll() => _store.Clear(SetName);
}

/// <summary>App data and cache under %LOCALAPPDATA%\{ApplicationId}; package files next to the executable.</summary>
sealed class FileSystemImplementation(IAppInfo appInfo) : IFileSystem
{
	string? _root;

	string Root => _root ??= WindowsAppPaths.Data(appInfo);

	public string CacheDirectory => Directory.CreateDirectory(Path.Combine(Root, "Cache")).FullName;

	public string AppDataDirectory => Directory.CreateDirectory(Path.Combine(Root, "Data")).FullName;

	public Task<Stream> OpenAppPackageFileAsync(string filename)
	{
		var path = PackagePath(filename);
		return File.Exists(path)
			? Task.FromResult<Stream>(File.OpenRead(path))
			: Task.FromException<Stream>(new FileNotFoundException("The app package has no such file.", filename));
	}

	public Task<bool> AppPackageFileExistsAsync(string filename) => Task.FromResult(File.Exists(PackagePath(filename)));

	static string PackagePath(string filename)
	{
		ArgumentNullException.ThrowIfNull(filename);
		return Path.Combine(AppContext.BaseDirectory, filename.Replace('/', Path.DirectorySeparatorChar));
	}
}
