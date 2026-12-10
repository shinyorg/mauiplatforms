using System.Runtime.CompilerServices;
using CoreFoundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform.TvOS;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>The material behind a glass surface on Apple TV.</summary>
public enum TvGlassStyle
{
    /// <summary>Liquid Glass on tvOS 26 and later, the dark system blur before it.</summary>
    Automatic,
    /// <summary>Liquid Glass (<c>UIGlassEffect</c>, regular); the dark blur before tvOS 26.</summary>
    Glass,
    /// <summary>Clear Liquid Glass: thinner, lets more of the artwork through; the light blur before tvOS 26.</summary>
    ClearGlass,
    /// <summary>The standard system blur, following the TV's appearance.</summary>
    Regular,
    /// <summary>A heavier, more opaque system blur.</summary>
    Prominent,
    /// <summary>Dark blur.</summary>
    Dark,
    /// <summary>The darkest blur (tvOS only), for text over bright artwork.</summary>
    ExtraDark,
    /// <summary>Light blur.</summary>
    Light,
}

/// <summary>
/// Real backdrop blur and Liquid Glass on Apple TV, for Shiny's <see cref="FrostedGlassView"/> (which UseShinyTvControls
/// gives a native handler) and, through the attached <see cref="StyleProperty"/>, for any Border, layout or ContentView.
/// </summary>
public static class TvGlass
{
    /// <summary>
    /// The material. On a <see cref="FrostedGlassView"/> it picks the effect (Automatic by default); on any other view
    /// setting it puts that material behind the view's content. Give such a view a transparent background, or its
    /// fill covers the glass.
    /// </summary>
    public static readonly BindableProperty StyleProperty = BindableProperty.CreateAttached(
        "Style", typeof(TvGlassStyle?), typeof(TvGlass), null, propertyChanged: OnStyleChanged);

    /// <summary>The corner radius of an attached glass surface (FrostedGlassView uses its own CornerRadius).</summary>
    public static readonly BindableProperty CornerRadiusProperty = BindableProperty.CreateAttached(
        "CornerRadius", typeof(double), typeof(TvGlass), 0d, propertyChanged: OnStyleChanged);

    /// <summary>A colour washed over an attached glass surface; null for none.</summary>
    public static readonly BindableProperty TintProperty = BindableProperty.CreateAttached(
        "Tint", typeof(Color), typeof(TvGlass), null, propertyChanged: OnStyleChanged);

    public static TvGlassStyle? GetStyle(BindableObject view) => (TvGlassStyle?)view.GetValue(StyleProperty);
    public static void SetStyle(BindableObject view, TvGlassStyle? value) => view.SetValue(StyleProperty, value);
    public static double GetCornerRadius(BindableObject view) => (double)view.GetValue(CornerRadiusProperty);
    public static void SetCornerRadius(BindableObject view, double value) => view.SetValue(CornerRadiusProperty, value);
    public static Color? GetTint(BindableObject view) => (Color?)view.GetValue(TintProperty);
    public static void SetTint(BindableObject view, Color? value) => view.SetValue(TintProperty, value);

    /// <summary>Whether this TV draws Liquid Glass (tvOS 26 and later).</summary>
    public static bool IsLiquidGlassSupported => OperatingSystem.IsTvOSVersionAtLeast(26);

    /// <summary>The effect for <paramref name="style"/> on this TV.</summary>
    public static UIVisualEffect CreateEffect(TvGlassStyle style, UIColor? tint = null)
    {
        if (OperatingSystem.IsTvOSVersionAtLeast(26) && style is TvGlassStyle.Automatic or TvGlassStyle.Glass or TvGlassStyle.ClearGlass)
        {
            var glass = UIGlassEffect.Create(style == TvGlassStyle.ClearGlass ? UIGlassEffectStyle.Clear : UIGlassEffectStyle.Regular);
            if (tint != null)
                glass.TintColor = tint;
            return glass;
        }

        return UIBlurEffect.FromStyle(style switch
        {
            TvGlassStyle.Regular => UIBlurEffectStyle.Regular,
            TvGlassStyle.Prominent => UIBlurEffectStyle.Prominent,
            TvGlassStyle.ExtraDark => UIBlurEffectStyle.ExtraDark,
            TvGlassStyle.Light or TvGlassStyle.ClearGlass => UIBlurEffectStyle.Light,
            _ => UIBlurEffectStyle.Dark,
        });
    }

