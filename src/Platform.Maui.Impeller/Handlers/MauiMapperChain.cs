namespace Microsoft.Maui.Platform.Impeller.Handlers;

/// <summary>
/// Chains one of .NET MAUI's own handler mappers (<c>Microsoft.Maui.Handlers.EntryHandler.Mapper</c> and friends)
/// after a Impeller handler's mapper, so the customizations apps add there with <c>AppendToMapping</c> run on the drawn
/// backend too.
/// </summary>
/// <remarks>
/// Only the keys apps add are exposed. The ones .NET MAUI and Controls register themselves are for the native
/// platforms: the Impeller handler maps those properties, and many of those mappings are typed on .NET MAUI's concrete
/// handler classes, which a Impeller handler isn't. <see cref="SealFrameworkKeys"/> records them when the app builder is
/// set up (after <c>UseMauiApp</c> and before any app code runs).
/// </remarks>
internal sealed class MauiMapperChain(IPropertyMapper inner) : IPropertyMapper
{
	static readonly Dictionary<IPropertyMapper, HashSet<string>> s_frameworkKeys = new(ReferenceEqualityComparer.Instance);

	public static IPropertyMapper Of(IPropertyMapper mauiMapper) => new MauiMapperChain(mauiMapper);

	/// <summary>The .NET MAUI mappers the Impeller handlers chain; their current keys are .NET MAUI's own.</summary>
	internal static void SealFrameworkKeys()
	{
		Seal(Microsoft.Maui.Handlers.EntryHandler.Mapper);
		Seal(Microsoft.Maui.Handlers.EditorHandler.Mapper);
		Seal(Microsoft.Maui.Handlers.SearchBarHandler.Mapper);
		Seal(Microsoft.Maui.Handlers.LabelHandler.Mapper);
		Seal(Microsoft.Maui.Handlers.SliderHandler.Mapper);
		Seal(Microsoft.Maui.Handlers.SwitchHandler.Mapper);
		Seal(Microsoft.Maui.Handlers.CheckBoxHandler.Mapper);
		Seal(Microsoft.Maui.Handlers.PickerHandler.Mapper);
		Seal(Microsoft.Maui.Handlers.DatePickerHandler.Mapper);
		Seal(Microsoft.Maui.Handlers.TimePickerHandler.Mapper);

		static void Seal(IPropertyMapper mapper)
		{
			if (!s_frameworkKeys.ContainsKey(mapper))
				s_frameworkKeys[mapper] = new HashSet<string>(mapper.GetKeys(), StringComparer.Ordinal);
		}
	}

	bool IsFrameworkKey(string key) => s_frameworkKeys.TryGetValue(inner, out var keys) && keys.Contains(key);

	public Action<IElementHandler, IElement>? GetProperty(string key) => IsFrameworkKey(key) ? null : inner.GetProperty(key);

	public IEnumerable<string> GetKeys() => inner.GetKeys().Where(key => !IsFrameworkKey(key));

	public void UpdateProperties(IElementHandler elementHandler, IElement virtualView)
	{
		foreach (var key in GetKeys())
			UpdateProperty(elementHandler, virtualView, key);
	}

	public void UpdateProperty(IElementHandler elementHandler, IElement virtualView, string property)
		=> GetProperty(property)?.Invoke(elementHandler, virtualView);
}
