using Deskify.Core.Design;
using Deskify.Core.Settings;
using Deskify.Design.Controls;
using Deskify.Design.Surfaces;
using Deskify.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Deskify.Pages.Settings;

public sealed partial class WidgetStylePage : Page
{
    public static readonly string[] Paths = ["appearance.widgetStyle"];

    private const string DefaultFontLabel = "Default (Segoe UI Variable)";

    private readonly SettingsService _settings = App.Current!.Settings;
    private readonly SurfacePresenter _clock = new() { BaseWidth = 200, BaseHeight = 140 };
    private readonly SurfacePresenter _calendar = new() { BaseWidth = 230, BaseHeight = 236, BasePadding = 18 };
    private readonly SurfacePresenter _note = new() { BaseWidth = 200, BaseHeight = 52, BasePadding = 16 };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly List<(SurfacePreset Preset, SurfacePresenter Tile)> _presetTiles = [];
    private SurfaceStyle _style;
    private bool _loading = true;

    public WidgetStylePage()
    {
        InitializeComponent();
        _style = _settings.Current.Appearance.WidgetStyle.Clone();

        ClockSlot.Content = _clock;
        CalendarSlot.Content = _calendar;
        NoteSlot.Content = _note;
        foreach (var s in new[] { _clock, _calendar, _note }) s.ShadowReceiver = PreviewBackdrop;

        BuildPresetTiles();
        FontBox.ItemsSource = new[] { DefaultFontLabel }.Concat(FontCatalog.ForPicker()).ToList();

        WireEvents();
        LoadControls();
        RenderPreview();

        _tick.Tick += (_, _) =>
        {
            RenderClock();
            if (DateTime.Now.Second == 0) RenderPresetTiles();
        };
        Loaded += async (_, _) =>
        {
            _tick.Start();
            WallpaperImage.Source = await WallpaperSource.LoadAsync();
        };
        Unloaded += (_, _) => _tick.Stop();
        ActualThemeChanged += (_, _) => RenderPreview();
    }

    private bool IsDark => ActualTheme != ElementTheme.Light;


    private static readonly (SurfacePreset Preset, string Name, string Hint)[] Presets =
    [
        (SurfacePreset.Standard, "Standard", "Tinted glass"),
        (SurfacePreset.Transparent, "Transparent", "Text only"),
        (SurfacePreset.Acrylic, "Acrylic", "Frosted blur"),
        (SurfacePreset.Outline, "Outline", "Thin border"),
        (SurfacePreset.Solid, "Solid", "Opaque card"),
    ];

