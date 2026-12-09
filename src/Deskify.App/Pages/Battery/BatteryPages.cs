using Deskify.Battery;
using Deskify.Core.Battery;
using Deskify.Core.Design;
using Deskify.Design.Controls;
using Deskify.Modules;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Deskify.Pages.Battery;

internal sealed class BatteryRows(StackPanel body)
{
    public bool Loading;
    public StackPanel Body => body;

    public static BatteryHub? Hub => App.Current?.Battery;
    public static BatteryHubSettings Settings => Hub?.Current ?? new BatteryHubSettings();

    public void Save(Action<BatteryHubSettings> change)
    {
        if (!Loading) Hub?.Update(change);
    }

    public void Section(string text) =>
        body.Children.Add(new TextBlock { Text = text, Style = (Style)Application.Current.Resources["DkSectionHeader"] });

    public SettingCard Row(string glyph, string header, string description, object? action)
    {
        var card = new SettingCard { Glyph = glyph, Header = header, Description = description, Action = action };
        body.Children.Add(card);
        return card;
    }

    public ToggleSwitch Toggle(bool value, Action<BatteryHubSettings, bool> set)
    {
        var t = new ToggleSwitch { IsOn = value, OnContent = "On", OffContent = "Off" };
        t.Toggled += (_, _) => Save(s => set(s, t.IsOn));
        return t;
    }

    public LabeledSlider Slider(SliderFormat format, double min, double max, double step, double value, Action<BatteryHubSettings, double> set)
    {
        var s = new LabeledSlider { Format = format, Minimum = min, Maximum = max, StepFrequency = step, Value = value };
        s.ValueChanged += (_, v) => Save(x => set(x, v));
        return s;
    }

    public ComboBox Choice<T>(T value, (T Value, string Label)[] options, Action<BatteryHubSettings, T> set) where T : struct, Enum
    {
        var c = new ComboBox { MinWidth = 220 };
        foreach (var (v, label) in options) c.Items.Add(new ComboBoxItem { Content = label, Tag = v });
        c.SelectedIndex = Array.FindIndex(options, o => o.Value.Equals(value));
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem { Tag: T v }) Save(s => set(s, v)); };
        return c;
    }
}

public sealed partial class BatteryDevicesPage : Page
{
    private readonly BatteryRows _rows;
    private readonly SettingCard _status;
    private readonly StackPanel _list = new();

    private static BatteryHub? Hub => BatteryRows.Hub;
    private static BatteryHubSettings Settings => BatteryRows.Settings;
    private void Save(Action<BatteryHubSettings> change) => _rows.Save(change);
    private SettingCard Row(string glyph, string header, string description, object? action) => _rows.Row(glyph, header, description, action);
    private ToggleSwitch Toggle(bool value, Action<BatteryHubSettings, bool> set) => _rows.Toggle(value, set);
    private void Section(string text) => _rows.Section(text);

