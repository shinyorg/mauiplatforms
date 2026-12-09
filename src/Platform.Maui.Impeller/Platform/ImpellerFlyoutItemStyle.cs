using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>Which platform's default Shell flyout look <see cref="ImpellerFlyoutItemStyle.For"/> builds.</summary>
public enum ImpellerFlyoutItemLook
{
	/// <summary>The backend's own look (desktop and web hosts): rounded, inset selection with the accent color.</summary>
	Drawn,
	/// <summary>MAUI's default flyout item template on Android.</summary>
	Android,
	/// <summary>MAUI's default flyout item template on iOS and Mac Catalyst.</summary>
	iOS,
}

/// <summary>
/// The tokens of a Shell flyout's default item rows (when the app sets no <c>Shell.ItemTemplate</c> or
/// <c>Shell.MenuItemTemplate</c>) and of the flyout pane's default width. On Android and iOS they match the native .NET
/// MAUI defaults (<c>BaseShellItem.CreateDefaultFlyoutItemCell</c>; the Android <c>ShellFlyoutRenderer</c> and iOS
/// <c>SlideFlyoutTransition</c> widths); the desktop and web hosts keep the backend's drawn look. A color left null
/// falls back to the theme's tokens.
/// </summary>
public sealed record ImpellerFlyoutItemStyle
{
	/// <summary>Height of an item row.</summary>
	public double RowHeight { get; init; } = 44;

	/// <summary>Space above the first row and below the last.</summary>
	public double ListPadding { get; init; } = 8;

	/// <summary>Horizontal inset of a row's highlight from the pane's edges.</summary>
	public double RowInset { get; init; } = 8;

	/// <summary>Vertical inset of a row's highlight inside the row.</summary>
	public double HighlightInset { get; init; } = 2;

	/// <summary>Corner radius of a row's highlight (0: a square, full-width bar).</summary>
	public double HighlightCornerRadius { get; init; } = 22;

	/// <summary>
	/// Width of the icon column, the icon centered in it; the title starts after it (plus <see cref="TextMargin"/>) whether
	/// or not the row has an icon. 0: no fixed column, the icon sits at <see cref="LeadingPadding"/> and the title after it.
	/// </summary>
	public double IconColumnWidth { get; init; }

	/// <summary>Side of the icon.</summary>
	public double IconSize { get; init; } = 22;

	/// <summary>Space before the icon (or the title) when there is no fixed icon column.</summary>
	public double LeadingPadding { get; init; } = 16;

	/// <summary>Space between the icon (column) and the title.</summary>
	public double TextMargin { get; init; } = 12;

	/// <summary>Space after the title.</summary>
	public double TrailingPadding { get; init; } = 12;

	/// <summary>Whether a row's icon is tinted with the title's color (MAUI's native templates draw icons as they are).</summary>
	public bool TintIcons { get; init; } = true;

	/// <summary>Title font family; empty uses the theme's.</summary>
	public string FontFamily { get; init; } = "";

	public double FontSize { get; init; } = 14;
	public int FontWeight { get; init; } = 400;
	public int SelectedFontWeight { get; init; } = 600;

	/// <summary>Title color; null uses <see cref="ImpellerTheme.OnSurface"/>.</summary>
	public RenderColor? TextColor { get; init; }

	/// <summary>Title color of the selected row; null uses <see cref="ImpellerTheme.Primary"/>.</summary>
	public RenderColor? SelectedTextColor { get; init; }

	/// <summary>Highlight of the selected row; null uses <see cref="ImpellerTheme.PrimaryContainer"/>.</summary>
	public RenderColor? SelectedBackground { get; init; }

	/// <summary>Highlight of a row under the mouse; null uses <see cref="ImpellerTheme.OnSurface"/> at 5%.</summary>
	public RenderColor? HoverBackground { get; init; }

	/// <summary>A fixed default pane width (0: computed from the window's shorter side).</summary>
	public double PaneWidth { get; init; } = 300;

	/// <summary>Default pane width as a fraction of the window's shorter side (when <see cref="PaneWidth"/> is 0).</summary>
	public double PaneWidthFactor { get; init; } = 1;

	/// <summary>Taken off the window's shorter side for the default pane width (when <see cref="PaneWidth"/> is 0).</summary>
	public double PaneWidthInset { get; init; }

	/// <summary>Largest default pane width (0: no limit).</summary>
	public double PaneMaxWidth { get; init; }

	/// <summary>Default pane width when the window's shorter side is at least 600 (a tablet; 0: no tablet rule).</summary>
	public double TabletPaneWidth { get; init; }

