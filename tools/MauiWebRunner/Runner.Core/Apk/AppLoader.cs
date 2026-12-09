using System.Buffers.Binary;
using System.Reflection;
using MetadataReader = System.Reflection.Metadata.MetadataReader;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace MauiApkRunner.Apk;

/// <summary>
/// Finds the MAUI app inside an APK's assemblies, retargets it from Android to the browser, and loads
/// it. Its dependencies load from the APK on demand, except the platform ones (the BCL, MAUI, Mono.Android,
/// AndroidX): the runner's own builds of those are already loaded, or there is nothing to stand in for them.
/// </summary>
public sealed class AppLoader
{
	// Assemblies the runner provides (its net11.0 builds), or that only make sense on Android.
	static readonly string[] PlatformPrefixes =
	[
		"System.", "Microsoft.Maui", "Microsoft.Win32.", "Microsoft.VisualBasic", "Microsoft.CSharp",
		"Mono.Android", "Java.Interop", "Xamarin.", "_Microsoft.Android", "Microsoft.Android",
		"GoogleGson", "Square.", "Jsr305Binding",
		"Microsoft.iOS", "Microsoft.MacCatalyst", "Microsoft.tvOS", "Microsoft.macOS", "_",
	];

	static readonly string[] PlatformNames = ["System", "mscorlib", "netstandard", "WindowsBase"];

	// Assemblies whose types only exist on a device platform (Android or Apple).
	static readonly string[] AndroidScopes =
	[
		"Mono.Android", "Java.Interop", "_Microsoft.Android.Resource.Designer",
		"Microsoft.iOS", "Microsoft.MacCatalyst", "Microsoft.tvOS", "Microsoft.macOS",
	];

	// MAUI's per-platform entry points, which the net11.0 build of Microsoft.Maui doesn't have.
	static readonly string[] PlatformBaseTypes =
	[
		"Microsoft.Maui.MauiAppCompatActivity", "Microsoft.Maui.MauiApplication",
		"Microsoft.Maui.MauiUIApplicationDelegate", "Microsoft.Maui.MauiUISceneDelegate",
		"Microsoft.Maui.MauiWinUIApplication",
	];

	readonly AppPackage _apk;
	readonly Type _shim;
	readonly Action<string> _log;
	readonly HashSet<string> _loading = new(StringComparer.OrdinalIgnoreCase);

	/// <param name="shim">
	/// The renderer's static shim class: UseMauiApp&lt;TApp&gt;(MauiAppBuilder), UseMauiApp&lt;TApp&gt;(MauiAppBuilder,
	/// Func&lt;IServiceProvider, TApp&gt;) and Build(MauiAppBuilder), which the app's calls are pointed at.
	/// </param>
	public AppLoader(AppPackage apk, Type shim, Action<string> log)
	{
		_apk = apk;
		_shim = shim;
		_log = log;
	}

	public Assembly? AppAssembly { get; private set; }

	public MethodInfo? CreateMauiApp { get; private set; }

	public Assembly Load()
	{
		var appName = FindAppAssembly()
			?? throw new InvalidOperationException("No MAUI app found: no assembly in the APK has a static CreateMauiApp() method.");
		_log($"App assembly: {appName}");

		AssemblyLoadContext.Default.Resolving += Resolve;

		var image = AssemblyStore.Decompress(_apk.Assemblies[appName]);
		ThrowIfIlStripped(appName, image);
		var rewritten = Retarget(image);
		AppAssembly = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(rewritten));