    public BatteryDevicesPage()
    {
        InitializeComponent();
        Header.Subtitle = "Battery levels of your wireless devices, read from Windows' Bluetooth info and the Bluetooth battery service.";
        _rows = new BatteryRows(Body) { Loading = true };
        var refresh = new Button { Content = "Refresh now" };
        refresh.Click += (_, _) => { Hub?.Refresh(); _status!.Description = "Refreshing…"; };
        _status = Row("", "Devices", "", refresh);
        Row("", "Sample devices", "Made-up headset, mouse, keyboard and controller, to try the look on a PC without wireless devices.",
            Toggle(Settings.SampleDevices, (s, v) => s.SampleDevices = v));
        Section("Found devices");
        Body.Children.Add(_list);
        Body.Children.Add(new TextBlock
        {
            Text = "Not every device reports its battery to Windows. Headsets usually do over Bluetooth; many mice and keyboards only through their maker's app or receiver.",
            TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(20, 12, 0, 0), FontSize = 12,
        });
        _rows.Loading = false;
        Fill();
        Loaded += (_, _) => { if (Hub is { } h) h.DevicesChanged += OnChanged; };
        Unloaded += (_, _) => { if (Hub is { } h) h.DevicesChanged -= OnChanged; };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page) Header.Bind(page);
    }

    private void OnChanged(object? sender, EventArgs e) => Fill();

    private void Fill()
    {
        var hub = Hub;
        var s = Settings;
        if (hub is null) { _status.Description = "Battery Hub isn't running."; return; }
        _status.Description = (hub.LastRefresh is { } t ? $"Updated {t:t}" : "Looking…") + $" · sources: {string.Join(", ", hub.Sources.Where(n => n != "Sample" || s.SampleDevices))}";

        _list.Children.Clear();
        if (hub.Devices.Count == 0)
        {
            _list.Children.Add(new SettingCard { Glyph = "", Header = "No devices yet", Description = "Connect a Bluetooth device that reports its battery, or turn on sample devices." });
            return;
        }
        foreach (var d in hub.Devices.OrderBy(x => x.Connected ? 0 : 1).ThenBy(x => x.Name))
        {
            var id = d.Id;
            var shown = new ToggleSwitch { IsOn = !s.Hidden.Contains(id), OnContent = "Shown", OffContent = "Hidden" };
            shown.Toggled += (_, _) => Save(x => { x.Hidden.Remove(id); if (!shown.IsOn) x.Hidden.Add(id); });
            var pin = new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton
            {
                IsChecked = s.Pinned.Contains(id), Width = 40, Height = 34, Padding = new Thickness(0),
                Content = new FontIcon { Glyph = "", FontSize = 14 },
            };
            ToolTipService.SetToolTip(pin, "Pin: always first in the pill");
            pin.Click += (_, _) => Save(x => { x.Pinned.Remove(id); if (pin.IsChecked == true) x.Pinned.Add(id); });
            var name = new TextBox { Text = s.Names.GetValueOrDefault(id, ""), PlaceholderText = d.Name, Width = 170 };
            name.LostFocus += (_, _) => Save(x => { if (string.IsNullOrWhiteSpace(name.Text)) x.Names.Remove(id); else x.Names[id] = name.Text.Trim(); });
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { name, pin, shown } };
            _list.Children.Add(new SettingCard
            {
                Glyph = BatteryVisuals.GlyphOf(d.Kind),
                Header = $"{s.DisplayName(d)} · {BatteryVisuals.Percent(d)}",
                Description = $"{BatteryVisuals.StateText(d)} · {d.Source}",
                Action = actions,
            });
        }
    }
}

public sealed partial class BatteryWidgetPage : Page
{
    private readonly BatteryRows _rows;

