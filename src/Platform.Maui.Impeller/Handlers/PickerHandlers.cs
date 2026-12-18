using System.Globalization;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Controls;

namespace Microsoft.Maui.Platform.Impeller.Handlers;

/// <summary>Shared by the picker handlers: the field, and opening its popup under it.</summary>
public abstract class PickerFieldHandler<TVirtualView> : ImpellerViewHandler<TVirtualView, ImpellerPickerFieldView>
	where TVirtualView : class, IView
{
	protected PickerFieldHandler(IPropertyMapper mapper) : base(mapper)
	{
	}

	ImpellerAnchoredPopup? _popup;

	protected override ImpellerPickerFieldView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerPickerFieldView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.OpenRequested += OnOpenRequested;
	}

	protected override void DisconnectHandler(ImpellerPickerFieldView platformView)
	{
		platformView.OpenRequested -= OnOpenRequested;
		_popup?.Close();
		base.DisconnectHandler(platformView);
	}

	void OnOpenRequested(object? sender, EventArgs e) => Open();

	/// <summary>Opens the popup (also from IsOpen = true).</summary>
	protected void Open()
	{
		if (_popup is not null || PlatformView.Root is not { } root)
			return;
		var popup = CreatePopup(PlatformView.BoundsInRoot());
		// The drop-down, calendar or clock in the field's own theme (one applied to part of the app).
		popup.ScopedTheme = PlatformView.CurrentTheme;
		_popup = popup;
		popup.Closed += (_, _) =>
		{
			_popup = null;
			PlatformView.IsOpen = false;
			PlatformView.Invalidate();
			SetIsOpen(false);
			root.Focus(PlatformView);
		};
		PlatformView.IsOpen = true;
		SetIsOpen(true);
		root.ShowOverlay(popup);
		root.Focus(popup);
	}

	protected void Close() => _popup?.Close();

	protected abstract ImpellerAnchoredPopup CreatePopup(Rect anchor);

	protected abstract void SetIsOpen(bool open);

	protected static void MapTextStyle(PickerFieldHandler<TVirtualView> handler, TVirtualView view)
	{
		if (view is not ITextStyle style)
			return;
		handler.PlatformView.TextColor = style.TextColor;
		handler.PlatformView.Font = style.Font;
		handler.PlatformView.CharacterSpacing = style.CharacterSpacing;
		if (view is ITextAlignment alignment)
			handler.PlatformView.HorizontalTextAlignment = alignment.HorizontalTextAlignment;
	}
}

public class PickerHandler : PickerFieldHandler<IPicker>, Microsoft.Maui.Handlers.IPickerHandler
{
	object Microsoft.Maui.Handlers.IPickerHandler.PlatformView => PlatformView;

	public static IPropertyMapper<IPicker, PickerHandler> Mapper =
		new PropertyMapper<IPicker, PickerHandler>(ImpellerViewHandler.ViewMapper, MauiMapperChain.Of(Microsoft.Maui.Handlers.PickerHandler.Mapper))
		{
			[nameof(IPicker.SelectedIndex)] = MapText,
			[nameof(IPicker.Items)] = MapText,
			[nameof(IPicker.Title)] = MapText,
			[nameof(IPicker.TitleColor)] = MapText,
			[nameof(ITextStyle.TextColor)] = (h, v) => MapTextStyle(h, v),
			[nameof(ITextStyle.Font)] = (h, v) => MapTextStyle(h, v),
			[nameof(ITextStyle.CharacterSpacing)] = (h, v) => MapTextStyle(h, v),
			[nameof(ITextAlignment.HorizontalTextAlignment)] = (h, v) => MapTextStyle(h, v),
			[nameof(IPicker.IsOpen)] = MapIsOpen,
		};

	public PickerHandler() : base(Mapper)
	{
	}

	protected override void ConnectHandler(ImpellerPickerFieldView platformView)
	{
		base.ConnectHandler(platformView);
		// Items changing in place (ItemsSource collection changes) don't come through the mapper.
		if (VirtualView is Microsoft.Maui.Controls.Picker { Items: System.Collections.Specialized.INotifyCollectionChanged items })
			items.CollectionChanged += OnItemsChanged;
	}

	protected override void DisconnectHandler(ImpellerPickerFieldView platformView)
	{
		if (VirtualView is Microsoft.Maui.Controls.Picker { Items: System.Collections.Specialized.INotifyCollectionChanged items })
			items.CollectionChanged -= OnItemsChanged;
		base.DisconnectHandler(platformView);
	}

	void OnItemsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
	{
		if (CurrentView is { } view)
			MapText(this, view);
	}

	static List<string> ItemsOf(IPicker picker) => Enumerable.Range(0, picker.GetCount()).Select(i => picker.GetItem(i) ?? "").ToList();

	public static void MapText(PickerHandler handler, IPicker picker)
	{
		var items = ItemsOf(picker);
		var index = picker.SelectedIndex;
		handler.PlatformView.Text = index >= 0 && index < items.Count ? items[index] : "";
		handler.PlatformView.Placeholder = picker.Title ?? "";
		handler.PlatformView.PlaceholderColor = picker.TitleColor;
		handler.InvalidateNativeMeasure();
		handler.PlatformView.InvalidateLayout();
	}

	static void MapIsOpen(PickerHandler handler, IPicker picker)
	{
		if (picker.IsOpen)
			handler.Open();
		else
			handler.Close();
	}

