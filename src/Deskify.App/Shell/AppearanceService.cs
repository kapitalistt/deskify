using Deskify.Core.Logging;
using Deskify.Core.Settings;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Deskify.Core.Design;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Deskify.Shell;

public sealed class AppearanceService(Window window, FrameworkElement root)
{
    private AppTheme? _theme;
    private BackdropKind? _backdrop;
    private string? _accent;
    private GlassBackdrop? _glass;
    private double _panelOpacity = -1;
    private bool _hooked;
    private readonly UISettings _uiSettings = new();

    public static bool IsMicaSupported => MicaController.IsSupported();

    public void Apply(AppearanceSettings s)
    {
        if (!_hooked)
        {
            _hooked = true;
            root.ActualThemeChanged += (_, _) => OnActualThemeChanged();
            _uiSettings.ColorValuesChanged += (_, _) => window.DispatcherQueue.TryEnqueue(() =>
            {
                if (_accent == "system") { _accent = null; Apply(App.Current!.Settings.Current.Appearance); }
            });
        }
        if (_theme != s.Theme) ApplyTheme(s.Theme);
        if (_backdrop != s.Backdrop) ApplyBackdrop(s.Backdrop);
        var accent = s.UseSystemAccent ? "system" : s.CustomAccent;
        if (_accent != accent) ApplyAccent(s);
        if (_glass is not null) _glass.Transparency = s.WindowTransparency;
        Deskify.Design.HeadingStyle.SetFont(s.HeadingFont);
        if (_panelOpacity != s.PanelOpacity)
        {
            _panelOpacity = s.PanelOpacity;
            Deskify.Design.GlassPalette.Apply(root.ActualTheme == ElementTheme.Dark, _panelOpacity);
        }
    }

    private void OnActualThemeChanged()
    {
        var dark = root.ActualTheme == ElementTheme.Dark;
        UpdateCaptionButtons();
        TrayIcon.SetMenuTheme(dark);
        if (_glass is not null) _glass.IsDark = dark;
        Deskify.Design.GlassPalette.Apply(dark, Math.Max(0, _panelOpacity));
    }

