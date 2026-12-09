using Deskify.Core.Settings;
using Deskify.Modules;
using Deskify.Services;
using Deskify.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Deskify.Pages.Settings;

public sealed partial class AppearancePage : Page
{
    public static readonly string[] Paths =
    [
        "appearance.theme", "appearance.backdrop", "appearance.windowTransparency", "appearance.panelOpacity",
        "appearance.useSystemAccent", "appearance.customAccent", "appearance.headingFont",
    ];

    private readonly SettingsService _settings = App.Current!.Settings;
    private bool _loading = true;

    public AppearancePage()
    {
        InitializeComponent();
        if (!AppearanceService.IsMicaSupported)
            BackdropCard.Description = "Mica needs Windows 11; Glass is used instead on this PC.";
        TransparencySlider.ValueChanged += (_, v) => { if (!_loading) _settings.Update(x => x.Appearance.WindowTransparency = Math.Round(v, 3)); };
        PanelOpacitySlider.ValueChanged += (_, v) => { if (!_loading) _settings.Update(x => x.Appearance.PanelOpacity = Math.Round(v, 3)); };
        AccentPicker.ValueChanged += (_, hex) => { if (!_loading) _settings.Update(x => x.Appearance.CustomAccent = hex); };
        HeadingFontBox.ItemsSource = FontCatalog.ForPicker();
        LoadControls();
        _settings.Changed += OnSettingsChanged;
        Unloaded += (_, _) => _settings.Changed -= OnSettingsChanged;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page) Header.Bind(page);
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => DispatcherQueue.TryEnqueue(LoadControls);

    private void LoadControls()
    {
        _loading = true;
        var a = _settings.Current.Appearance;
        Select(ThemeBox, a.Theme.ToString());
        Select(BackdropBox, a.Backdrop.ToString());
        TransparencySlider.Value = a.WindowTransparency;
        PanelOpacitySlider.Value = a.PanelOpacity;
        UpdateTransparencyCard(a.Backdrop);
        Select(AccentModeBox, a.UseSystemAccent ? "System" : "Custom");
        AccentPicker.Value = a.CustomAccent;
        AccentPicker.Visibility = a.UseSystemAccent ? Visibility.Collapsed : Visibility.Visible;
        HeadingFontBox.SelectedItem = (HeadingFontBox.ItemsSource as IEnumerable<string>)?
            .FirstOrDefault(f => f.Equals(a.HeadingFont, StringComparison.OrdinalIgnoreCase));
        _loading = false;
    }

    private static void Select(ComboBox box, string tag) =>
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == tag) ?? box.Items[0];

    private static T? SelectedEnum<T>(ComboBox box) where T : struct, Enum =>
        box.SelectedItem is ComboBoxItem { Tag: string tag } && Enum.TryParse<T>(tag, out var v) ? v : null;

    private void ThemeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || SelectedEnum<AppTheme>(ThemeBox) is not { } theme) return;
        _settings.Update(s => s.Appearance.Theme = theme);
    }

    private void BackdropBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || SelectedEnum<BackdropKind>(BackdropBox) is not { } kind) return;
        _settings.Update(s => s.Appearance.Backdrop = kind);
        UpdateTransparencyCard(kind);
    }

    private void UpdateTransparencyCard(BackdropKind kind)
    {
        var glass = kind == BackdropKind.Acrylic;
        TransparencySlider.IsEnabled = glass;
        TransparencyCard.Description = glass ? "How much of the desktop shows through the glass." : "Available with the Glass material.";
    }

    private void AccentModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || AccentModeBox.SelectedItem is not ComboBoxItem { Tag: string mode }) return;
        var system = mode == "System";
        AccentPicker.Visibility = system ? Visibility.Collapsed : Visibility.Visible;
        _settings.Update(s => s.Appearance.UseSystemAccent = system);
    }

    private void HeadingFontBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || HeadingFontBox.SelectedItem is not string font) return;
        _settings.Update(s => s.Appearance.HeadingFont = font);
    }
}