		CreateMauiApp = AppAssembly.GetTypes()
			.Select(t => t.GetMethod("CreateMauiApp", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, Type.EmptyTypes))
			.FirstOrDefault(m => m is not null && m.ReturnType.FullName == "Microsoft.Maui.Hosting.MauiApp")
			?? throw new InvalidOperationException($"{appName} has no static MauiApp CreateMauiApp().");
		_log($"Entry point: {CreateMauiApp.DeclaringType!.FullName}.CreateMauiApp()");
		return AppAssembly;
	}

	static bool IsPlatformAssembly(string name)
	{
		var simple = Path.GetFileNameWithoutExtension(name);
		return PlatformNames.Contains(simple, StringComparer.OrdinalIgnoreCase)
			|| PlatformPrefixes.Any(p => simple.StartsWith(p, StringComparison.OrdinalIgnoreCase))
			|| name.EndsWith(".r2r.dll", StringComparison.OrdinalIgnoreCase)
			|| name.Contains('/'); // satellite resource assemblies (culture/X.resources.dll)
	}

	/// <summary>
	/// The app assembly is the one with a type declaring a static CreateMauiApp(), MAUI's MauiProgram convention.
	/// Read from metadata only: nothing is loaded.
	/// </summary>
	string? FindAppAssembly()
	{
		var candidates = _apk.Assemblies.Keys.Where(n => !IsPlatformAssembly(n)).ToList();
		_log($"Candidate (non-platform) assemblies: {string.Join(", ", candidates)}");
		return candidates.FirstOrDefault(name => HasCreateMauiApp(AssemblyStore.Decompress(_apk.Assemblies[name])));
	}

	/// <summary>
	/// Release iOS builds (CoreCLR ReadyToRun with PublishReadyToRunStripILBodies, or Mono AOT with
	/// EnableAssemblyILStripping) keep the metadata but point every method at one shared stub: there is no
	/// code left to run anywhere but in the native image.
	/// </summary>
	void ThrowIfIlStripped(string name, byte[] image)
	{
		using var pe = new PEReader(new MemoryStream(image));
		var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
		var bodies = md.MethodDefinitions
			.Select(h => md.GetMethodDefinition(h).RelativeVirtualAddress)
			.Where(rva => rva != 0)
			.ToList();
		var distinct = bodies.Distinct().Count();
		_log($"{name}: {bodies.Count} method bodies, {distinct} distinct");
		if (bodies.Count >= 8 && distinct * 4 < bodies.Count)
			throw new NotSupportedException(
				$"The IL in {name} was stripped ({bodies.Count} methods share {distinct} bodies): only the native code is left, which can't run in a browser. " +
				"Release iOS builds do this by default. Rebuild with -p:PublishReadyToRunStripILBodies=false (CoreCLR, .NET 11) " +
				"or -p:EnableAssemblyILStripping=false (Mono AOT), or use a Debug build.");
	}

	static bool HasCreateMauiApp(byte[] image)
	{
		using var pe = new PEReader(new MemoryStream(image));
		var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
		return md.TypeDefinitions
			.SelectMany(t => md.GetTypeDefinition(t).GetMethods())
			.Select(m => md.GetMethodDefinition(m))
			.Any(m => md.StringComparer.Equals(m.Name, "CreateMauiApp") && m.Attributes.HasFlag(System.Reflection.MethodAttributes.Static));
	}

	MethodInfo ShimMethod(string name, int parameters) =>
		_shim.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.SingleOrDefault(m => m.Name == name && m.GetParameters().Length == parameters)
		?? throw new InvalidOperationException($"{_shim.FullName} has no public static {name} with {parameters} parameter(s).");

	/// <summary>
	/// Rewrites the app assembly for the browser:
	///  - UseMauiApp&lt;App&gt;() goes to the renderer's shim (UseMauiAppWeb or UseMauiAppSkiaWeb, plus its essentials),
	///  - MauiAppBuilder.Build() goes through the shim's Build, which adds the renderer's companions (Shiny, SkiaSharp, Maps),
	///  - platform-only types (MainActivity, MainApplication, Resource, AppDelegate...) are removed,
	///  - the ReadyToRun native code goes: the image is written back IL-only.
	/// </summary>
	byte[] Retarget(byte[] image)
	{
		var resolver = new ApkAssemblyResolver(_apk);
		var module = ModuleDefinition.ReadModule(new MemoryStream(image), new ReaderParameters
		{
			ReadingMode = ReadingMode.Immediate,
			AssemblyResolver = resolver,
			ReadSymbols = false,
		});

		var removed = RemoveAndroidTypes(module);
		_log(removed.Count > 0 ? $"Removed platform-only types: {string.Join(", ", removed)}" : "No platform-only types to remove");

		var shimSimple = module.ImportReference(ShimMethod("UseMauiApp", 1));
		var shimFactory = module.ImportReference(ShimMethod("UseMauiApp", 2));

		var calls = module.GetTypes()
			.SelectMany(t => t.Methods)
			.Where(m => m.HasBody)
			.SelectMany(m => m.Body.Instructions.Select(i => (Method: m, Instruction: i)))
			.Where(x => x.Instruction.OpCode == OpCodes.Call && IsUseMauiApp(x.Instruction.Operand))
			.ToList();

		foreach (var (method, instruction) in calls)
		{
			var original = (GenericInstanceMethod)instruction.Operand;
			var target = original.Parameters.Count == 1 ? shimSimple : shimFactory;
			var replacement = new GenericInstanceMethod(target);
			replacement.GenericArguments.Add(original.GenericArguments[0]);
			instruction.Operand = replacement;
			_log($"Retargeted {method.DeclaringType.Name}.{method.Name}: UseMauiApp<{original.GenericArguments[0].Name}>() -> {_shim.FullName}.UseMauiApp");
		}
		if (calls.Count == 0)
			_log("Warning: no UseMauiApp<TApp>() call found; the app may not start on the web backend");

		// MauiAppBuilder.Build() -> MauiShim.Build(builder): the instance call's receiver becomes the argument.
		var shimBuild = module.ImportReference(ShimMethod("Build", 1));
		var builds = module.GetTypes()
			.SelectMany(t => t.Methods)
			.Where(m => m.HasBody)
			.SelectMany(m => m.Body.Instructions)
			.Where(i => (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) && IsBuilderBuild(i.Operand))
			.ToList();
		foreach (var instruction in builds)
		{
			instruction.OpCode = OpCodes.Call;
			instruction.Operand = shimBuild;
		}
		_log($"Retargeted {builds.Count} MauiAppBuilder.Build() call(s) to add web companions");

		ShimContext.AppReferences = module.AssemblyReferences.Select(r => r.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		ShimContext.Log = _log;

		// Written back as a plain IL-only image, without the ReadyToRun header.
		module.Attributes = ModuleAttributes.ILOnly;
		module.Architecture = TargetArchitecture.I386;

		var output = new MemoryStream();
		module.Write(output);
		return output.ToArray();
	}

	static bool IsUseMauiApp(object? operand) =>
		operand is GenericInstanceMethod { Name: "UseMauiApp" } m &&
		m.DeclaringType.Name == "AppHostBuilderExtensions" &&
		m.Parameters.Count is 1 or 2;

	static bool IsBuilderBuild(object? operand) =>
		operand is MethodReference { Name: "Build", HasThis: true, Parameters.Count: 0 } m &&
		m.DeclaringType.FullName == "Microsoft.Maui.Hosting.MauiAppBuilder";

	static List<string> RemoveAndroidTypes(ModuleDefinition module)
	{
		var doomed = module.Types.Where(IsAndroidType).ToList();
		doomed.ForEach(t => module.Types.Remove(t));

		// Code that still points at a removed type (iOS's Program.Main hands typeof(AppDelegate) to UIApplication.Main)
		// can't run here anyway: its body becomes "throw new PlatformNotSupportedException()".
		var removedNames = doomed.SelectMany(AllNested).Select(t => t.FullName).ToHashSet(StringComparer.Ordinal);
		var throwCtor = module.ImportReference(typeof(PlatformNotSupportedException).GetConstructor(Type.EmptyTypes)!);
		module.GetTypes()
			.SelectMany(t => t.Methods)
			.Where(m => m.HasBody && m.Body.Instructions.Any(i => ReferencesAny(i.Operand, removedNames)))
			.ToList()
			.ForEach(m => StubOut(m, throwCtor));

		var attributes = module.Assembly.CustomAttributes.Where(a => IsAndroidScope(a.AttributeType.Scope)).ToList();
		attributes.ForEach(a => module.Assembly.CustomAttributes.Remove(a));
		return doomed.Select(t => t.FullName).ToList();
	}

	static IEnumerable<TypeDefinition> AllNested(TypeDefinition type) =>
		type.NestedTypes.SelectMany(AllNested).Prepend(type);

	static bool ReferencesAny(object? operand, HashSet<string> types) => operand switch
	{
		GenericInstanceType g => types.Contains(g.ElementType.FullName) || g.GenericArguments.Any(a => ReferencesAny(a, types)),
		TypeReference t => types.Contains(t.GetElementType().FullName),
		GenericInstanceMethod gm => ReferencesAny(gm.DeclaringType, types) || gm.GenericArguments.Any(a => ReferencesAny(a, types)),
		MemberReference m => ReferencesAny(m.DeclaringType, types),
		_ => false,
	};

	static void StubOut(MethodDefinition method, MethodReference throwCtor)
	{
		var body = method.Body;
		body.Instructions.Clear();
		body.ExceptionHandlers.Clear();
		body.Variables.Clear();
		var il = body.GetILProcessor();
		il.Emit(OpCodes.Newobj, throwCtor);
		il.Emit(OpCodes.Throw);
	}

	static bool IsAndroidType(TypeDefinition type) =>
		type.BaseType is { } baseType &&
		(IsAndroidScope(baseType.Scope) || PlatformBaseTypes.Contains(baseType.FullName));

	static bool IsAndroidScope(IMetadataScope scope) =>
		AndroidScopes.Contains(scope.Name) || scope.Name.StartsWith("Xamarin.", StringComparison.Ordinal);

	Assembly? Resolve(AssemblyLoadContext context, AssemblyName name)
	{
		var file = $"{name.Name}.dll";
		if (IsPlatformAssembly(file) || !_apk.Assemblies.TryGetValue(file, out var data) || !_loading.Add(file))
			return null;

		_log($"Loading {file} from the APK");
		return context.LoadFromStream(new MemoryStream(MakeIlOnly(AssemblyStore.Decompress(data))));
	}

	/// <summary>
	/// A .NET 11 Android APK's assemblies are ReadyToRun components (IL plus a pointer into a composite native
	/// image). The IL is complete; clearing the R2R header leaves an ordinary IL-only assembly for Mono to load.
	/// </summary>
	static byte[] MakeIlOnly(byte[] image)
	{
		var headers = new PEHeaders(new MemoryStream(image));
		if (headers.CorHeader is null || headers.CorHeaderStartOffset < 0)
			return image;

		var copy = (byte[])image.Clone();
		var cor = copy.AsSpan(headers.CorHeaderStartOffset);
		// IMAGE_COR20_HEADER: Flags at +16, ManagedNativeHeader directory at +64.
		var flags = BinaryPrimitives.ReadUInt32LittleEndian(cor[16..]);
		const uint IlOnly = 0x1, IlLibrary = 0x4;
		BinaryPrimitives.WriteUInt32LittleEndian(cor[16..], (flags | IlOnly) & ~IlLibrary);
		BinaryPrimitives.WriteUInt64LittleEndian(cor[64..], 0);
		return copy;
	}
}

/// <summary>Resolves references from the APK's own assemblies, so Cecil can read and write the app module.</summary>
sealed class ApkAssemblyResolver(AppPackage apk) : DefaultAssemblyResolver
{
	readonly Dictionary<string, AssemblyDefinition> _cache = new(StringComparer.OrdinalIgnoreCase);

	public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
	{
		if (_cache.TryGetValue(name.Name, out var cached))
			return cached;
		if (!apk.Assemblies.TryGetValue($"{name.Name}.dll", out var data))
			throw new AssemblyResolutionException(name);

		var definition = AssemblyDefinition.ReadAssembly(new MemoryStream(AssemblyStore.Decompress(data)), new ReaderParameters { AssemblyResolver = this });
		_cache[name.Name] = definition;
		return definition;
	}
}
