using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>Shared motion and type helpers for the player, multiview and navigation controls.</summary>
static class PlayerNavMotion
{
    /// <summary>True when the person asked for less motion: slides become fades and springs become short eases.</summary>
    public static bool ReduceMotion => UIAccessibility.IsReduceMotionEnabled;

    /// <summary>A spring that settles without bouncing past, like the system's own panels.</summary>
    public static void Spring(double duration, Action animations, Action? completed = null)
    {
        if (ReduceMotion)
        {
            UIView.AnimateNotify(Math.Min(duration, 0.2), 0, UIViewAnimationOptions.BeginFromCurrentState | UIViewAnimationOptions.AllowUserInteraction,
                animations, _ => completed?.Invoke());
            return;
        }
        UIView.AnimateNotify(duration, 0, 0.86f, 0.4f,
            UIViewAnimationOptions.BeginFromCurrentState | UIViewAnimationOptions.AllowUserInteraction,
            animations, _ => completed?.Invoke());
    }

    /// <summary>An ease in/out for fades.</summary>
    public static void Ease(double duration, Action animations, Action? completed = null) =>
        UIView.AnimateNotify(duration, 0, UIViewAnimationOptions.BeginFromCurrentState | UIViewAnimationOptions.CurveEaseInOut | UIViewAnimationOptions.AllowUserInteraction,
            animations, _ => completed?.Invoke());

    /// <summary>Runs <paramref name="animations"/> alongside the focus engine's move, or on its own when there is no coordinator.</summary>
    public static void WithFocus(UIFocusAnimationCoordinator? coordinator, Action animations)
    {
        if (coordinator != null)
            coordinator.AddCoordinatedAnimations(animations, null);
        else
            UIView.Animate(0.2, animations);
    }

    public static UIFont Font(double size, UIFontWeight weight) => UIFont.SystemFontOfSize((nfloat)size, weight) ?? UIFont.SystemFontOfSize((nfloat)size)!;

    /// <summary>A rounded monospaced-digit font, so a running clock doesn't jitter.</summary>
    public static UIFont DigitsFont(double size, UIFontWeight weight) => UIFont.MonospacedDigitSystemFontOfSize((nfloat)size, weight) ?? UIFont.SystemFontOfSize((nfloat)size)!;

    public static UIImage? Symbol(string? name, double pointSize, UIImageSymbolWeight weight = UIImageSymbolWeight.Semibold)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var configuration = UIImageSymbolConfiguration.Create((nfloat)pointSize, weight);
        return UIImage.GetSystemImage(name, configuration);
    }

    /// <summary>1:02:33 or 4:05.</summary>
    public static string Clock(TimeSpan time)
    {
        var t = time.Duration();
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }
}
