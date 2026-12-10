using Microsoft.Maui.Graphics.Text;
using Microsoft.Maui.Platform.TvOS;
using UIKit;

namespace Sample.Gallery.Backend;

/// <summary>
/// Canvas checks for the tvOS backend: attributed text (superscript, subscript, a bulleted list), shadows under a
/// rotation (they fall the same way on screen, as on iOS), a photo with an EXIF orientation drawn upright, and Select
/// on a focused GraphicsView raising StartInteraction/EndInteraction.
/// </summary>
public class BackendCanvasPage : ContentPage
{
    public BackendCanvasPage()
    {
        Background = Theme.PageBackground;
        var drawable = new CanvasChecks();
        var view = new GraphicsView { Drawable = drawable, HeightRequest = 640 };
        view.GestureRecognizers.Add(new TapGestureRecognizer());
        view.StartInteraction += (_, e) => { drawable.Started++; view.Invalidate(); };
        view.EndInteraction += (_, e) => { drawable.Ended++; view.Invalidate(); };

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, Theme.Gutter * 0.6),
            Spacing = 16,
            Children = { Theme.Eyebrow("Platform.Maui.TvOS · TvOSCanvas", Theme.Cyan), Theme.Title("Canvas"), view },
        };
        Loaded += (_, _) => Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(300), () => Shiny.Maui.Controls.TvOS.TvFocus.Focus(view));
    }

    sealed class CanvasChecks : IDrawable
    {
        public int Started;
        public int Ended;
        Microsoft.Maui.Graphics.IImage? photo;

        public void Draw(ICanvas canvas, RectF rect)
        {
            canvas.FillColor = Theme.Surface;
            canvas.FillRoundedRectangle(rect, 24);

            // attributed text
            var text = "E = mc2 and H2O\nThings to pack:\nTowel\nGuide\nTea";
            var runs = new List<IAttributedTextRun>
            {
                new AttributedTextRun(6, 1, new TextAttributes { [TextAttribute.Superscript] = "true" }),
                new AttributedTextRun(13, 1, new TextAttributes { [TextAttribute.Subscript] = "true" }),
                new AttributedTextRun(16, 15, new TextAttributes { [TextAttribute.Bold] = "true" }),
                new AttributedTextRun(32, 15, new TextAttributes { [TextAttribute.UnorderedList] = "true" }),
            };
            canvas.FontColor = Colors.White;
            canvas.FontSize = 34;
            canvas.DrawText(new AttributedText(text, runs), 40, 30, 600, 400);

            // shadows under rotation: all three fall down and to the right on screen
            for (var i = 0; i < 3; i++)
            {
                canvas.SaveState();
                canvas.Translate(760 + i * 230, 180);
                canvas.Rotate(i * 40);
                canvas.SetShadow(new SizeF(14, 14), 10, Colors.Black.WithAlpha(0.7f));
                canvas.FillColor = Theme.Violet;
                canvas.FillRoundedRectangle(-70, -70, 140, 140, 18);
                canvas.RestoreState();
            }

            // a photo stored sideways with an EXIF "rotate right" orientation, drawn upright
            photo ??= Sideways();
            if (photo != null)
                canvas.DrawImage(photo, 1460, 60, 160, 240);
            canvas.FontSize = 22;
            canvas.FontColor = Theme.TextSecondary;
            canvas.DrawString("EXIF: upright arrow", 1430, 320, 220, 30, HorizontalAlignment.Center, VerticalAlignment.Top);

            canvas.FontSize = 30;
            canvas.FontColor = Colors.White;
            canvas.DrawString($"Select → StartInteraction {Started} · EndInteraction {Ended}", 40, 560, rect.Width - 80, 50, HorizontalAlignment.Left, VerticalAlignment.Top);
        }

        // an upward arrow, stored rotated a quarter turn left with orientation Right, so it only reads upright when the
        // orientation is applied
        static Microsoft.Maui.Graphics.IImage? Sideways()
        {
            using var renderer = new UIGraphicsImageRenderer(new CoreGraphics.CGSize(240, 160));
            var stored = renderer.CreateImage(ctx =>
            {
                UIColor.FromRGB(0x22, 0xD3, 0xEE).SetFill();
                ctx.FillRect(new CoreGraphics.CGRect(0, 0, 240, 160));
                UIColor.Black.SetFill();
                using var path = new UIBezierPath();
                // an arrow pointing left in storage: shown upright once rotated right
                path.MoveTo(new CoreGraphics.CGPoint(30, 80));
                path.AddLineTo(new CoreGraphics.CGPoint(110, 20));
                path.AddLineTo(new CoreGraphics.CGPoint(110, 60));
                path.AddLineTo(new CoreGraphics.CGPoint(210, 60));
                path.AddLineTo(new CoreGraphics.CGPoint(210, 100));
                path.AddLineTo(new CoreGraphics.CGPoint(110, 100));
                path.AddLineTo(new CoreGraphics.CGPoint(110, 140));
                path.ClosePath();
                path.Fill();
            });
            var oriented = UIImage.FromImage(stored.CGImage!, 1, UIImageOrientation.Right);
            return new Microsoft.Maui.Platform.TvOS.TvOSImage(oriented);
        }
    }
}
