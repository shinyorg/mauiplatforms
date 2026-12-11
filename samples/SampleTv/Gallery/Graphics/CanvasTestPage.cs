using Microsoft.Maui.Graphics.Platform;

namespace Sample.Gallery.Graphics;

/// <summary>
/// The GraphicsView test sheet: eight panels that between them exercise every ICanvas feature the tvOS CoreGraphics
/// canvas implements (strokes, arcs, shapes, gradients, text, clipping, compositing, images and transforms).
/// </summary>
public class CanvasTestPage : ContentPage
{
    readonly CanvasSheetDrawable _images = new(CanvasSheet.Images);
    readonly GraphicsView _imagesView;

    public CanvasTestPage()
    {
        BackgroundColor = Theme.Background;
        Padding = new Thickness(Theme.Gutter, 50, Theme.Gutter, 40);

        var grid = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
            RowDefinitions = { new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 24,
            RowSpacing = 24,
        };

        _imagesView = new GraphicsView { Drawable = _images };
        (string Title, IDrawable Drawable, GraphicsView? View)[] panels =
        [
            ("Strokes", new CanvasSheetDrawable(CanvasSheet.Strokes), null),
            ("Arcs", new CanvasSheetDrawable(CanvasSheet.Arcs), null),
            ("Shapes", new CanvasSheetDrawable(CanvasSheet.Shapes), null),
            ("Gradients", new CanvasSheetDrawable(CanvasSheet.Gradients), null),
            ("Text", new CanvasSheetDrawable(CanvasSheet.Text), null),
            ("Clipping", new CanvasSheetDrawable(CanvasSheet.Clipping), null),
            ("Compositing", new CanvasSheetDrawable(CanvasSheet.Compositing), null),
            ("Images & transforms", _images, _imagesView),
        ];
        for (var i = 0; i < panels.Length; i++)
            grid.Add(Panel(panels[i].Title, panels[i].View ?? new GraphicsView { Drawable = panels[i].Drawable }), i % 4, i / 4);

        var layout = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            RowSpacing = 24,
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        Theme.Eyebrow("GraphicsView · CoreGraphics canvas", Theme.Cyan),
                        new Label { Text = "Canvas test sheet", FontSize = 48, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary },
                    },
                },
            },
        };
        layout.Add(grid, 0, 1);
        Content = layout;

        Loaded += async (_, _) => await LoadArtworkAsync();
    }

    static View Panel(string title, GraphicsView view)
    {
        // The panel's surface is the GraphicsView's own background, painted by the canvas under the drawable.
        view.Background = new LinearGradientBrush(
            [new GradientStop(Theme.SurfaceRaised, 0), new GradientStop(Theme.Surface, 1)],
            new Point(0, 0), new Point(0, 1));

        var panel = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            RowSpacing = 8,
        };
        panel.Add(new Label { Text = title, FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextSecondary });
        panel.Add(new Border
        {
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 },
            Content = view,
        }, 0, 1);
        return panel;
    }

    /// <summary>
    /// Downloads a poster and hands its bytes to Microsoft.Maui.Graphics' platform-neutral PlatformImage, the way a
    /// drawable shared with other platforms loads images; the tvOS canvas decodes it on first draw.
    /// </summary>
    async Task LoadArtworkAsync()
    {
        try
        {
            using var http = new HttpClient();
            var bytes = await http.GetByteArrayAsync(Catalog.Featured.PosterUrl);
            _images.Image = new PlatformImage(bytes);

            // The same bytes through the app's IImageLoadingService (TvOSImage on Apple TV, which can resize).
            if (Handler?.MauiContext?.Services.GetService<IImageLoadingService>() is { } loader)
            {
                using var stream = new MemoryStream(bytes);
                _images.Tile = loader.FromStream(stream).Downsize(40);
            }
            _imagesView.Invalidate();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[graphics-canvas] artwork failed: {ex.Message}");
        }
    }
}
