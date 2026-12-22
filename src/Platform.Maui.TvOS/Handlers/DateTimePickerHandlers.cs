using System.Globalization;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>The field of a date or time picker: a focusable button showing the value; Select opens the wheel picker.</summary>
public abstract class TvOSPickerFieldHandler<TVirtualView> : TvOSViewHandler<TVirtualView, TvOSButton>
    where TVirtualView : class, IView, ITextStyle
{
    TvOSWheelPickerController? _open;

    protected TvOSPickerFieldHandler(IPropertyMapper mapper) : base(mapper)
    {
    }

    protected override TvOSButton CreatePlatformView()
    {
        var button = new TvOSButton();
#pragma warning disable CA1422 // ContentEdgeInsets: no UIButtonConfiguration
        button.ContentEdgeInsets = new UIEdgeInsets(18, 40, 18, 40);
#pragma warning restore CA1422
        button.TitleLabel!.Font = UIFont.SystemFontOfSize(29, UIFontWeight.Medium);
        return button;
    }

    protected override void ConnectHandler(TvOSButton platformView)
    {
        base.ConnectHandler(platformView);
        platformView.PrimaryActionTriggered += OnSelected;
    }

    protected override void DisconnectHandler(TvOSButton platformView)
    {
        platformView.PrimaryActionTriggered -= OnSelected;
        _open?.DismissViewController(false, null);
        _open = null;
        base.DisconnectHandler(platformView);
    }

    void OnSelected(object? sender, EventArgs e) => Open();

    /// <summary>The picker sheet for the current value; <see cref="Open"/> presents it.</summary>
    protected abstract TvOSWheelPickerController CreatePicker();

    /// <summary>Called when the sheet opens (true) and closes (false), to follow MAUI's IsOpen.</summary>
    protected abstract void SetOpen(bool open);

    protected bool IsPresenting => _open != null;

    protected void Open()
    {
        if (_open != null || TvOSPresenter.TopViewController(PlatformView) is not { } presenter)
            return;
        var picker = CreatePicker();
        var finished = picker.Finished;
        picker.Finished = accepted =>
        {
            _open = null;
            finished?.Invoke(accepted);
            SetOpen(false);
        };
        _open = picker;
        SetOpen(true);
        presenter.PresentViewController(picker, true, null);
    }

    protected void Close() => _open?.DismissViewController(true, null);

    protected void SetText(string text)
    {
        PlatformView.SetTitle(text, UIControlState.Normal);
        VirtualView?.InvalidateMeasure();
    }

    public static void MapTextColor(TvOSPickerFieldHandler<TVirtualView> handler, TVirtualView view)
    {
        if (view.TextColor != null)
            handler.PlatformView.TextColor = view.TextColor.ToPlatformColor();
    }

    public static void MapFont(TvOSPickerFieldHandler<TVirtualView> handler, TVirtualView view)
    {
        if (view.Font != Font.Default && handler.PlatformView.TitleLabel is { } title)
            title.Font = view.Font.ToUIFont(29);
        view.InvalidateMeasure();
    }

    public static void MapBackground(TvOSPickerFieldHandler<TVirtualView> handler, TVirtualView view)
    {
        handler.PlatformView.CustomBackground = view.Background is Graphics.SolidPaint { Color: { } color } ? color.ToPlatformColor() : null;
    }

    /// <summary>A standard format ("d", "t") resolved to the culture's pattern; a custom one as it is.</summary>
    protected static string Pattern(string? format, string fallback, DateTimeFormatInfo info) => format switch
    {
        null or "" => fallback,
        "d" => info.ShortDatePattern,
        "D" => info.LongDatePattern,
        "t" => info.ShortTimePattern,
        "T" => info.LongTimePattern,
        _ => format,
    };
}

/// <summary>
/// DatePicker: a field showing the date in <see cref="IDatePicker.Format"/>; Select opens a sheet of month, day and
/// year columns (in the culture's order), kept within MinimumDate and MaximumDate.
/// </summary>
public partial class DatePickerHandler : TvOSPickerFieldHandler<IDatePicker>
{
    public static readonly IPropertyMapper<IDatePicker, DatePickerHandler> Mapper =
        new PropertyMapper<IDatePicker, DatePickerHandler>(ViewMapper)
        {
            [nameof(IDatePicker.Date)] = MapDate,
            [nameof(IDatePicker.Format)] = MapDate,
            [nameof(IDatePicker.MinimumDate)] = MapDate,
            [nameof(IDatePicker.MaximumDate)] = MapDate,
            [nameof(IDatePicker.IsOpen)] = MapIsOpen,
            [nameof(ITextStyle.TextColor)] = MapTextColor,
            [nameof(ITextStyle.Font)] = MapFont,
            [nameof(IView.Background)] = MapBackground,
        };

