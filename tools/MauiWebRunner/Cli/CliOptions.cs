namespace MauiWebRunner.Cli;

/// <summary>A problem to report in one line, without a stack trace.</summary>
sealed class CliException(string message) : Exception(message);

sealed class CliOptions
{
	public string Input { get; private set; } = ".";
	public string Renderer { get; private set; } = "dom";
	public string? Platform { get; private set; }
	public string? Framework { get; private set; }
	public string Configuration { get; private set; } = "Release";
	public int? Port { get; private set; }
	public string? Site { get; private set; }
	public bool OpenBrowser { get; private set; } = true;
	public bool ShowHelp { get; private set; }
	public List<string> BuildArgs { get; } = [];

	static readonly string[] Renderers = ["dom", "skia", "graphics", "impeller", "both"];
	static readonly string[] Platforms = ["android", "ios"];

	public static CliOptions Parse(string[] args)
	{
		var options = new CliOptions();
		var positional = new List<string>();
		var i = 0;
		while (i < args.Length)
		{
			var arg = args[i];
			string Value() => i + 1 < args.Length ? args[++i] : throw new CliException($"{arg} needs a value.");

			switch (arg)
			{
				case "-h" or "--help" or "-?":
					options.ShowHelp = true;
					break;
				case "-r" or "--renderer":
					options.Renderer = OneOf(arg, Value().ToLowerInvariant(), Renderers);
					break;
				case "-p" or "--platform":
					options.Platform = OneOf(arg, Value().ToLowerInvariant(), Platforms);
					break;
				case "-f" or "--framework":
					options.Framework = Value();
					break;
				case "-c" or "--configuration":
					options.Configuration = Value();
					break;
				case "--port":
					options.Port = int.TryParse(Value(), out var port) && port is >= 0 and <= 65535
						? port
						: throw new CliException("--port needs a number from 0 to 65535 (0 picks a free one).");
					break;
				case "--site":
					options.Site = Value();
					break;
				case "--no-browser":
					options.OpenBrowser = false;
					break;
				case "--":
					options.BuildArgs.AddRange(args.Skip(i + 1));
					i = args.Length;
					break;
				default:
					if (arg.StartsWith('-'))
						throw new CliException($"Unknown option {arg} (see --help).");
					positional.Add(arg);
					break;
			}
			i++;
		}

		if (positional.Count > 1)
			throw new CliException($"Expected one path, got {positional.Count}: {string.Join(" ", positional)}");
		if (positional.Count == 1)
			options.Input = positional[0];
		return options;
	}

	static string OneOf(string option, string value, string[] allowed) =>
		allowed.Contains(value) ? value : throw new CliException($"{option} must be one of: {string.Join(", ", allowed)}.");

	public static void PrintUsage() => Console.WriteLine("""
		mauiwebrunner: run a .NET MAUI app in the browser (MAUI Web Runner), from its head project or a built package.

		Usage:
		  mauiwebrunner [path] [options] [-- extra dotnet build arguments]

		  path                    A MAUI project (.csproj, or a folder with one), or an .apk, .ipa or .app.
		                          Default: the current folder.

		Options:
		  -r, --renderer <name>   dom (HTML elements, default), skia (drawn by Skia), graphics (drawn through
		                          Microsoft.Maui.Graphics), impeller (drawn by Flutter's Impeller), or both
		                          (HTML and Skia side by side).
		  -p, --platform <name>   android or ios: which head to build when the project has both.
		                          Default: android (builds anywhere); ios needs a Mac with Xcode.
		  -f, --framework <tfm>   The exact target framework to build, e.g. net10.0-android.
		  -c, --configuration <c> Release (default) or Debug.
		      --port <n>          Port to serve on (default 5733, or a free one if it's taken; 0 = any free one).
		      --site <url|folder> The runner site: a URL (default https://shinyorg.github.io/mauiplatforms/runner/)
		                          or a local build (the dist/ folder of build-site.sh).
		      --no-browser        Don't open the browser.
		  -h, --help              Show this help.

		Examples:
		  mauiwebrunner src/MyApp                      build the Android head and run it
		  mauiwebrunner src/MyApp -p ios -r both       build the iOS head, show both renderers
		  mauiwebrunner MyApp-Signed.apk -r skia       run an APK you already have
		""");
}