    private void BuildPresetTiles()
    {
        foreach (var (preset, name, hint) in Presets)
        {
            var tile = new SurfacePresenter { BaseWidth = 120, BaseHeight = 64, BasePadding = 12, ShadowReceiver = null };
            var swatchBackground = new Grid { Width = 156, Height = 92, CornerRadius = new CornerRadius(18) };
            swatchBackground.Children.Add(new Microsoft.UI.Xaml.Shapes.Rectangle
            {
                Fill = new LinearGradientBrush
                {
                    StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop { Color = Windows.UI.Color.FromArgb(255, 0x4A, 0x5A, 0x7A), Offset = 0 },
                        new GradientStop { Color = Windows.UI.Color.FromArgb(255, 0x1A, 0x1E, 0x28), Offset = 1 },
                    },
                },
            });
            tile.HorizontalAlignment = HorizontalAlignment.Center;
            tile.VerticalAlignment = VerticalAlignment.Center;
            swatchBackground.Children.Add(tile);
            _presetTiles.Add((preset, tile));

            var item = new StackPanel { Spacing = 6, Margin = new Thickness(4), Tag = preset };
            item.Children.Add(swatchBackground);
            item.Children.Add(new StackPanel
            {
                Margin = new Thickness(2, 0, 0, 4),
                Children =
                {
                    new TextBlock { Text = name },
                    new TextBlock { Text = hint, Style = (Style)Application.Current.Resources["DkCaption"] },
                },
            });
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, name);
            PresetList.Items.Add(item);
        }
        RenderPresetTiles();
    }

    private void RenderPresetTiles()
    {
        foreach (var (preset, tile) in _presetTiles)
        {
            var s = SurfaceStyle.FromPreset(preset, IsDark, keep: _style);
            s.Scale = 1; s.Spacing = 1;
            tile.SurfaceStyle = s;
            tile.Body = new TextBlock { Text = DateTime.Now.ToString("t"), FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }
    }

    private void PresetList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || PresetList.SelectedItem is not FrameworkElement { Tag: SurfacePreset preset }) return;
        if (preset == _style.Preset && e.RemovedItems.Count == 0) return;
        Change(_ => _style = SurfaceStyle.FromPreset(preset, IsDark, keep: _style), reloadControls: true);
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e) =>
        Change(_ => _style = SurfaceStyle.FromPreset(_style.Preset, IsDark, keep: _style), reloadControls: true);


    private void WireEvents()
    {
        BackgroundColor.ValueChanged += (_, v) => Change(s => s.Background = v);
        BackgroundOpacity.ValueChanged += (_, v) => Change(s => s.BackgroundOpacity = v);
        BlurToggle.Toggled += (_, _) => Change(s => s.Material = BlurToggle.IsOn ? SurfaceMaterial.Blurred : (s.BackgroundOpacity > 0 ? SurfaceMaterial.Tinted : SurfaceMaterial.None));
        ShadowToggle.Toggled += (_, _) => Change(s => s.Shadow = ShadowToggle.IsOn);
        BorderColor.ValueChanged += (_, v) => Change(s => s.Border = v);
        BorderOpacity.ValueChanged += (_, v) => Change(s => s.BorderOpacity = v);
        BorderWidth.ValueChanged += (_, v) => Change(s => s.BorderWidth = v);
        CornerRadiusSlider.ValueChanged += (_, v) => Change(s => s.CornerRadius = v);
        TextColor.ValueChanged += (_, v) => Change(s => s.Foreground = v);
        SecondaryOpacity.ValueChanged += (_, v) => Change(s => s.SecondaryOpacity = v);
        UseAccentToggle.Toggled += (_, _) => Change(s => s.UseAccent = UseAccentToggle.IsOn);
        HighlightColor.ValueChanged += (_, v) => Change(s => s.Highlight = v);
        ScaleSlider.ValueChanged += (_, v) => Change(s => s.Scale = v);
        SpacingSlider.ValueChanged += (_, v) => Change(s => s.Spacing = v);
        FontBox.SelectionChanged += (_, _) =>
        {
            if (FontBox.SelectedItem is string f) Change(s => s.FontFamily = f == DefaultFontLabel ? null : f);
        };
    }

    private void LoadControls()
    {
        _loading = true;
        var s = _style;
        PresetList.SelectedItem = PresetList.Items.OfType<FrameworkElement>().FirstOrDefault(i => (SurfacePreset)i.Tag == s.Preset);
        BackgroundColor.Value = s.Background;
        BackgroundOpacity.Value = s.BackgroundOpacity;
        BlurToggle.IsOn = s.Material == SurfaceMaterial.Blurred;
        ShadowToggle.IsOn = s.Shadow;
        BorderColor.Value = s.Border;
        BorderOpacity.Value = s.BorderOpacity;
        BorderWidth.Value = s.BorderWidth;
        CornerRadiusSlider.Value = s.CornerRadius;
        TextColor.Value = s.Foreground;
        SecondaryOpacity.Value = s.SecondaryOpacity;
        UseAccentToggle.IsOn = s.UseAccent;
        HighlightColor.Value = s.Highlight;
        HighlightCard.Visibility = s.UseAccent ? Visibility.Collapsed : Visibility.Visible;
        ScaleSlider.Value = s.Scale;
        SpacingSlider.Value = s.Spacing;
        FontBox.SelectedItem = s.FontFamily is null ? DefaultFontLabel
            : (FontBox.ItemsSource as IEnumerable<string>)!.FirstOrDefault(f => string.Equals(f, s.FontFamily, StringComparison.OrdinalIgnoreCase)) ?? DefaultFontLabel;
        _loading = false;
    }

    private void Change(Action<SurfaceStyle> mutate, bool reloadControls = false)
    {
        if (_loading) return;
        mutate(_style);
        _style.Normalize();
        var saved = _style.Clone();
        _settings.Update(x => x.Appearance.WidgetStyle = saved);
        if (reloadControls) LoadControls();
        HighlightCard.Visibility = _style.UseAccent ? Visibility.Collapsed : Visibility.Visible;
        RenderPreview();
    }


    private void RenderPreview()
    {
        foreach (var p in new[] { _clock, _calendar, _note }) p.SurfaceStyle = _style;
        _calendar.Body = StylePreviewContent.Calendar(_calendar.Brushes, DateTime.Today);
        _note.Body = StylePreviewContent.Note(_note.Brushes);
        RenderClock();
        RenderPresetTiles();
    }

    private void RenderClock() => _clock.Body = StylePreviewContent.Clock(_clock.Brushes, DateTime.Now);

    protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        if (e.Parameter is Deskify.Modules.ModulePage page) Header.Bind(page);
    }
}
