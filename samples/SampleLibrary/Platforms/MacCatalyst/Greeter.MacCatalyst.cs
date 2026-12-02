namespace SampleLibrary;

public static partial class Greeter
{
	private static partial Task<string> PlatformGreetAsync(string name)
		=> Task.FromResult($"Hello {name}, from Mac Catalyst");
}
