using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Impeller.Linux;

/// <summary>
/// Feeds the desktop's accessibility settings to <see cref="ImpellerAccessibilitySettings"/>, from GtkSettings (which GTK
/// fills from the settings portal, XSETTINGS or GSettings, whatever the desktop uses) and GNOME's GSettings where its
/// schemas are installed:
/// <list type="bullet">
/// <item>reduce motion: <c>gtk-enable-animations</c> off, <c>gtk-interface-reduced-motion</c> (GTK 4.20) set to reduce, or
/// <c>org.gnome.desktop.interface enable-animations</c> off (GTK on X11 only sees it through an XSETTINGS daemon);</item>
/// <item>increased contrast: <c>gtk-interface-contrast</c> (GTK 4.20) set to more, a HighContrast GTK theme, or
/// <c>org.gnome.desktop.a11y.interface high-contrast</c>;</item>
/// <item>text scale: <c>org.gnome.desktop.interface text-scaling-factor</c>, else <c>gtk-xft-dpi</c> over 96;</item>
/// <item>screen reader: <c>org.gnome.desktop.a11y.applications screen-reader-enabled</c> (Orca's switch).</item>
/// </list>
/// Read at start and again whenever one of those GtkSettings properties or GSettings keys changes.
/// </summary>
static partial class LinuxAccessibilitySettings
{
	const string GnomeInterface = "org.gnome.desktop.interface";
	const string GnomeA11yInterface = "org.gnome.desktop.a11y.interface";
	const string GnomeA11yApplications = "org.gnome.desktop.a11y.applications";

	static readonly string[] s_gtkProperties = ["gtk-enable-animations", "gtk-interface-reduced-motion", "gtk-interface-contrast", "gtk-theme-name", "gtk-xft-dpi"];

	// Kept alive for their change signals.
	static readonly Dictionary<string, Gio.Settings?> s_gsettings = new();
	static bool s_observing;

	public static void Start()
	{
		Read();
		if (s_observing)
			return;
		s_observing = true;
		if (Gtk.Settings.GetDefault() is { } settings)
		{
			settings.OnNotify += (_, args) =>
			{
				if (s_gtkProperties.Contains(args.Pspec.GetName()))
					Read();
			};
		}
		foreach (var gsettings in new[] { GSettings(GnomeInterface), GSettings(GnomeA11yInterface), GSettings(GnomeA11yApplications) }.OfType<Gio.Settings>())
			gsettings.OnChanged += (_, _) => Read();
	}

	static void Read()
	{
		var gtk = Gtk.Settings.GetDefault();
		var reducedMotion = gtk is not null && HasProperty(gtk, "gtk-interface-reduced-motion") && gtk.GtkInterfaceReducedMotion == Gtk.ReducedMotion.Reduce;
		var moreContrast = gtk is not null && HasProperty(gtk, "gtk-interface-contrast") && gtk.GtkInterfaceContrast == Gtk.InterfaceContrast.More;
		var contrastTheme = gtk?.GtkThemeName?.Contains("HighContrast", StringComparison.OrdinalIgnoreCase) ?? false;
		ImpellerAccessibilitySettings.Update(
			reduceMotion: gtk is { GtkEnableAnimations: false } || reducedMotion || BooleanOrNull(GnomeInterface, "enable-animations") is false,
			increaseContrast: moreContrast || contrastTheme || Boolean(GnomeA11yInterface, "high-contrast"),
			textScale: Double(GnomeInterface, "text-scaling-factor") ?? XftTextScale(gtk),
			screenReader: Boolean(GnomeA11yApplications, "screen-reader-enabled"));
		if (ImpellerAccessibilityDebug.Enabled)
			ImpellerAccessibilityDebug.Log($"settings: reduce motion {ImpellerAccessibilitySettings.ReduceMotion}, contrast {ImpellerAccessibilitySettings.IncreaseContrast}, text scale {ImpellerAccessibilitySettings.TextScale}, screen reader {ImpellerAccessibilitySettings.IsScreenReaderRunning} (gtk-xft-dpi {gtk?.GtkXftDpi}, gtk-enable-animations {gtk?.GtkEnableAnimations})");
	}

	/// <summary>gtk-xft-dpi is 1024 × the font DPI (-1: unset); 96 DPI is a scale of 1.</summary>
	static double XftTextScale(Gtk.Settings? gtk) => gtk?.GtkXftDpi is > 0 and var dpi ? dpi / (96.0 * 1024) : 1;

	static bool Boolean(string schema, string key) => BooleanOrNull(schema, key) ?? false;

	static bool? BooleanOrNull(string schema, string key) => GSettings(schema) is { } settings && HasKey(schema, key) ? settings.GetBoolean(key) : null;

	static double? Double(string schema, string key) => GSettings(schema) is { } settings && HasKey(schema, key) ? settings.GetDouble(key) : null;

	/// <summary>
	/// A GSettings object for an installed schema, or null: g_settings_new aborts the process on a schema that isn't
	/// installed (any non-GNOME system), so the schema source is asked first.
	/// </summary>
	static Gio.Settings? GSettings(string schema)
	{
		if (s_gsettings.TryGetValue(schema, out var cached))
			return cached;
		var settings = Lookup(schema) is not null ? Gio.Settings.New(schema) : null;
		s_gsettings[schema] = settings;
		return settings;
	}

	static Gio.SettingsSchema? Lookup(string schema) => Gio.SettingsSchemaSource.GetDefault()?.Lookup(schema, true);

	static bool HasKey(string schema, string key) => Lookup(schema)?.HasKey(key) ?? false;

	/// <summary>Whether this GTK has a settings property (gtk-interface-* are GTK 4.20 and later).</summary>
	static unsafe bool HasProperty(Gtk.Settings settings, string name)
	{
		var instance = settings.Handle.DangerousGetHandle();
		var objectClass = *(nint*)instance;
		return FindProperty(objectClass, name) != 0;
	}

	[LibraryImport("libgobject-2.0.so.0", EntryPoint = "g_object_class_find_property", StringMarshalling = StringMarshalling.Utf8)]
	private static partial nint FindProperty(nint objectClass, string name);
}