    private static BatteryHub? Hub => BatteryRows.Hub;
    private static BatteryHubSettings Settings => BatteryRows.Settings;
    private void Save(Action<BatteryHubSettings> change) => _rows.Save(change);
    private SettingCard Row(string glyph, string header, string description, object? action) => _rows.Row(glyph, header, description, action);
    private ToggleSwitch Toggle(bool value, Action<BatteryHubSettings, bool> set) => _rows.Toggle(value, set);
    private LabeledSlider Slider(SliderFormat f, double min, double max, double step, double value, Action<BatteryHubSettings, double> set) => _rows.Slider(f, min, max, step, value, set);
    private ComboBox Choice<T>(T value, (T Value, string Label)[] options, Action<BatteryHubSettings, T> set) where T : struct, Enum => _rows.Choice(value, options, set);
    private void Section(string text) => _rows.Section(text);
    private bool Restoring { get => _rows.Loading; set => _rows.Loading = value; }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page) Header.Bind(page);
    }

    public BatteryWidgetPage()
    {
        InitializeComponent();
        Header.Subtitle = "Your mouse's battery, right in the taskbar. Rest the pointer on it (or click it) to see every device; just passing over it doesn't open anything.";
        _rows = new BatteryRows(Body) { Loading = true };
        var s = Settings;
        Row("", "Battery widget", "Show the pill.", Toggle(s.Enabled, (x, v) => x.Enabled = v));

        Section("Placement");
        var move = new ToggleSwitch { OnContent = "Drag the pill now", OffContent = "Off" };
        move.Toggled += (_, _) => { if (Hub is { } h) h.MoveMode = move.IsOn; };
        var reset = new Button { Content = "Default spot" };
        reset.Click += (_, _) => Save(x => { x.X = null; x.Y = null; });
        var moveRow = new SettingCard { Glyph = "", Header = "Move", Description = "Turn on, drag the pill where you want it, turn off.",
            Action = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { reset, move } } };
        void ShowPlacementRows(PillPlacement p)
        {
            moveRow.Visibility = p == PillPlacement.Taskbar ? Visibility.Collapsed : Visibility.Visible;
            if (p == PillPlacement.Taskbar) move.IsOn = false;
        }
        var placement = Choice(s.Placement, [
            (PillPlacement.Taskbar, "In the taskbar, by the clock"),
            (PillPlacement.Desktop, "On the desktop"),
            (PillPlacement.Floating, "Floating, above all windows")], (x, v) => { x.Placement = v; });
        placement.SelectionChanged += (_, _) => { if (placement.SelectedItem is ComboBoxItem { Tag: PillPlacement p }) ShowPlacementRows(p); };
        Row("", "Where", "In the taskbar: part of the taskbar itself, right beside the tray icons. The pill is a small card on the desktop or above all windows.", placement);
        Body.Children.Add(moveRow);
        ShowPlacementRows(s.Placement);
        Unloaded += (_, _) => { if (Hub is { } h) h.MoveMode = false; };

        Section("Opening the panel");
        var delayRow = new SettingCard { Glyph = "", Header = "Hover delay", Description = "How long the pointer rests on the widget before the panel opens. Moving away sooner cancels.",
            Action = Slider(SliderFormat.Milliseconds, BatteryHubSettings.MinHoverDelay, BatteryHubSettings.MaxHoverDelay, 50, s.HoverDelayMs, (x, v) => x.HoverDelayMs = (int)Math.Round(v)) };
        var trigger = Choice(s.Trigger, [(ExpandTrigger.ArrowHover, "Rest the pointer on it"), (ExpandTrigger.ArrowClick, "Click it")], (x, v) => x.Trigger = v);
        trigger.SelectionChanged += (_, _) => delayRow.Visibility = trigger.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        Row("", "Open with", "Clicking always works too.", trigger);
        Body.Children.Add(delayRow);
        delayRow.Visibility = s.Trigger == ExpandTrigger.ArrowHover ? Visibility.Visible : Visibility.Collapsed;
        Row("", "Close delay", "How long the panel stays after the pointer leaves the pill and the panel.",
            Slider(SliderFormat.Milliseconds, 100, 3000, 50, s.CloseDelayMs, (x, v) => x.CloseDelayMs = (int)Math.Round(v)));

        Section("What it shows");
        Row("", "Devices shown", "Pinned devices first, then the mouse, then the lowest. The panel always lists every device.",
            Slider(SliderFormat.Number, 1, 4, 1, s.PillDevices, (x, v) => x.PillDevices = (int)Math.Round(v)));
        Row("", "Taskbar look", "Ring: the mouse inside a round gauge. Battery: a small battery beside it. Bar: a thin bar under it.",
            Choice(s.Look, [(TaskbarLook.Ring, "Ring"), (TaskbarLook.Capsule, "Battery"), (TaskbarLook.Bar, "Bar")], (x, v) => x.Look = v));
        Row("", "Percentages", "Next to the device icon.", Toggle(s.ShowPercent, (x, v) => x.ShowPercent = v));
        Row("", "Also show time left", "Every few seconds the percent gives way to about how long the battery lasts (or until it's full). Appears after a little while of use.",
            Toggle(s.CycleInfo, (x, v) => x.CycleInfo = v));
        Row("", "Animations", "Rolling numbers, a shine while charging, a gentle pulse when low. Also off when Windows animation effects are off.",
            Toggle(s.Animations, (x, v) => x.Animations = v));
        Row("", "Hide disconnected devices", "Off: they stay, dimmed, with when they were last seen.", Toggle(s.HideDisconnected, (x, v) => x.HideDisconnected = v));
        Row("", "Check every", "Seconds between readings.",
            Slider(SliderFormat.Number, BatteryHubSettings.MinRefresh, BatteryHubSettings.MaxRefresh, 15, s.RefreshSeconds, (x, v) => x.RefreshSeconds = (int)Math.Round(v)));

        Section("Low battery");
        Row("", "Low at", "Below this the level turns the low color.",
            Slider(SliderFormat.WholePercent, 0.05, 0.5, 0.01, s.LowThreshold / 100.0, (x, v) => x.LowThreshold = (int)Math.Round(v * 100)));
        Row("", "Notify", "A Windows notification once per drop (again only after it charged).", Toggle(s.NotifyLow, (x, v) => x.NotifyLow = v));

        Section("Look");
        AddLook(s);
        Restoring = false;
    }

    private static readonly (string Label, Func<SurfaceStyle?> Make)[] Looks =
    [
        ("Same as widgets", () => null),
        ("Standard", () => SurfaceStyle.FromPreset(SurfacePreset.Standard)),
        ("Transparent", () => SurfaceStyle.FromPreset(SurfacePreset.Transparent)),
        ("Acrylic", () => SurfaceStyle.FromPreset(SurfacePreset.Acrylic)),
        ("Outline", () => SurfaceStyle.FromPreset(SurfacePreset.Outline)),
        ("Solid", () => SurfaceStyle.FromPreset(SurfacePreset.Solid)),
        ("Own style", () => (Settings.Style ?? App.Current!.Settings.Current.Appearance.WidgetStyle).Clone()),
    ];

    private void AddLook(BatteryHubSettings s)
    {
        var look = new ComboBox { MinWidth = 220 };
        foreach (var (label, _) in Looks) look.Items.Add(label);
        look.SelectedIndex = s.Style is null ? 0 : Looks.Length - 1;
        Row("", "Style", "Follow Settings › Widget style, or pick one for the pill and panel.", look);

        SurfaceStyle StyleNow() => (Settings.Style ?? App.Current!.Settings.Current.Appearance.WidgetStyle).Clone();
        void Edit(Action<SurfaceStyle> change) => Save(x => { var st = StyleNow(); change(st); x.Style = st.Normalize(); });

        var bg = new ColorPickerButton { Value = StyleNow().Background };
        bg.ValueChanged += (_, v) => Edit(st => st.Background = v);
        var opacity = new LabeledSlider { Format = SliderFormat.WholePercent, Minimum = 0, Maximum = 1, StepFrequency = 0.01, Value = StyleNow().BackgroundOpacity };
        opacity.ValueChanged += (_, v) => Edit(st => st.BackgroundOpacity = Math.Round(v, 2));
        var text = new ColorPickerButton { Value = StyleNow().Foreground };
        text.ValueChanged += (_, v) => Edit(st => st.Foreground = v);
        var own = new[]
        {
            Row("", "Background", "", bg),
            Row("", "Transparency", "Lower is more see-through.", opacity),
            Row("", "Text color", "", text),
        };
        foreach (var r in own) r.Visibility = s.Style is null ? Visibility.Collapsed : Visibility.Visible;

        look.SelectionChanged += (_, _) =>
        {
            if (Restoring || look.SelectedIndex < 0) return;
            var made = Looks[look.SelectedIndex].Make();
            Save(x => x.Style = made?.Normalize());
            foreach (var r in own) r.Visibility = made is null ? Visibility.Collapsed : Visibility.Visible;
            if (made is not null) { Restoring = true; bg.Value = made.Background; opacity.Value = made.BackgroundOpacity; text.Value = made.Foreground; Restoring = false; }
        };

        var level = new ColorPickerButton { Value = s.LevelColor ?? StyleNow().Highlight };
        level.ValueChanged += (_, v) => Save(x => x.LevelColor = v);
        var low = new ColorPickerButton { Value = s.LowColor };
        low.ValueChanged += (_, v) => Save(x => x.LowColor = v);
        var charging = new ColorPickerButton { Value = s.ChargingColor };
        charging.ValueChanged += (_, v) => Save(x => x.ChargingColor = v);
        Row("", "Level color", "Bars of devices with enough charge.", level);
        Row("", "Low color", "", low);
        Row("", "Charging color", "", charging);
    }
}
