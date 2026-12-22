using CoreGraphics;
using Foundation;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS;

/// <summary>One column of a <see cref="TvOSWheelPickerController"/>: its values and the one chosen.</summary>
public sealed class TvOSWheelColumn
{
    public TvOSWheelColumn(string name, IReadOnlyList<string> values, int index, bool wraps = true, double width = 160)
    {
        Name = name;
        Values = values;
        Index = Math.Clamp(index, 0, Math.Max(0, values.Count - 1));
        Wraps = wraps;
        Width = width;
    }

    /// <summary>What the column is ("Month", "Hour"), for VoiceOver.</summary>
    public string Name { get; }

    public IReadOnlyList<string> Values { get; set; }

    public int Index { get; set; }

    /// <summary>Whether stepping past the last value comes back to the first (minutes do; years don't).</summary>
    public bool Wraps { get; }

    public double Width { get; }
}

/// <summary>
/// The focus-driven picker tvOS lacks (there is no UIDatePicker or UIPickerView on Apple TV): a full-screen sheet of
/// columns. Left and Right move between columns, Up and Down (a click or a swipe) change the focused one, Select
/// sets the value and Menu cancels. DatePicker and TimePicker present it.
/// </summary>
public class TvOSWheelPickerController : UIViewController
{
    readonly string _title;
    readonly List<TvOSWheelColumn> _columns;
    readonly List<TvOSWheelColumnView> _views = new();
    bool _finished;

    public TvOSWheelPickerController(string title, IEnumerable<TvOSWheelColumn> columns)
    {
        _title = title;
        _columns = columns.ToList();
        ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen;
        ModalTransitionStyle = UIModalTransitionStyle.CrossDissolve;
    }

    public IReadOnlyList<TvOSWheelColumn> Columns => _columns;

    /// <summary>
    /// Called after a column changed, to adjust the others (the days of the chosen month) or clamp to a range; the
    /// columns are redrawn after it.
    /// </summary>
    public Action<TvOSWheelPickerController, int>? Changed { get; set; }

    /// <summary>Called once: true when Select set the value, false when Menu (or anything else) closed the sheet.</summary>
    public Action<bool>? Finished { get; set; }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.Clear;

        var blur = new UIVisualEffectView(UIBlurEffect.FromStyle(UIBlurEffectStyle.Dark))
        {
            Frame = View.Bounds,
            AutoresizingMask = UIViewAutoresizing.FlexibleDimensions,
        };
        View.AddSubview(blur);

        var title = new UILabel
        {
            Text = _title,
            Font = UIFont.SystemFontOfSize(48, UIFontWeight.Bold),
            TextColor = UIColor.White,
            TextAlignment = UITextAlignment.Center,
        };
        var hint = new UILabel
        {
            Text = "Up and Down change · Select sets · Menu cancels",
            Font = UIFont.SystemFontOfSize(26, UIFontWeight.Regular),
            TextColor = UIColor.FromWhiteAlpha(1, 0.6f),
            TextAlignment = UITextAlignment.Center,
        };

        var row = new UIStackView
        {
            Axis = UILayoutConstraintAxis.Horizontal,
            Spacing = 28,
            Alignment = UIStackViewAlignment.Center,
        };
        for (var i = 0; i < _columns.Count; i++)
        {
            var index = i;
            var view = new TvOSWheelColumnView(_columns[i])
            {
                Stepped = delta => Step(index, delta),
                Chosen = () => Finish(true),
            };
            view.WidthAnchor.ConstraintEqualTo((nfloat)_columns[i].Width).Active = true;
            view.HeightAnchor.ConstraintEqualTo(TvOSWheelColumnView.Height).Active = true;
            _views.Add(view);
            row.AddArrangedSubview(view);
        }

        var stack = new UIStackView(new UIView[] { title, row, hint })
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 48,
            Alignment = UIStackViewAlignment.Center,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        View.AddSubview(stack);
        stack.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor).Active = true;
        stack.CenterYAnchor.ConstraintEqualTo(View.CenterYAnchor).Active = true;
    }

    public override IUIFocusEnvironment[] PreferredFocusEnvironments =>
        _views.Count > 0 ? new IUIFocusEnvironment[] { _views[0] } : base.PreferredFocusEnvironments;

    void Step(int column, int delta)
    {
        var model = _columns[column];
        var count = model.Values.Count;
        if (count == 0)
            return;
        var next = model.Index + delta;
        if (model.Wraps)
            next = ((next % count) + count) % count;
        else
            next = Math.Clamp(next, 0, count - 1);
        if (next == model.Index)
            return;
        model.Index = next;
        Changed?.Invoke(this, column);
        foreach (var view in _views)
            view.Refresh();
    }

    /// <summary>Sets a column's values (and keeps its index in range); call from <see cref="Changed"/>.</summary>
    public void SetValues(int column, IReadOnlyList<string> values)
    {
        var model = _columns[column];
        model.Values = values;
        model.Index = Math.Clamp(model.Index, 0, Math.Max(0, values.Count - 1));
    }

    void Finish(bool accepted)
    {
        if (_finished)
            return;
        _finished = true;
        DismissViewController(true, null);
        Finished?.Invoke(accepted);
    }

    // Menu cancels (and is not passed on: it would otherwise leave the page behind the sheet)
    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (presses.ToArray().Any(p => p.Type == UIPressType.Menu))
            return;
        base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (presses.ToArray().Any(p => p.Type == UIPressType.Menu))
        {
            Finish(false);
            return;
        }
        base.PressesEnded(presses, evt);
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        // dismissed some other way (the app went away): a cancel
        if (!_finished)
        {
            _finished = true;
            Finished?.Invoke(false);
        }
    }
}

