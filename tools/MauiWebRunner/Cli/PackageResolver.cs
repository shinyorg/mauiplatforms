using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace MauiWebRunner.Cli;

/// <summary>Turns the path given into an .apk or .ipa: as is, zipped (an .app), or built (a MAUI head project).</summary>
static class PackageResolver
{
	public static async Task<string> ResolveAsync(CliOptions options, CancellationToken ct)
	{
		var input = Path.GetFullPath(options.Input);
		var extension = Path.GetExtension(input).ToLowerInvariant();

		if (File.Exists(input) && extension is ".apk" or ".ipa")
			return input;
		if (Directory.Exists(input) && extension == ".app")
			return ZipApp(input);
		if (File.Exists(input) && extension is ".aab")
			throw new CliException("An .aab can't run here: build a single .apk (the default for dotnet build).");

		var project = FindProject(input);
		return await BuildAsync(project, options, ct);
	}

	static string FindProject(string input)
	{
		if (File.Exists(input) && input.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
			return input;
		if (!Directory.Exists(input))
			throw new CliException($"Not found: {input}");

		var projects = Directory.GetFiles(input, "*.csproj");
		return projects.Length switch
		{
			1 => projects[0],
			0 => throw new CliException($"No .csproj in {input}: point at the MAUI app's project, or at an .apk / .ipa."),
			_ => throw new CliException($"Several projects in {input} ({string.Join(", ", projects.Select(Path.GetFileName))}): name the one to build."),
		};
	}

	sealed record Head(string Platform, string Framework, string RuntimeIdentifier);

	static async Task<string> BuildAsync(string project, CliOptions options, CancellationToken ct)
	{
		Out.Step($"Project: {project}");
		var frameworks = await GetFrameworksAsync(project, ct);
		var head = PickHead(frameworks, options);
		if (head.Platform == "ios" && !OperatingSystem.IsMacOS())
			throw new CliException("Building the iOS head needs a Mac with Xcode. Build it there, or use the Android head (-p android).");

		// The flags the runner needs: one .apk with the assemblies inside it (not Fast Deployment), and an iOS build
		// that keeps its IL (Release strips it by default) and needs no signing identity.
		List<string> properties = head.Platform == "android"
			? [$"-p:RuntimeIdentifier={head.RuntimeIdentifier}", "-p:EmbedAssembliesIntoApk=true", "-p:AndroidPackageFormats=apk"]
			: [$"-p:RuntimeIdentifier={head.RuntimeIdentifier}", "-p:EnableCodeSigning=false", "-p:PublishReadyToRunStripILBodies=false", "-p:EnableAssemblyILStripping=false"];

		Out.Step($"Building {head.Framework} ({options.Configuration})");
		var started = DateTime.UtcNow;
		var exit = await RunAsync("dotnet", ["build", project, "-f", head.Framework, "-c", options.Configuration, .. properties, .. options.BuildArgs], echo: true, ct);
		if (exit.Code != 0)
			throw new CliException($"dotnet build failed (exit code {exit.Code}): see the output above.");

		var outDir = await GetOutDirAsync(project, head, options.Configuration, ct);
		return head.Platform == "android" ? FindApk(outDir, started) : ZipApp(FindApp(outDir, started));
	}

	static async Task<string[]> GetFrameworksAsync(string project, CancellationToken ct)
	{
		var result = await RunAsync("dotnet", ["msbuild", project, "-getProperty:TargetFrameworks", "-getProperty:TargetFramework"], echo: false, ct);
		if (result.Code != 0)
			throw new CliException($"Couldn't read {Path.GetFileName(project)}'s target frameworks:{Environment.NewLine}{(result.Output + result.Errors).Trim()}");

		using var json = JsonDocument.Parse(result.Output);
		var properties = json.RootElement.GetProperty("Properties");
		var value = $"{properties.GetProperty("TargetFrameworks").GetString()};{properties.GetProperty("TargetFramework").GetString()}";
		return value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToArray();
	}

	static Head PickHead(string[] frameworks, CliOptions options)
	{
		var heads = frameworks
			.Select(f => f.Contains("-android", StringComparison.OrdinalIgnoreCase) ? new Head("android", f, "android-arm64")
				: f.Contains("-ios", StringComparison.OrdinalIgnoreCase) ? new Head("ios", f, "ios-arm64")
				: null)
			.OfType<Head>()
			.ToList();
		if (heads.Count == 0)
			throw new CliException($"No Android or iOS target in this project (it targets {string.Join(", ", frameworks)}): point at the MAUI app's project.");

		if (options.Framework is { } framework)
			return heads.FirstOrDefault(h => string.Equals(h.Framework, framework, StringComparison.OrdinalIgnoreCase))
				?? throw new CliException($"{framework} isn't an Android or iOS target of this project ({string.Join(", ", heads.Select(h => h.Framework))}).");

		var platform = options.Platform ?? (heads.Any(h => h.Platform == "android") ? "android" : "ios");
		return heads.Where(h => h.Platform == platform).OrderByDescending(h => h.Framework, StringComparer.Ordinal).FirstOrDefault()
			?? throw new CliException($"This project has no {platform} target ({string.Join(", ", heads.Select(h => h.Framework))}).");
	}

	/// <summary>Where the build put its output, as MSBuild computes it (respects artifacts output and custom paths).</summary>
	static async Task<string> GetOutDirAsync(string project, Head head, string configuration, CancellationToken ct)
	{
		var result = await RunAsync("dotnet",
			["msbuild", project, $"-p:TargetFramework={head.Framework}", $"-p:Configuration={configuration}", $"-p:RuntimeIdentifier={head.RuntimeIdentifier}", "-getProperty:OutDir"],
			echo: false, ct);
		var outDir = result.Output.Trim();
		var fullPath = Path.IsPathRooted(outDir) ? outDir : Path.Combine(Path.GetDirectoryName(project)!, outDir);
		return result.Code == 0 && outDir.Length > 0 && Directory.Exists(fullPath)
			? fullPath
			: Path.Combine(Path.GetDirectoryName(project)!, "bin", configuration, head.Framework);
	}

	static string FindApk(string outDir, DateTime builtAfter) =>
		NewestBuilt(Directory.EnumerateFiles(outDir, "*-Signed.apk", SearchOption.AllDirectories).Select(f => new FileInfo(f)), builtAfter)
		?? NewestBuilt(Directory.EnumerateFiles(outDir, "*.apk", SearchOption.AllDirectories).Select(f => new FileInfo(f)), builtAfter)
		?? throw new CliException($"The build finished, but no .apk turned up in {outDir}.");

	static string FindApp(string outDir, DateTime builtAfter) =>
		NewestBuilt(Directory.EnumerateDirectories(outDir, "*.app", SearchOption.AllDirectories)
				.Where(d => !d.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
				.Select(d => new DirectoryInfo(d)), builtAfter)
		?? throw new CliException($"The build finished, but no .app turned up in {outDir}.");

	/// <summary>The newest file or folder; one the build just wrote wins, but an up-to-date build may not touch it.</summary>
	static string? NewestBuilt(IEnumerable<FileSystemInfo> candidates, DateTime builtAfter)
	{
		var newest = candidates.OrderByDescending(c => c.LastWriteTimeUtc).FirstOrDefault();
		if (newest is not null && newest.LastWriteTimeUtc < builtAfter)
			Out.Info($"{newest.Name} is from an earlier build (the build was up to date).");
		return newest?.FullName;
	}

	/// <summary>
	/// An .app folder zipped the way an .ipa is (Payload/X.app/...). Native frameworks are left out: the runner only reads
	/// the assemblies, resources and images.
	/// </summary>
	static string ZipApp(string appDir)
	{
		var name = Path.GetFileNameWithoutExtension(appDir);
		var folder = Path.Combine(Path.GetTempPath(), "mauiwebrunner");
		Directory.CreateDirectory(folder);
		var ipa = Path.Combine(folder, $"{name}.ipa");
		File.Delete(ipa);

		Out.Step($"Packing {Path.GetFileName(appDir)} as {Path.GetFileName(ipa)}");
		using var zip = ZipFile.Open(ipa, ZipArchiveMode.Create);
		var files = Directory.EnumerateFiles(appDir, "*", SearchOption.AllDirectories)
			.Select(f => Path.GetRelativePath(appDir, f).Replace('\\', '/'))
			.Where(f => !f.StartsWith("Frameworks/", StringComparison.Ordinal) && !f.StartsWith("_CodeSignature/", StringComparison.Ordinal));
		foreach (var file in files)
			zip.CreateEntryFromFile(Path.Combine(appDir, file), $"Payload/{name}.app/{file}", CompressionLevel.Fastest);
		return ipa;
	}

	sealed record ProcessResult(int Code, string Output, string Errors);

	static async Task<ProcessResult> RunAsync(string file, IEnumerable<string> arguments, bool echo, CancellationToken ct)
	{
		var start = new ProcessStartInfo(file)
		{
			RedirectStandardOutput = !echo,
			RedirectStandardError = !echo,
			UseShellExecute = false,
		};
		foreach (var argument in arguments)
			start.ArgumentList.Add(argument);

		using var process = Process.Start(start) ?? throw new CliException($"Couldn't start {file}: is the .NET SDK installed?");
		await using var _ = ct.Register(() => process.Kill(entireProcessTree: true));
		var output = echo ? Task.FromResult("") : process.StandardOutput.ReadToEndAsync(ct);
		var error = echo ? Task.FromResult("") : process.StandardError.ReadToEndAsync(ct);
		await process.WaitForExitAsync(ct);
		return new ProcessResult(process.ExitCode, await output, await error);
	}
}
