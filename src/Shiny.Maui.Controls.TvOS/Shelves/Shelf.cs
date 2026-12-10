using System.Collections;
using System.Windows.Input;
using Microsoft.Maui.Controls;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>One row of a <see cref="ShelfStack"/>: a title and the items on it, in one card shape.</summary>
public class Shelf : BindableObject
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(Shelf));
    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), typeof(Shelf));
    public static readonly BindableProperty ShapeProperty = BindableProperty.Create(nameof(Shape), typeof(CardShape), typeof(Shelf), CardShape.Poster);
    public static readonly BindableProperty ItemMapperProperty = BindableProperty.Create(nameof(ItemMapper), typeof(Func<object, ITvMediaItem>), typeof(Shelf));
    public static readonly BindableProperty TitlesOnlyWhenFocusedProperty = BindableProperty.Create(nameof(TitlesOnlyWhenFocused), typeof(bool?), typeof(Shelf));
    public static readonly BindableProperty RemainingItemsThresholdProperty = BindableProperty.Create(nameof(RemainingItemsThreshold), typeof(int), typeof(Shelf), -1);
    public static readonly BindableProperty RemainingItemsThresholdReachedCommandProperty = BindableProperty.Create(nameof(RemainingItemsThresholdReachedCommand), typeof(ICommand), typeof(Shelf));

    public Shelf() { }

    public Shelf(string title, IEnumerable items, CardShape shape = CardShape.Poster)
    {
        Title = title;
        ItemsSource = items;
        Shape = shape;
    }

    public string? Title
    {
        get => (string?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The items. An <c>INotifyCollectionChanged</c> source updates the row as it changes.</summary>
    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public CardShape Shape
    {
        get => (CardShape)GetValue(ShapeProperty);
        set => SetValue(ShapeProperty, value);
    }

    /// <summary>Turns this row's items into what the cards show (the stack's <see cref="ShelfStack.ItemMapper"/> when null).</summary>
    public Func<object, ITvMediaItem>? ItemMapper
    {
        get => (Func<object, ITvMediaItem>?)GetValue(ItemMapperProperty);
        set => SetValue(ItemMapperProperty, value);
    }

    /// <summary>Whether card titles show only on focus; by default by shape (landscape cards always show them).</summary>
    public bool? TitlesOnlyWhenFocused
    {
        get => (bool?)GetValue(TitlesOnlyWhenFocusedProperty);
        set => SetValue(TitlesOnlyWhenFocusedProperty, value);
    }

    /// <summary>How many items from the row's end showing a card raises <see cref="RemainingItemsThresholdReached"/> (-1: never).</summary>
    public int RemainingItemsThreshold
    {
        get => (int)GetValue(RemainingItemsThresholdProperty);
        set => SetValue(RemainingItemsThresholdProperty, value);
    }

    public ICommand? RemainingItemsThresholdReachedCommand
    {
        get => (ICommand?)GetValue(RemainingItemsThresholdReachedCommandProperty);
        set => SetValue(RemainingItemsThresholdReachedCommandProperty, value);
    }

    public event EventHandler? RemainingItemsThresholdReached;

    internal bool ResolvedTitlesOnlyWhenFocused => TitlesOnlyWhenFocused ?? ShelfMetrics.TitlesOnlyWhenFocusedFor(Shape);

    internal void SendThresholdReached()
    {
        RemainingItemsThresholdReached?.Invoke(this, EventArgs.Empty);
        if (RemainingItemsThresholdReachedCommand?.CanExecute(null) == true)
            RemainingItemsThresholdReachedCommand.Execute(null);
    }
}