	protected override ImpellerAnchoredPopup CreatePopup(Rect anchor)
		=> new ImpellerListPopup(anchor, ItemsOf(VirtualView), VirtualView.SelectedIndex, index =>
		{
			if (CurrentView is { } view)
				view.SelectedIndex = index;
		});

	protected override void SetIsOpen(bool open)
	{
		if (CurrentView is { } view && view.IsOpen != open)
			view.IsOpen = open;
	}
}

public class DatePickerHandler : PickerFieldHandler<IDatePicker>, Microsoft.Maui.Handlers.IDatePickerHandler
{
	object Microsoft.Maui.Handlers.IDatePickerHandler.PlatformView => PlatformView;

	public static IPropertyMapper<IDatePicker, DatePickerHandler> Mapper =
		new PropertyMapper<IDatePicker, DatePickerHandler>(ImpellerViewHandler.ViewMapper, MauiMapperChain.Of(Microsoft.Maui.Handlers.DatePickerHandler.Mapper))
		{
			[nameof(IDatePicker.Date)] = MapText,
			[nameof(IDatePicker.Format)] = MapText,
			[nameof(ITextStyle.TextColor)] = (h, v) => MapTextStyle(h, v),
			[nameof(ITextStyle.Font)] = (h, v) => MapTextStyle(h, v),
			[nameof(ITextStyle.CharacterSpacing)] = (h, v) => MapTextStyle(h, v),
			[nameof(IDatePicker.IsOpen)] = MapIsOpen,
		};

	public DatePickerHandler() : base(Mapper)
	{
	}

	public static void MapText(DatePickerHandler handler, IDatePicker picker)
	{
		var format = string.IsNullOrEmpty(picker.Format) ? "d" : picker.Format;
		handler.PlatformView.Text = picker.Date is { } date ? date.ToString(format, CultureInfo.CurrentCulture) : "";
		handler.PlatformView.Placeholder = DateTime.Today.ToString(format, CultureInfo.CurrentCulture);
		handler.PlatformView.PlaceholderIsTitle = false;
		handler.InvalidateNativeMeasure();
		handler.PlatformView.InvalidateLayout();
	}

	static void MapIsOpen(DatePickerHandler handler, IDatePicker picker)
	{
		if (picker.IsOpen)
			handler.Open();
		else
			handler.Close();
	}

	protected override ImpellerAnchoredPopup CreatePopup(Rect anchor)
		=> new ImpellerCalendarPopup(anchor, VirtualView.Date, VirtualView.MinimumDate, VirtualView.MaximumDate, date =>
		{
			if (CurrentView is { } view)
				view.Date = date;
		});

	protected override void SetIsOpen(bool open)
	{
		if (CurrentView is { } view && view.IsOpen != open)
			view.IsOpen = open;
	}
}

public class TimePickerHandler : PickerFieldHandler<ITimePicker>, Microsoft.Maui.Handlers.ITimePickerHandler
{
	object Microsoft.Maui.Handlers.ITimePickerHandler.PlatformView => PlatformView;

	public static IPropertyMapper<ITimePicker, TimePickerHandler> Mapper =
		new PropertyMapper<ITimePicker, TimePickerHandler>(ImpellerViewHandler.ViewMapper, MauiMapperChain.Of(Microsoft.Maui.Handlers.TimePickerHandler.Mapper))
		{
			[nameof(ITimePicker.Time)] = MapText,
			[nameof(ITimePicker.Format)] = MapText,
			[nameof(ITextStyle.TextColor)] = (h, v) => MapTextStyle(h, v),
			[nameof(ITextStyle.Font)] = (h, v) => MapTextStyle(h, v),
			[nameof(ITextStyle.CharacterSpacing)] = (h, v) => MapTextStyle(h, v),
			[nameof(ITimePicker.IsOpen)] = MapIsOpen,
		};

	public TimePickerHandler() : base(Mapper)
	{
	}

	static string Format(ITimePicker picker) => string.IsNullOrEmpty(picker.Format) ? "t" : picker.Format;

	public static void MapText(TimePickerHandler handler, ITimePicker picker)
	{
		handler.PlatformView.Text = picker.Time is { } time ? DateTime.Today.Add(time).ToString(Format(picker), CultureInfo.CurrentCulture) : "";
		handler.PlatformView.Placeholder = DateTime.Today.Add(new TimeSpan(9, 0, 0)).ToString(Format(picker), CultureInfo.CurrentCulture);
		handler.PlatformView.PlaceholderIsTitle = false;
		handler.InvalidateNativeMeasure();
		handler.PlatformView.InvalidateLayout();
	}

	static void MapIsOpen(TimePickerHandler handler, ITimePicker picker)
	{
		if (picker.IsOpen)
			handler.Open();
		else
			handler.Close();
	}

	/// <summary>A 12-hour clock when the format (or the culture's short time pattern) uses 'h' or 't'.</summary>
	bool TwelveHour
	{
		get
		{
			var format = Format(VirtualView);
			var pattern = format.Length == 1 ? CultureInfo.CurrentCulture.DateTimeFormat.GetAllDateTimePatterns(format[0]).FirstOrDefault() ?? "" : format;
			return pattern.Contains('h') || pattern.Contains('t');
		}
	}

	protected override ImpellerAnchoredPopup CreatePopup(Rect anchor)
		=> new ImpellerTimePopup(anchor, VirtualView.Time, TwelveHour, time =>
		{
			if (CurrentView is { } view)
				view.Time = time;
		});

	protected override void SetIsOpen(bool open)
	{
		if (CurrentView is { } view && view.IsOpen != open)
			view.IsOpen = open;
	}
}