    static readonly DateTime DefaultMinimum = new(1900, 1, 1);
    static readonly DateTime DefaultMaximum = new(2100, 12, 31);

    public DatePickerHandler() : base(Mapper)
    {
    }

    DateTime Minimum => VirtualView.MinimumDate?.Date ?? DefaultMinimum;

    DateTime Maximum => VirtualView.MaximumDate?.Date is { } max && max >= Minimum ? max : Minimum > DefaultMaximum ? Minimum.AddYears(100) : DefaultMaximum;

    DateTime Clamp(DateTime date) => date < Minimum ? Minimum : date > Maximum ? Maximum : date;

    public static void MapDate(DatePickerHandler handler, IDatePicker picker)
    {
        var culture = CultureInfo.CurrentCulture;
        var text = picker.Date is { } date
            ? date.ToString(Pattern(picker.Format, culture.DateTimeFormat.ShortDatePattern, culture.DateTimeFormat), culture)
            : "Choose a date";
        handler.SetText(text);
        handler.PlatformView.AccessibilityValue = text;
    }

    public static void MapIsOpen(DatePickerHandler handler, IDatePicker picker)
    {
        if (picker.IsOpen && !handler.IsPresenting)
            handler.Open();
        else if (!picker.IsOpen && handler.IsPresenting)
            handler.Close();
    }

    protected override void SetOpen(bool open)
    {
        if (VirtualView != null && VirtualView.IsOpen != open)
            VirtualView.IsOpen = open;
    }

    protected override TvOSWheelPickerController CreatePicker()
    {
        var culture = CultureInfo.CurrentCulture;
        var info = culture.DateTimeFormat;
        var date = Clamp((VirtualView.Date ?? DateTime.Today).Date);
        var years = Enumerable.Range(Minimum.Year, Maximum.Year - Minimum.Year + 1).ToArray();
        var months = info.MonthNames.Take(12).ToArray();

        // the columns in the order the culture writes a date (M/d/y, d.M.y, y-M-d...)
        var order = info.ShortDatePattern
            .Select(char.ToLowerInvariant)
            .Where(c => c is 'm' or 'd' or 'y')
            .Distinct()
            .ToList();
        foreach (var part in new[] { 'm', 'd', 'y' }.Where(p => !order.Contains(p)))
            order.Add(part);

        var columns = order.Select(part => part switch
        {
            'm' => new TvOSWheelColumn("Month", months, date.Month - 1, wraps: true, width: 300),
            'd' => new TvOSWheelColumn("Day", Days(date.Year, date.Month, culture), date.Day - 1, wraps: true, width: 130),
            _ => new TvOSWheelColumn("Year", years.Select(y => y.ToString(culture)).ToArray(), Array.IndexOf(years, date.Year), wraps: false, width: 170),
        }).ToList();
        int monthColumn = order.IndexOf('m'), dayColumn = order.IndexOf('d'), yearColumn = order.IndexOf('y');

        DateTime Read(TvOSWheelPickerController c)
        {
            var year = years[c.Columns[yearColumn].Index];
            var month = c.Columns[monthColumn].Index + 1;
            var day = Math.Min(c.Columns[dayColumn].Index + 1, DateTime.DaysInMonth(year, month));
            return new DateTime(year, month, day);
        }

        void Write(TvOSWheelPickerController c, DateTime value)
        {
            c.SetValues(dayColumn, Days(value.Year, value.Month, culture));
            c.Columns[yearColumn].Index = Array.IndexOf(years, value.Year);
            c.Columns[monthColumn].Index = value.Month - 1;
            c.Columns[dayColumn].Index = value.Day - 1;
        }

        return new TvOSWheelPickerController("Choose a date", columns)
        {
            // a month with fewer days, or a step outside MinimumDate..MaximumDate, moves the other columns with it
            Changed = (c, _) => Write(c, Clamp(Read(c))),
            Finished = accepted =>
            {
                if (accepted && VirtualView != null)
                    VirtualView.Date = ReadColumns(columns, years, monthColumn, dayColumn, yearColumn);
            },
        };
    }

