namespace SampleLibrary;

/// <summary>A greeting from the platform: TypeScript in the browser, native code elsewhere.</summary>
public static partial class Greeter
{
	public static Task<string> GreetAsync(string name) => PlatformGreetAsync(name);

	private static partial Task<string> PlatformGreetAsync(string name);
}