/// <summary>A focusable picker column: the chosen value on a platter, its neighbours dimmed above and below.</summary>
sealed class TvOSWheelColumnView : UIControl
{
    public const float Height = 300;
    const double SwipeStep = 90;

    readonly TvOSWheelColumn _model;
    readonly UILabel _previous = MakeLabel(32, 0.45f);
    readonly UILabel _current = MakeLabel(44, 1);
    readonly UILabel _next = MakeLabel(32, 0.45f);
    readonly UIView _platter = new() { BackgroundColor = UIColor.FromWhiteAlpha(1, 0.14f), UserInteractionEnabled = false };
    double _swipe;
    DateTime _pressedAt;

    public TvOSWheelColumnView(TvOSWheelColumn model)
    {
        _model = model;
        _platter.Layer.CornerRadius = 14;
        AddSubview(_platter);
        AddSubview(_previous);
        AddSubview(_current);
        AddSubview(_next);
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Adjustable;

        var pan = new UIPanGestureRecognizer(OnPan)
        {
            AllowedTouchTypes = new NSNumber[] { new((long)UITouchType.Indirect) },
        };
        // only a vertical swipe: a sideways one is the focus engine's, to move to the next column
        pan.ShouldBegin = recognizer =>
        {
            var velocity = ((UIPanGestureRecognizer)recognizer).VelocityInView(this);
            return Math.Abs((double)velocity.Y) > Math.Abs((double)velocity.X);
        };
        AddGestureRecognizer(pan);
        Refresh();
    }

    public Action<int>? Stepped { get; set; }

    public Action? Chosen { get; set; }

    static UILabel MakeLabel(float size, float alpha) => new()
    {
        Font = UIFont.MonospacedDigitSystemFontOfSize(size, UIFontWeight.Semibold),
        TextColor = UIColor.FromWhiteAlpha(1, alpha),
        TextAlignment = UITextAlignment.Center,
        AdjustsFontSizeToFitWidth = true,
        MinimumScaleFactor = 0.6f,
    };

    public void Refresh()
    {
        var values = _model.Values;
        var count = values.Count;
        string At(int offset)
        {
            var i = _model.Index + offset;
            if (_model.Wraps && count > 0)
                i = ((i % count) + count) % count;
            return i >= 0 && i < count ? values[i] : string.Empty;
        }
        _previous.Text = At(-1);
        _current.Text = At(0);
        _next.Text = At(1);
        AccessibilityLabel = _model.Name;
        AccessibilityValue = _current.Text;
    }

    public override bool CanBecomeFocused => true;

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var b = Bounds;
        var row = b.Height / 3;
        _previous.Frame = new CGRect(0, 0, b.Width, row);
        _current.Frame = new CGRect(8, row, b.Width - 16, row);
        _next.Frame = new CGRect(0, row * 2, b.Width, row);
        _platter.Frame = new CGRect(0, row + 6, b.Width, row - 12);
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        var focused = context.NextFocusedView == this;
        if (!focused && context.PreviouslyFocusedView != this)
            return;
        coordinator.AddCoordinatedAnimations(() =>
        {
            _platter.BackgroundColor = focused ? UIColor.White : UIColor.FromWhiteAlpha(1, 0.14f);
            _current.TextColor = focused ? TvOSControlView.FocusedText : UIColor.White;
            TvOSTransforms.SetFocusScale(_platter, focused ? 1.08f : 1);
        }, null);
    }

    // Up and Down change the value instead of moving the focus out of the column
    public override bool ShouldUpdateFocus(UIFocusUpdateContext context)
    {
        var vertical = context.FocusHeading.HasFlag(UIFocusHeading.Up) || context.FocusHeading.HasFlag(UIFocusHeading.Down);
        if (!vertical || context.PreviouslyFocusedView != this)
            return base.ShouldUpdateFocus(context);
        // the press that asked for the move has usually stepped already; a swipe hasn't
        if ((DateTime.UtcNow - _pressedAt).TotalMilliseconds > 250)
            Stepped?.Invoke(context.FocusHeading.HasFlag(UIFocusHeading.Up) ? -1 : 1);
        return false;
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var types = presses.ToArray().Select(p => p.Type).ToArray();
        if (types.Contains(UIPressType.UpArrow) || types.Contains(UIPressType.DownArrow))
        {
            _pressedAt = DateTime.UtcNow;
            Stepped?.Invoke(types.Contains(UIPressType.UpArrow) ? -1 : 1);
            return;
        }
        if (types.Contains(UIPressType.Select))
            return;
        base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var types = presses.ToArray().Select(p => p.Type).ToArray();
        if (types.Contains(UIPressType.UpArrow) || types.Contains(UIPressType.DownArrow))
            return;
        if (types.Contains(UIPressType.Select))
        {
            Chosen?.Invoke();
            return;
        }
        base.PressesEnded(presses, evt);
    }

    public override void AccessibilityIncrement() => Stepped?.Invoke(1);

    public override void AccessibilityDecrement() => Stepped?.Invoke(-1);

    void OnPan(UIPanGestureRecognizer pan)
    {
        if (pan.State == UIGestureRecognizerState.Began)
            _swipe = 0;
        if (pan.State != UIGestureRecognizerState.Changed)
            return;
        _swipe += (double)pan.TranslationInView(this).Y;
        pan.SetTranslation(CGPoint.Empty, this);
        while (Math.Abs(_swipe) >= SwipeStep)
        {
            var delta = _swipe > 0 ? 1 : -1;
            _swipe -= delta * SwipeStep;
            // a swipe down brings the next value up, as a wheel turns
            Stepped?.Invoke(delta);
        }
    }
}
