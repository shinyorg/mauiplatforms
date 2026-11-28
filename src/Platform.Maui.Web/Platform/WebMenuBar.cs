using System.ComponentModel;
using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// A window's menu bar (<c>Page.MenuBarItems</c>, which .NET MAUI merges with the Shell's), drawn as a strip along the
/// top of the window, as on Windows. Each menu opens a <see cref="WebMenu"/>; while one is open, pointing at another
/// switches to it.
/// </summary>
internal sealed class WebMenuBar : IDisposable
{
	public const double Height = 32;

	readonly IFontManager? _fonts;
	readonly List<IDisposable> _subscriptions = new();
	readonly List<INotifyPropertyChanged> _observed = new();
	IMenuBar? _menuBar;
	WebElement? _openButton;

	public WebMenuBar(IFontManager? fonts)
	{
		_fonts = fonts;
		Element = new WebElement("div", "maui-menubar");
		Element.SetAttribute("role", "menubar");
		WebKeyboardAccelerators.Start();
	}

	public WebElement Element { get; }

	public bool IsVisible => _menuBar is { Count: > 0 };

	public event Action? VisibilityChanged;

	public void Update(IMenuBar? menuBar)
	{
		var wasVisible = IsVisible;
		_menuBar = menuBar;
		Render();
		if (wasVisible != IsVisible)
			VisibilityChanged?.Invoke();
	}

	public void Dispose()
	{
		Clear();
		Element.Detach();
	}

	void Clear()
	{
		foreach (var subscription in _subscriptions)
			subscription.Dispose();
		_subscriptions.Clear();
		foreach (var observed in _observed)
			observed.PropertyChanged -= OnMenuPropertyChanged;
		_observed.Clear();
		Element.Clear();
	}

	void Render()
	{
		if (_openButton is not null)
			WebMenu.Close();
		Clear();
		Element.ToggleClass("hidden", !IsVisible);
		if (_menuBar is null)
			return;

		foreach (var menu in _menuBar)
		{
			var button = new WebElement("button", "maui-menubar-item");
			button.SetAttribute("type", "button");
			button.SetAttribute("aria-haspopup", "menu");
			button.SetText(menu.Text);
			button.SetProperty("disabled", !menu.IsEnabled);
			Element.Append(button);

			var captured = menu;
			_subscriptions.Add(button.On("click", () =>
			{
				if (_openButton == button)
					WebMenu.Close();
				else
					Open(captured, button);
			}));
			_subscriptions.Add(button.On("pointerenter", () =>
			{
				if (_openButton is not null && _openButton != button && captured.IsEnabled)
					Open(captured, button);
			}));

			if (menu is INotifyPropertyChanged observable)
			{
				observable.PropertyChanged += OnMenuPropertyChanged;
				_observed.Add(observable);
			}
		}
	}

	void OnMenuPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is nameof(IMenuBarItem.Text) or nameof(IMenuBarItem.IsEnabled))
			Render();
	}

	void Open(IMenuBarItem menu, WebElement button)
	{
		if (!menu.IsEnabled)
			return;
		var r = Dom.ElementRect(button.Js);
		WebMenu.Show(menu, r[0], r[1] + r[3], _fonts, onClose: () =>
		{
			_openButton?.RemoveClass("open");
			_openButton = null;
		});
		_openButton = button;
		button.AddClass("open");
	}
}