    internal static void Shape(UIVisualEffectView pane, double cornerRadius)
    {
        var radius = (nfloat)Math.Max(0, cornerRadius);
        if (OperatingSystem.IsTvOSVersionAtLeast(26))
            pane.CornerConfiguration = UICornerConfiguration.CreateUniformCorners(UICornerRadius.CreateFixed(radius));
        pane.Layer.CornerRadius = radius;
        pane.Layer.CornerCurve = CoreAnimation.CACornerCurve.Continuous;
        pane.ClipsToBounds = radius > 0;
    }

    // ── attached glass on any view ───────────────────────────────────────

    static readonly ConditionalWeakTable<VisualElement, Attachment> Attachments = new();

    static void OnStyleChanged(BindableObject bindable, object oldValue, object newValue)
    {
        // FrostedGlassView reads the style in its own handler
        if (bindable is FrostedGlassView frosted)
        {
            frosted.Handler?.UpdateValue(nameof(StyleProperty));
            return;
        }
        if (bindable is not VisualElement element)
            return;

        if (GetStyle(element) == null)
        {
            if (Attachments.TryGetValue(element, out var existing))
            {
                existing.Detach();
                Attachments.Remove(element);
            }
            return;
        }

        var attachment = Attachments.GetValue(element, e => new Attachment(e));
        attachment.Apply();
    }

    sealed class Attachment
    {
        readonly WeakReference<VisualElement> owner;
        UIVisualEffectView? pane;

        public Attachment(VisualElement element)
        {
            owner = new WeakReference<VisualElement>(element);
            element.HandlerChanged += (_, _) => Apply();
            element.PropertyChanged += (_, e) =>
            {
                // a content swap clears the native subviews, and layouts insert children by index
                if (e.PropertyName is "Content" or "Width" or "Height")
                    Apply();
            };
            if (element is Layout layout)
            {
                layout.ChildAdded += (_, _) => Apply();
                layout.ChildRemoved += (_, _) => Apply();
            }
        }

        public void Apply()
        {
            if (!owner.TryGetTarget(out var element) || element.Handler?.PlatformView is not UIView host || GetStyle(element) is not { } style)
                return;

            pane ??= new UIVisualEffectView
            {
                AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
                UserInteractionEnabled = false,
            };
            pane.Effect = CreateEffect(style, GetTint(element) is { } tint ? TvTheme.ToUI(tint) : null);
            Shape(pane, GetCornerRadius(element));

            // after the handler's own subview changes for this pass
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (pane == null)
                    return;
                pane.Frame = host.Bounds;
                if (pane.Superview != host)
                    host.InsertSubview(pane, 0);
                else
                    host.SendSubviewToBack(pane);
            });
        }

        public void Detach()
        {
            pane?.RemoveFromSuperview();
            pane = null;
        }
    }
}

/// <summary>
/// The native view behind <see cref="FrostedGlassView"/> on Apple TV: a <see cref="UIVisualEffectView"/> (Liquid Glass
/// or a system blur) at the back, a tint over it, and the view's MAUI content on top.
/// </summary>
public class TvFrostedGlassPlatformView : TvOSContainerView
{
    public TvFrostedGlassPlatformView()
    {
        ClipsToBounds = false;
        Pane = new UIVisualEffectView
        {
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
            UserInteractionEnabled = false,
        };
        Tint = new UIView
        {
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
            UserInteractionEnabled = false,
        };
        Pane.ContentView.AddSubview(Tint);
        AddSubview(Pane);
    }

    public UIVisualEffectView Pane { get; }
    public UIView Tint { get; }

    /// <summary>The hosted MAUI content's native view.</summary>
    public UIView? ContentPlatformView { get; private set; }

