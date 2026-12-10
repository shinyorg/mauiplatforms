using System.Collections;
using Microsoft.Maui.Controls;
using Shiny.Maui.Controls.Collections;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// What the tvOS grid handlers need from Shiny's <see cref="CollectionControlBase"/>, through its public surface only
/// (its own item helpers are internal to the package).
/// </summary>
static class AdaptedItems
{
    public static List<object> List(CollectionControlBase control)
    {
        var items = new List<object>();
        if (control.ItemsSource is IEnumerable source)
        {
            foreach (var item in source)
                items.Add(item);
        }
        return items;
    }

    public static DataTemplate TemplateFor(CollectionControlBase control, object item)
    {
        if (control.ItemTemplateSelector is { } selector)
            return selector.SelectTemplate(item, control);
        return control.ItemTemplate ?? DefaultTemplate;
    }

    static readonly DataTemplate DefaultTemplate = new(() =>
    {
        var label = new Label { FontSize = TvTheme.Current.BodySize, TextColor = TvTheme.Current.TextPrimary, Padding = new(24, 16) };
        label.SetBinding(Label.TextProperty, static (object o) => o);
        return label;
    });

    public static View CreateItemView(CollectionControlBase control, object item, DataTemplate template)
    {
        var content = template.CreateContent();
#pragma warning disable CS0618 // Shiny's own templates accept a ViewCell root
        var view = content as View ?? (content as ViewCell)?.View
#pragma warning restore CS0618
            ?? throw new InvalidOperationException("DataTemplate must produce a View or ViewCell.");
        view.BindingContext = item;
        control.AddLogicalChild(view);
        return view;
    }

    /// <summary>
    /// Select on an item: Shiny's ItemSelected event and <see cref="CollectionControlBase.ItemSelectedCommand"/>, then
    /// the template's own tap commands.
    /// </summary>
    public static void Activate(CollectionControlBase control, object item, int index, View? view)
    {
        ShinyCollectionEvents.RaiseItemSelected(control, item, index);

        if (view == null)
            return;
        foreach (var tap in view.GestureRecognizers.OfType<TapGestureRecognizer>().Where(t => t.Command?.CanExecute(t.CommandParameter) == true))
            tap.Command!.Execute(tap.CommandParameter);
    }

    /// <summary>Items within <see cref="CollectionControlBase.LoadMoreThreshold"/> of the end ask for more (LoadMoreRequested and LoadMoreCommand), once per count.</summary>
    public static void CheckLoadMore(CollectionControlBase control, int index, int count, ref int requestedAt, Func<int> currentCount)
    {
        if (count == 0 || index < count - control.LoadMoreThreshold || requestedAt == count)
            return;
        requestedAt = count;
        // out of the collection view's display pass (the app usually adds the items right away), and only if no items
        // arrived meanwhile: a page still being added one item at a time asks again once its end shows
        CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            if (currentCount() == count)
                ShinyCollectionEvents.RaiseLoadMoreRequested(control);
        });
    }

    /// <summary>What VoiceOver reads for an item: the view's description, else its labels, else the item.</summary>
    public static string SpokenText(View view, object item)
    {
        var description = SemanticProperties.GetDescription(view);
        if (!string.IsNullOrWhiteSpace(description))
            return description;

        var labels = AdaptedTree.Descendants(view).Prepend(view).OfType<Label>()
            .Select(l => l.Text)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .ToArray();
        return labels.Length > 0 ? string.Join(", ", labels) : item.ToString() ?? string.Empty;
    }
}
