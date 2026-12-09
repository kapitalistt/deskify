using Deskify.Core.Seasons;
using Deskify.Design.Controls;
using Deskify.Modules;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Deskify.Pages.Personalization;

public sealed partial class SeasonsPage : Page
{
    private bool _loading;
    private TextBlock? _status;

    public SeasonsPage()
    {
        InitializeComponent();
        Header.Subtitle = "Snow, rain, leaves or blossom over your screen. It piles up on windows, widgets and the taskbar's edge, plays with the cursor, and sleeps in fullscreen apps.";
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.High, Fill);
        if (App.Current?.Effects is { } fx)
        {
            void Changed(object? s, EventArgs e) => DispatcherQueue.TryEnqueue(UpdateStatus);
            fx.StatusChanged += Changed;
            Unloaded += (_, _) => fx.StatusChanged -= Changed;
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page) Header.Bind(page);
    }

    private static SeasonSettings Read() =>
        App.Current?.Settings.GetModule<SeasonSettings>(SeasonSettings.ModuleId).Normalize() ?? new SeasonSettings();

    private void Save(Action<SeasonSettings> change, bool refill = false)
    {
        if (_loading || App.Current is null) return;
        var s = Read();
        change(s);
        App.Current.Settings.SetModule(SeasonSettings.ModuleId, s.Normalize());
        if (refill) DispatcherQueue.TryEnqueue(Fill);
    }

    private void UpdateStatus()
    {
        if (_status is null) return;
        var st = App.Current?.Effects?.Status ?? "Off";
        _status.Text = st == "Off" ? "Not showing." : $"Showing now: {st}.";
    }

    private void Fill()
    {
        _loading = true;
        Body.Children.Clear();
        var s = Read();
        var today = SeasonCalendar.Name(SeasonCalendar.ForDate(DateTime.Now, s.Hemisphere == "south"));

        Row("", "Seasonal effects", "", Toggle(s.Enabled, (x, v) => x.Enabled = v));
        _status = new TextBlock { Opacity = 0.7, FontSize = 12, Margin = new Thickness(20, 6, 0, 0) };
        Body.Children.Add(_status);
        UpdateStatus();

        Section("What falls");
        Row("", "Effect", "Automatic picks by season: snow in winter, blossom in spring, rain in summer, leaves in autumn.",
            Choice(s.Effect, [("auto", $"By season (now: {today})"), ("snow", "Snow"), ("rain", "Rain"), ("leaves", "Falling leaves"), ("blossom", "Blossom")],
                (x, v) => x.Effect = v, refill: true));
        if (s.Effect == "auto")
            Row("", "Hemisphere", "Which months are winter.",
                Choice(s.Hemisphere, [("north", "Northern"), ("south", "Southern")], (x, v) => x.Hemisphere = v, refill: true));

        Section("Look");
        Row("", "Amount", "", Slider(SliderFormat.WholePercent, 0, 1, 0.05, s.Intensity, (x, v) => x.Intensity = v));
        Row("", "Size", "", Slider(SliderFormat.Multiplier, 0.5, 2, 0.1, s.Size, (x, v) => x.Size = v));
        Row("", "Speed", "", Slider(SliderFormat.Multiplier, 0.3, 2.5, 0.1, s.Speed, (x, v) => x.Speed = v));
        Row("", "Wind", "Left to right; the middle is still air.", Slider(SliderFormat.Number, -1, 1, 0.05, s.Wind, (x, v) => x.Wind = v));
        Row("", "Gusts", "Now and then the wind picks up and drops again.", Toggle(s.Gusts, (x, v) => x.Gusts = v));
        Row("", "Opacity", "", Slider(SliderFormat.WholePercent, 0.2, 1, 0.05, s.Opacity, (x, v) => x.Opacity = v));
        (string, string)[] colors = [("", "The effect's own"), ("#FFFFFF", "White"), ("#CFE6FF", "Ice blue"), ("#C8CCD4", "Silver"),
            ("#FFD36E", "Gold"), ("#FF9EC0", "Pink"), ("#E0533A", "Red"), ("#7FCB6B", "Green"), ("#9C8CFF", "Violet")];
        var known = colors.Any(c => c.Item1.Equals(s.Color, StringComparison.OrdinalIgnoreCase));
        if (!known) colors = [.. colors, (s.Color, s.Color)];
        var hex = new TextBox { Text = known ? "" : s.Color, PlaceholderText = "#RRGGBB", Width = 110 };
        hex.LostFocus += (_, _) =>
        {
            var t = hex.Text.Trim();
            if (t.Length > 0 && !t.StartsWith('#')) t = "#" + t;
            if (t.Length == 0 || SeasonSettings.TryParseColor(t, out _)) Save(x => x.Color = t.ToUpperInvariant(), refill: true);
        };
        var colorRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        colorRow.Children.Add(Choice(s.Color.ToUpperInvariant(), colors, (x, v) => x.Color = v, refill: true, width: 180));
        colorRow.Children.Add(hex);
        Row("", "Color", "Leaves and blossom use shades of it.", colorRow);

        Row("", "Amount varies", "Rises and falls on its own over a few minutes, from a dusting to a flurry.", Toggle(s.Variable, (x, v) => x.Variable = v));

        Section("Where");
        Row("", "Layer", "Over all windows, clicks still go through, and it lands on window tops. On the desktop it stays behind your windows and lands on widgets.",
            Choice(s.Layer, [("over", "Over all windows"), ("desktop", "On the desktop")], (x, v) => x.Layer = v, refill: true));
        if (s.Layer == "over")
            Row("", "Land on windows", "Settles on the top edges of windows with room above them. Drag a window and its snow slides off; close it and the snow drops.",
                Toggle(s.LandOnWindows, (x, v) => x.LandOnWindows = v));
        Row("", "Land on widgets", "Settles on flat tops and slides off rounded corners. Frameless widgets let it fall through.",
            Toggle(s.CollideWidgets, (x, v) => x.CollideWidgets = v));
        Row("", "Land on the ground", "Piles up along the bottom of the screen.", Toggle(s.LandOnGround, (x, v) => x.LandOnGround = v));
        if (s.Layer == "over")
            Row("", "Behind the taskbar", "For a see-through taskbar: snow settles at the very bottom, under it.", Toggle(s.BehindTaskbar, (x, v) => x.BehindTaskbar = v));

        Section("Piling up");
        Row("", "Let it settle", "Snow piles into drifts that slump into slopes; leaves and petals make heaps. Off: everything melts where it lands.",
            Toggle(s.Settle, (x, v) => x.Settle = v));
        Row("", "Melt slowly", "Drifts thaw a little all the time, so they never cover the screen.", Toggle(s.Melt, (x, v) => x.Melt = v));
        Row("", "Play with the cursor", "Moving the cursor through a drift parts it and throws up powder; heaps of leaves and petals scatter.",
            Toggle(s.CursorPlay, (x, v) => x.CursorPlay = v));
        if (s.Effect is "blossom" or "auto")
            Row("", "Wilting petals", "Fallen petals brown at the edges before they go.", Toggle(s.WiltPetals, (x, v) => x.WiltPetals = v));
        var clear = new Button { Content = "Clear now" };
        clear.Click += (_, _) => App.Current?.Effects?.ClearDrifts();
        Row("", "Clear everything lying around", "Removes all drifts and heaps at once.", clear);

        Section("Display");
        Row("", "Frame rate", "Every screen refresh is the smoothest.",
            Choice(s.FrameRate, [("screen", $"Screen rate ({Services.RenderPacer.ScreenHz} Hz)"), ("60", "60 fps"), ("30", "30 fps")], (x, v) => x.FrameRate = v));
        Row("", "Save power on battery", "At most 60 frames a second when unplugged.", Toggle(s.SaveOnBattery, (x, v) => x.SaveOnBattery = v));
        Row("", "Show in screenshots", "Off: screenshots and screen sharing see your screen without it.", Toggle(s.ShowInScreenshots, (x, v) => x.ShowInScreenshots = v));

        Section("Pause");
        Row("", "In fullscreen apps", "Games and videos: fades out and stops drawing. Off: keeps falling over them too.", Toggle(s.PauseFullscreen, (x, v) => x.PauseFullscreen = v));
        Row("", "On battery saver", "", Toggle(s.PauseBatterySaver, (x, v) => x.PauseBatterySaver = v));
        Note("Also sleeps while the screen is locked.");
        _loading = false;
    }


    private void Note(string text) => Body.Children.Add(new TextBlock
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(20, 10, 0, 0), FontSize = 12,
    });

    private void Section(string text) =>
        Body.Children.Add(new TextBlock { Text = text, Style = (Style)Application.Current.Resources["DkSectionHeader"] });

    private void Row(string glyph, string header, string description, object action) =>
        Body.Children.Add(new SettingCard { Glyph = glyph, Header = header, Description = description, Action = action });

    private ToggleSwitch Toggle(bool value, Action<SeasonSettings, bool> set)
    {
        var t = new ToggleSwitch { IsOn = value, OnContent = "On", OffContent = "Off" };
        t.Toggled += (_, _) => Save(s => set(s, t.IsOn));
        return t;
    }

    private LabeledSlider Slider(SliderFormat format, double min, double max, double step, double value, Action<SeasonSettings, double> set)
    {
        var s = new LabeledSlider { Format = format, Minimum = min, Maximum = max, StepFrequency = step, Value = value };
        s.ValueChanged += (_, v) => Save(x => set(x, v));
        return s;
    }

    private ComboBox Choice(string value, (string Value, string Label)[] options, Action<SeasonSettings, string> set, bool refill = false, double width = 220)
    {
        var c = new ComboBox { MinWidth = width };
        foreach (var (v, label) in options) c.Items.Add(new ComboBoxItem { Content = label, Tag = v });
        var i = Array.FindIndex(options, o => o.Value.Equals(value, StringComparison.OrdinalIgnoreCase));
        c.SelectedIndex = i >= 0 ? i : 0;
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem { Tag: string v }) Save(s => set(s, v), refill); };
        return c;
    }
}
