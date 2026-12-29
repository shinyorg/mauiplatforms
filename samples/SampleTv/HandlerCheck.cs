using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;

namespace Sample;

/// <summary>
/// The tvOS backend registers its handlers itself (Controls' own registrations are for the platforms it was built
/// for), so a control the backend misses has no handler at all and throws when shown. This lists every public
/// view and page type of Microsoft.Maui.Controls that resolves to no handler: the tvOS counterpart of the web's
/// HandlerRegistrationTests, which can't run off a device. A type listed in <see cref="Expected"/> is left to
/// another handler on purpose (or to its own library).
/// </summary>
static class HandlerCheck
{
    // Base classes MAUI has public constructors for but no app shows as they are (their subclasses have handlers)
    static readonly HashSet<string> Expected =
    [
        "Microsoft.Maui.Controls.Page",
        "Microsoft.Maui.Controls.TemplatedPage",
        "Microsoft.Maui.Controls.StructuredItemsView",
        "Microsoft.Maui.Controls.SelectableItemsView",
        "Microsoft.Maui.Controls.GroupableItemsView",
        "Microsoft.Maui.Controls.ReorderableItemsView",
    ];

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "A sample-only diagnostic, run in Debug.")]
    public static void Report(IServiceProvider services)
    {
        var factory = services.GetRequiredService<IMauiHandlersFactory>();
        var missing = typeof(Button).Assembly.GetExportedTypes()
            .Where(t => t is { IsAbstract: false, IsGenericTypeDefinition: false } && typeof(IView).IsAssignableFrom(t))
            .Where(t => t.GetConstructor(Type.EmptyTypes) is not null && !Expected.Contains(t.FullName!))
            // The backend registers its handlers with factories, which name no handler type: resolve one instead.
            .Where(t => Resolve(factory, t) is null)
            .Select(t => t.FullName!)
            .OrderBy(s => s)
            .ToList();

        foreach (var type in missing)
            Console.WriteLine($"[handlers] no handler: {type}");
        Console.WriteLine(missing.Count == 0 ? "[handlers] ok" : $"[handlers] {missing.Count} type(s) without a handler");
    }

    static IElementHandler? Resolve(IMauiHandlersFactory factory, Type type)
    {
        try
        {
            return factory.GetHandler(type);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