    public void SetContent(UIView? content)
    {
        if (ContentPlatformView == content)
            return;
        ContentPlatformView?.RemoveFromSuperview();
        ContentPlatformView = content;
        if (content != null)
            AddSubview(content);
    }

    public override void LayoutSubviews()
    {
        Pane.Frame = Bounds;
        Tint.Frame = Pane.ContentView.Bounds;
        base.LayoutSubviews();
    }
}

/// <summary>
/// Shiny's <see cref="FrostedGlassView"/> on Apple TV. Its plain .NET build is only a tinted box; this draws a real
/// backdrop blur (Liquid Glass on tvOS 26+, see <see cref="TvGlass.StyleProperty"/>) behind the content, keeps the
/// content as ordinary MAUI views, and turns Shiny's own tint layer into a light wash over the material.
/// </summary>
public class TvFrostedGlassViewHandler() : TvOSViewHandler<FrostedGlassView, TvFrostedGlassPlatformView>(Mapper)
{
    public static readonly IPropertyMapper<FrostedGlassView, TvFrostedGlassViewHandler> Mapper =
        new PropertyMapper<FrostedGlassView, TvFrostedGlassViewHandler>(ViewMapper)
        {
            [nameof(IContentView.Content)] = (h, v) => h.UpdateContent(),
            [nameof(FrostedGlassView.TintColor)] = (h, v) => h.UpdateTint(),
            [nameof(FrostedGlassView.TintOpacity)] = (h, v) => h.UpdateTint(),
            [nameof(FrostedGlassView.CornerRadius)] = (h, v) => h.UpdateEffect(),
            [nameof(TvGlass.StyleProperty)] = (h, v) => h.UpdateEffect(),
        };

    BoxView? shinyTint;

    protected override TvFrostedGlassPlatformView CreatePlatformView() => new();

    protected override void ConnectHandler(TvFrostedGlassPlatformView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.CrossPlatformMeasure = (w, h) => (VirtualView as IContentView)?.CrossPlatformMeasure(w, h) ?? Size.Zero;
        platformView.CrossPlatformArrange = r => (VirtualView as IContentView)?.CrossPlatformArrange(r) ?? Size.Zero;
        platformView.AccessibilityElementsHidden = false;
    }

    protected override void DisconnectHandler(TvFrostedGlassPlatformView platformView)
    {
        platformView.CrossPlatformMeasure = null;
        platformView.CrossPlatformArrange = null;
        if (shinyTint != null)
            shinyTint.IsVisible = true;
        shinyTint = null;
        platformView.SetContent(null);
        base.DisconnectHandler(platformView);
    }

    void UpdateContent()
    {
        if (MauiContext == null)
            return;
        var content = ((IContentView)VirtualView).PresentedContent;
        PlatformView.SetContent(content?.ToTvOSPlatform(MauiContext));
        HideShinyTint();
    }

    // Shiny's view is clip border -> grid -> [tint box, content]; the native tint replaces its box
    void HideShinyTint()
    {
        if (VirtualView.Content is Border { Content: Grid grid } && grid.Children.Count > 0 && grid.Children[0] is BoxView box)
        {
            shinyTint = box;
            box.IsVisible = false;
        }
    }

    void UpdateTint()
    {
        var color = VirtualView.TintColor ?? Colors.Transparent;
        // the material already tints; Shiny's iOS head keeps 40% of the requested wash, so does this
        var alpha = (nfloat)(Math.Clamp(VirtualView.TintOpacity, 0, 1) * 0.4 * color.Alpha);
        PlatformView.Tint.BackgroundColor = TvTheme.ToUI(color.WithAlpha(1)).ColorWithAlpha(alpha);
    }

    void UpdateEffect()
    {
        var style = TvGlass.GetStyle(VirtualView) ?? TvGlassStyle.Automatic;
        PlatformView.Pane.Effect = TvGlass.CreateEffect(style);
        TvGlass.Shape(PlatformView.Pane, VirtualView.CornerRadius);
        UpdateTint();
    }
}
