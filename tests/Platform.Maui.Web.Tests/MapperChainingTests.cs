namespace Microsoft.Maui.Platform.Web.Tests;

/// <summary>
/// Apps customize controls through .NET MAUI's own mappers (EntryHandler.Mapper.AppendToMapping and friends). The web
/// handlers chain those mappers after their own, so the customizations run in the browser too.
/// </summary>
// These read and write .NET MAUI's shared static mappers, which building a MAUI app also writes to; running them
// alongside the "MAUI app" tests intermittently threw "Collection was modified" from PropertyMapper.GetKeys.
[Collection("MAUI app")]
public class MapperChainingTests
{
	[Fact]
	public void MappingsAppendedToMauisEntryMapperReachTheWebHandler()
	{
		const string key = nameof(MappingsAppendedToMauisEntryMapperReachTheWebHandler);
		Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping(key, (_, _) => { });

		Assert.Contains(key, Handlers.EntryHandler.Mapper.GetKeys());
		Assert.NotNull(Handlers.EntryHandler.Mapper.GetProperty(key));
	}

	[Fact]
	public void TheWebMappingWinsForBuiltInProperties()
	{
		// Text is mapped by both; the web handler's own mapping must be the one that runs.
		var web = ((IPropertyMapper)Handlers.EntryHandler.Mapper).GetProperty(nameof(IEntry.Text));
		var maui = ((IPropertyMapper)Microsoft.Maui.Handlers.EntryHandler.Mapper).GetProperty(nameof(IEntry.Text));
		Assert.NotNull(web);
		Assert.NotSame(maui, web);
	}

	[Fact]
	public void MauisOwnMappingsAreNotChained()
	{
		// Built-in keys are .NET MAUI's native mappings (often typed on its concrete handler classes); only keys the app
		// adds afterwards are chained.
		Handlers.MauiMapperChain.SealFrameworkKeys();
		var chained = Handlers.MauiMapperChain.Of(Microsoft.Maui.Handlers.PickerHandler.Mapper);
		Assert.DoesNotContain(nameof(IPicker.Title), chained.GetKeys());
		Assert.Null(chained.GetProperty(nameof(IPicker.Title)));
	}

	[Theory]
	[InlineData(typeof(Handlers.EntryHandler), typeof(Microsoft.Maui.Handlers.IEntryHandler))]
	[InlineData(typeof(Handlers.EditorHandler), typeof(Microsoft.Maui.Handlers.IEditorHandler))]
	[InlineData(typeof(Handlers.SearchBarHandler), typeof(Microsoft.Maui.Handlers.ISearchBarHandler))]
	[InlineData(typeof(Handlers.LabelHandler), typeof(Microsoft.Maui.Handlers.ILabelHandler))]
	[InlineData(typeof(Handlers.SliderHandler), typeof(Microsoft.Maui.Handlers.ISliderHandler))]
	[InlineData(typeof(Handlers.SwitchHandler), typeof(Microsoft.Maui.Handlers.ISwitchHandler))]
	[InlineData(typeof(Handlers.CheckBoxHandler), typeof(Microsoft.Maui.Handlers.ICheckBoxHandler))]
	[InlineData(typeof(Handlers.PickerHandler), typeof(Microsoft.Maui.Handlers.IPickerHandler))]
	[InlineData(typeof(Handlers.DatePickerHandler), typeof(Microsoft.Maui.Handlers.IDatePickerHandler))]
	[InlineData(typeof(Handlers.TimePickerHandler), typeof(Microsoft.Maui.Handlers.ITimePickerHandler))]
	public void WebHandlersImplementMauisHandlerInterfaces(Type webHandler, Type mauiInterface)
		=> Assert.True(mauiInterface.IsAssignableFrom(webHandler), $"{webHandler.Name} should implement {mauiInterface.Name}");
}
