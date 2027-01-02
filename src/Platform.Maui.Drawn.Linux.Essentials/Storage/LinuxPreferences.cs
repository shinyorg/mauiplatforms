// Adapted from dotnet/maui-labs (platforms/Linux.Gtk4/src/Linux.Gtk4.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using System.Globalization;
using System.Text.Json;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.Drawn.Linux.Storage;

/// <summary>
/// Preferences as JSON files under $XDG_CONFIG_HOME/&lt;app&gt;/ (one per shared name). Values are the types .NET MAUI's
/// Preferences supports, stored as invariant strings and written with Utf8JsonWriter: no serializer, no reflection.
/// </summary>
public class LinuxPreferences : IPreferences
{
	private readonly object _lock = new();

	// The app's id, from whichever drawn backend's Linux host runs it (each writes its own runtime config key).
	static readonly string[] s_applicationIdKeys =
	[
		"Platform.Maui.Skia.ApplicationId",
		"Platform.Maui.Impeller.ApplicationId",
		"Platform.Maui.Graphics.ApplicationId",
	];

	internal static string AppFolderName => s_applicationIdKeys
		.Select(static key => AppContext.GetData(key) as string)
		.FirstOrDefault(static id => id is { Length: > 0 }) ?? AppDomain.CurrentDomain.FriendlyName;

	private static string GetFilePath(string? sharedName)
	{
		var configDir = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
		if (string.IsNullOrEmpty(configDir))
			configDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
		var appDir = Path.Combine(configDir, AppFolderName);
		Directory.CreateDirectory(appDir);
		var fileName = string.IsNullOrEmpty(sharedName) ? "preferences.json" : $"preferences.{sharedName}.json";
		return Path.Combine(appDir, fileName);
	}

	private static Dictionary<string, string> Load(string? sharedName)
	{
		var path = GetFilePath(sharedName);
		if (!File.Exists(path))
			return new();
		try
		{
			using var document = JsonDocument.Parse(File.ReadAllBytes(path));
			return document.RootElement.EnumerateObject()
				.Where(p => p.Value.ValueKind == JsonValueKind.String)
				.ToDictionary(p => p.Name, p => p.Value.GetString() ?? string.Empty);
		}
		catch (Exception)
		{
			return new();
		}
	}

	private static void Save(string? sharedName, Dictionary<string, string> data)
	{
		var path = GetFilePath(sharedName);
		using var stream = File.Create(path);
		using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
		writer.WriteStartObject();
		foreach (var (key, value) in data)
			writer.WriteString(key, value);
		writer.WriteEndObject();
	}

	public bool ContainsKey(string key, string? sharedName)
	{
		lock (_lock)
			return Load(sharedName).ContainsKey(key);
	}

	public void Remove(string key, string? sharedName)
	{
		lock (_lock)
		{
			var data = Load(sharedName);
			if (data.Remove(key))
				Save(sharedName, data);
		}
	}

	public void Clear(string? sharedName)
	{
		lock (_lock)
			Save(sharedName, new());
	}

	public void Set<T>(string key, T value, string? sharedName)
	{
		lock (_lock)
		{
			var data = Load(sharedName);
			var text = Format(value);
			if (text is null)
				data.Remove(key);
			else
				data[key] = text;
			Save(sharedName, data);
		}
	}

	public T Get<T>(string key, T defaultValue, string? sharedName)
	{
		lock (_lock)
		{
			var data = Load(sharedName);
			if (!data.TryGetValue(key, out var text))
				return defaultValue;
			try
			{
				return Parse(text, defaultValue);
			}
			catch (Exception)
			{
				return defaultValue;
			}
		}
	}

	static string? Format<T>(T value) => value switch
	{
		null => null,
		string s => s,
		bool b => b ? "true" : "false",
		DateTime dt => dt.ToBinary().ToString(CultureInfo.InvariantCulture),
		DateTimeOffset dto => dto.ToString("O", CultureInfo.InvariantCulture),
		IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
		_ => value.ToString(),
	};

	static T Parse<T>(string text, T defaultValue)
	{
		var invariant = CultureInfo.InvariantCulture;
		object? value = typeof(T) switch
		{
			var t when t == typeof(string) => text,
			var t when t == typeof(bool) => bool.Parse(text),
			var t when t == typeof(int) => int.Parse(text, invariant),
			var t when t == typeof(long) => long.Parse(text, invariant),
			var t when t == typeof(double) => double.Parse(text, invariant),
			var t when t == typeof(float) => float.Parse(text, invariant),
			var t when t == typeof(DateTime) => DateTime.FromBinary(long.Parse(text, invariant)),
			var t when t == typeof(DateTimeOffset) => DateTimeOffset.Parse(text, invariant),
			_ => null,
		};
		return value is T typed ? typed : defaultValue;
	}
}