    static DateTime ReadColumns(List<TvOSWheelColumn> columns, int[] years, int monthColumn, int dayColumn, int yearColumn)
    {
        var year = years[columns[yearColumn].Index];
        var month = columns[monthColumn].Index + 1;
        return new DateTime(year, month, Math.Min(columns[dayColumn].Index + 1, DateTime.DaysInMonth(year, month)));
    }

    static string[] Days(int year, int month, CultureInfo culture) =>
        Enumerable.Range(1, DateTime.DaysInMonth(year, month)).Select(d => d.ToString(culture)).ToArray();
}

/// <summary>
/// TimePicker: a field showing the time in <see cref="ITimePicker.Format"/>; Select opens a sheet of hour and minute
/// columns, plus AM/PM when the format uses a 12-hour clock.
/// </summary>
public partial class TimePickerHandler : TvOSPickerFieldHandler<ITimePicker>
{
    public static readonly IPropertyMapper<ITimePicker, TimePickerHandler> Mapper =
        new PropertyMapper<ITimePicker, TimePickerHandler>(ViewMapper)
        {
            [nameof(ITimePicker.Time)] = MapTime,
            [nameof(ITimePicker.Format)] = MapTime,
            [nameof(ITimePicker.IsOpen)] = MapIsOpen,
            [nameof(ITextStyle.TextColor)] = MapTextColor,
            [nameof(ITextStyle.Font)] = MapFont,
            [nameof(IView.Background)] = MapBackground,
        };

    public TimePickerHandler() : base(Mapper)
    {
    }

    string ResolvedPattern
    {
        get
        {
            var info = CultureInfo.CurrentCulture.DateTimeFormat;
            return Pattern(VirtualView.Format, info.ShortTimePattern, info);
        }
    }

    public static void MapTime(TimePickerHandler handler, ITimePicker picker)
    {
        var text = picker.Time is { } time
            ? DateTime.Today.Add(time).ToString(handler.ResolvedPattern, CultureInfo.CurrentCulture)
            : "Choose a time";
        handler.SetText(text);
        handler.PlatformView.AccessibilityValue = text;
    }

    public static void MapIsOpen(TimePickerHandler handler, ITimePicker picker)
    {
        if (picker.IsOpen && !handler.IsPresenting)
            handler.Open();
        else if (!picker.IsOpen && handler.IsPresenting)
            handler.Close();
    }

    protected override void SetOpen(bool open)
    {
        if (VirtualView != null && VirtualView.IsOpen != open)
            VirtualView.IsOpen = open;
    }

    protected override TvOSWheelPickerController CreatePicker()
    {
        var culture = CultureInfo.CurrentCulture;
        var info = culture.DateTimeFormat;
        var time = VirtualView.Time ?? DateTime.Now.TimeOfDay;
        var twentyFour = ResolvedPattern.Contains('H');

        var columns = new List<TvOSWheelColumn>();
        if (twentyFour)
        {
            columns.Add(new TvOSWheelColumn("Hour", Enumerable.Range(0, 24).Select(h => h.ToString("00", culture)).ToArray(), time.Hours, wraps: true, width: 130));
        }
        else
        {
            var hour12 = time.Hours % 12 == 0 ? 12 : time.Hours % 12;
            columns.Add(new TvOSWheelColumn("Hour", Enumerable.Range(1, 12).Select(h => h.ToString(culture)).ToArray(), hour12 - 1, wraps: true, width: 130));
        }
        columns.Add(new TvOSWheelColumn("Minute", Enumerable.Range(0, 60).Select(m => m.ToString("00", culture)).ToArray(), time.Minutes, wraps: true, width: 130));
        if (!twentyFour)
        {
            var designators = new[] { NonEmpty(info.AMDesignator, "AM"), NonEmpty(info.PMDesignator, "PM") };
            columns.Add(new TvOSWheelColumn("AM or PM", designators, time.Hours >= 12 ? 1 : 0, wraps: false, width: 150));
        }

        return new TvOSWheelPickerController("Choose a time", columns)
        {
            Finished = accepted =>
            {
                if (!accepted || VirtualView == null)
                    return;
                var hours = twentyFour
                    ? columns[0].Index
                    : (columns[0].Index + 1) % 12 + (columns[2].Index == 1 ? 12 : 0);
                VirtualView.Time = new TimeSpan(hours, columns[1].Index, 0);
            },
        };
    }

    static string NonEmpty(string value, string fallback) => string.IsNullOrEmpty(value) ? fallback : value;
}