	/// <summary>The flyout pane's width when the app leaves <c>Shell.FlyoutWidth</c> unset, for a window this big.</summary>
	public double DefaultPaneWidth(Size window)
	{
		var shortSide = Math.Max(0, Math.Min(window.Width, window.Height));
		if (PaneWidth > 0)
			return PaneWidth;
		if (TabletPaneWidth > 0 && shortSide >= 600)
			return TabletPaneWidth;
		var width = shortSide * PaneWidthFactor - PaneWidthInset;
		return Math.Max(0, PaneMaxWidth > 0 ? Math.Min(width, PaneMaxWidth) : width);
	}

	/// <summary>Where the icon and the title go in a row whose highlight spans <paramref name="rowX"/> onward.</summary>
	public (double IconX, double TextX) Columns(double rowX, bool hasIcon)
	{
		if (IconColumnWidth > 0)
			return (rowX + (IconColumnWidth - IconSize) / 2, rowX + IconColumnWidth + TextMargin);
		var iconX = rowX + LeadingPadding;
		return (iconX, hasIcon ? iconX + IconSize + TextMargin : iconX);
	}

	/// <summary>The look of the platform this process runs on: Android, iOS / Mac Catalyst, else the drawn look.</summary>
	public static ImpellerFlyoutItemLook CurrentLook
		=> OperatingSystem.IsBrowser() ? ImpellerFlyoutItemLook.Drawn
			: OperatingSystem.IsAndroid() ? ImpellerFlyoutItemLook.Android
			: OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() ? ImpellerFlyoutItemLook.iOS
			: ImpellerFlyoutItemLook.Drawn;

	/// <summary>The default tokens for a look, light or dark.</summary>
	public static ImpellerFlyoutItemStyle For(ImpellerFlyoutItemLook look, bool dark, bool highContrast = false) => look switch
	{
		// BaseShellItem.CreateDefaultFlyoutItemCell, Android: a 50 tall grid, a 54 wide icon column with a 24 icon,
		// the label 20 after it in sans-serif-medium 14, black at 87% (light) or white (dark). Width: the Android
		// ShellFlyoutRenderer's default, the shorter screen side less the action bar (56), at most 6 action bars (336).
		ImpellerFlyoutItemLook.Android => Native(dark, highContrast) with
		{
			RowHeight = 50,
			IconColumnWidth = 54,
			IconSize = 24,
			TextMargin = 20,
			FontWeight = 500,
			SelectedFontWeight = 500,
			TextColor = dark ? RenderColors.White : highContrast ? RenderColors.Black : RenderColors.Black.WithAlpha(0xDE),
			SelectedTextColor = dark ? RenderColors.White : highContrast ? RenderColors.Black : RenderColors.Black.WithAlpha(0xDE),
			PaneWidth = 0,
			PaneWidthInset = 56,
			PaneMaxWidth = 336,
		},
		// iOS / Mac Catalyst: a 44 tall grid, a 50 wide icon column with a 22 icon, the label right after it in bold 14
		// with Label's default color. Width: SlideFlyoutTransition, 80% of the shorter side, 320 on an iPad.
		ImpellerFlyoutItemLook.iOS => Native(dark, highContrast) with
		{
			RowHeight = 44,
			IconColumnWidth = 50,
			IconSize = 22,
			TextMargin = 0,
			FontWeight = 700,
			SelectedFontWeight = 700,
			TextColor = dark ? RenderColors.White : RenderColors.Black,
			SelectedTextColor = dark ? RenderColors.White : RenderColors.Black,
			PaneWidth = 0,
			PaneWidthFactor = 0.8,
			TabletPaneWidth = 320,
		},
		_ => new ImpellerFlyoutItemStyle(),
	};

	// What MAUI's default template shares on Android and iOS: the "Selected" visual state's background (black at 10% in
	// light, white at 10% in dark) on a full-width, square row; icons drawn as they are; no list padding.
	static ImpellerFlyoutItemStyle Native(bool dark, bool highContrast)
	{
		var alpha = (byte)(highContrast ? 0x40 : 0x1A);
		var highlight = (dark ? RenderColors.White : RenderColors.Black).WithAlpha(alpha);
		return new ImpellerFlyoutItemStyle
		{
			ListPadding = 0,
			RowInset = 0,
			HighlightInset = 0,
			HighlightCornerRadius = 0,
			LeadingPadding = 0,
			TintIcons = false,
			SelectedBackground = highlight,
			HoverBackground = (dark ? RenderColors.White : RenderColors.Black).WithAlpha(0x0D),
		};
	}
}