    private void ApplyAccent(AppearanceSettings s)
    {
        _accent = s.UseSystemAccent ? "system" : s.CustomAccent;
        try
        {
            Dictionary<string, Color> shades;
            if (s.UseSystemAccent)
            {
                shades = new()
                {
                    ["SystemAccentColor"] = _uiSettings.GetColorValue(UIColorType.Accent),
                    ["SystemAccentColorLight1"] = _uiSettings.GetColorValue(UIColorType.AccentLight1),
                    ["SystemAccentColorLight2"] = _uiSettings.GetColorValue(UIColorType.AccentLight2),
                    ["SystemAccentColorLight3"] = _uiSettings.GetColorValue(UIColorType.AccentLight3),
                    ["SystemAccentColorDark1"] = _uiSettings.GetColorValue(UIColorType.AccentDark1),
                    ["SystemAccentColorDark2"] = _uiSettings.GetColorValue(UIColorType.AccentDark2),
                    ["SystemAccentColorDark3"] = _uiSettings.GetColorValue(UIColorType.AccentDark3),
                };
            }
            else
            {
                var accent = ColorUtil.Parse(s.CustomAccent, new Argb(255, 0x7C, 0xA0, 0xFF));
                shades = ColorUtil.AccentShades(accent).ToDictionary(kv => kv.Key, kv => Color.FromArgb(255, kv.Value.R, kv.Value.G, kv.Value.B));
            }

            var res = Application.Current.Resources;
            foreach (var (key, color) in shades) res[key] = color;

            var controls = res.MergedDictionaries.OfType<Microsoft.UI.Xaml.Controls.XamlControlsResources>().FirstOrDefault();
            if (controls is null) { Log.Warn("Appearance", "Control resources not found; accent not applied."); return; }

            if (s.UseSystemAccent)
            {
                Recolor(controls, "Default", shades, "SystemAccentColorLight2", "SystemAccentColorLight3", "SystemAccentColorLight3", "SystemAccentColorLight2");
                Recolor(controls, "Light", shades, "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3", "SystemAccentColorDark1");
            }
            else
            {
                Recolor(controls, "Default", shades, "SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColor");
                Recolor(controls, "Light", shades, "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3", "SystemAccentColorDark1");
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Appearance", "Could not apply accent color.", ex);
        }
    }

    private static void Recolor(ResourceDictionary controls, string theme, Dictionary<string, Color> shades,
        string fill, string textPrimary, string textSecondary, string textTertiary)
    {
        if (!controls.ThemeDictionaries.TryGetValue(theme, out var d) || d is not ResourceDictionary dict) return;
        void Set(string key, Color c)
        {
            if (dict.TryGetValue(key, out var v) && v is SolidColorBrush b) b.Color = c;
        }
        var f = shades[fill];
        Set("AccentFillColorDefaultBrush", f);
        Set("AccentFillColorSecondaryBrush", Color.FromArgb(0xE6, f.R, f.G, f.B));
        Set("AccentFillColorTertiaryBrush", Color.FromArgb(0xCC, f.R, f.G, f.B));
        Set("AccentTextFillColorPrimaryBrush", shades[textPrimary]);
        Set("AccentTextFillColorSecondaryBrush", shades[textSecondary]);
        Set("AccentTextFillColorTertiaryBrush", shades[textTertiary]);
        Set("AccentFillColorSelectedTextBackgroundBrush", shades["SystemAccentColor"]);
        Set("SystemControlHighlightAccentBrush", shades["SystemAccentColor"]);
        Set("SystemControlForegroundAccentBrush", shades["SystemAccentColor"]);
        Set("SystemControlBackgroundAccentBrush", shades["SystemAccentColor"]);
    }

    private void ApplyTheme(AppTheme theme)
    {
        _theme = theme;
        root.RequestedTheme = theme switch
        {
            AppTheme.Dark => ElementTheme.Dark,
            AppTheme.Light => ElementTheme.Light,
            _ => ElementTheme.Default,
        };
        OnActualThemeChanged();
        if (_backdrop == BackdropKind.Solid) ApplyBackdrop(BackdropKind.Solid);
    }

    private void ApplyBackdrop(BackdropKind kind)
    {
        _backdrop = kind;
        try
        {
            var effective = kind;
            if (kind is BackdropKind.Mica or BackdropKind.MicaAlt && !IsMicaSupported)
                effective = DesktopAcrylicController.IsSupported() ? BackdropKind.Acrylic : BackdropKind.Solid;

            if (effective == BackdropKind.Acrylic && !DesktopAcrylicController.IsSupported()) effective = BackdropKind.Solid;
            _glass = effective == BackdropKind.Acrylic
                ? new GlassBackdrop
                {
                    IsDark = root.ActualTheme == ElementTheme.Dark,
                    Transparency = App.Current!.Settings.Current.Appearance.WindowTransparency,
                }
                : null;
            window.SystemBackdrop = effective switch
            {
                BackdropKind.Mica => new MicaBackdrop { Kind = MicaKind.Base },
                BackdropKind.MicaAlt => new MicaBackdrop { Kind = MicaKind.BaseAlt },
                BackdropKind.Acrylic => _glass,
                _ => null,
            };
            if (root is Microsoft.UI.Xaml.Controls.Panel panel)
            {
                panel.Background = effective == BackdropKind.Solid
                    ? (Brush)Application.Current.Resources["SolidBackgroundFillColorBaseBrush"]
                    : new SolidColorBrush(Colors.Transparent);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Appearance", $"Could not apply backdrop {kind}.", ex);
        }
    }

    private void UpdateCaptionButtons()
    {
        var dark = root.ActualTheme == ElementTheme.Dark;
        var tb = window.AppWindow.TitleBar;
        var fg = dark ? Colors.White : Colors.Black;
        tb.ButtonForegroundColor = fg;
        tb.ButtonHoverForegroundColor = fg;
        tb.ButtonPressedForegroundColor = fg;
        tb.ButtonInactiveForegroundColor = dark ? Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x80, 0, 0, 0);
        tb.ButtonBackgroundColor = Colors.Transparent;
        tb.ButtonInactiveBackgroundColor = Colors.Transparent;
        tb.ButtonHoverBackgroundColor = dark ? Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x18, 0, 0, 0);
        tb.ButtonPressedBackgroundColor = dark ? Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x10, 0, 0, 0);
    }
}
