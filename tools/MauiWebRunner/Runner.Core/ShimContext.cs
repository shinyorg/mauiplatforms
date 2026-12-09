namespace MauiApkRunner;

/// <summary>What the loader learns about the app, for the renderer's shim to pick the companions it needs.</summary>
public static class ShimContext
{
	/// <summary>The app assembly's references, set by the loader.</summary>
	public static HashSet<string> AppReferences { get; set; } = new(StringComparer.OrdinalIgnoreCase);

	public static Action<string> Log { get; set; } = _ => { };

	/// <summary>
	/// Whether the app uses a library: it references it, or configuring the app loaded it (a library's own UseXxx()
	/// pulls in the libraries under it).
	/// </summary>
	public static bool Uses(string assembly) =>
		AppReferences.Contains(assembly)
		|| AppDomain.CurrentDomain.GetAssemblies().Any(a => string.Equals(a.GetName().Name, assembly, StringComparison.OrdinalIgnoreCase));
}
