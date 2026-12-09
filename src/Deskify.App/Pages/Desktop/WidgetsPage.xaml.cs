using Deskify.Core.Design;
using Deskify.Core.Desktop;
using Deskify.Core.Weather;
using Deskify.Design.Controls;
using Deskify.Desktop;
using Deskify.Modules;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Deskify.Pages.Desktop;

public sealed partial class WidgetsPage : Page
{
    private static readonly WidgetKind[] Kinds = Enum.GetValues<WidgetKind>();
    private WidgetHost Host => App.Current!.Widgets!;
    private bool _loading = true;

    public WidgetsPage()
    {
        InitializeComponent();
        Gallery.ItemsSource = Kinds.Select(BuildGalleryItem).ToList();
        BuildPlaced();
        UpdateEditButton();
        Host.EditModeChanged += OnEditModeChanged;
        Unloaded += (_, _) => Host.EditModeChanged -= OnEditModeChanged;
        _loading = false;
    }

    private void OnEditModeChanged(object? sender, EventArgs e) => UpdateEditButton();

    private void UpdateEditButton() => EditButton.Content = Host.EditMode ? "Done" : "Edit layout";

    private void EditButton_Click(object sender, RoutedEventArgs e) => Host.SetEditMode(!Host.EditMode);

    private async void RestoreButton_Click(object sender, RoutedEventArgs e)
    {
        var count = Host.Current.Widgets.Count;
        if (count > 0)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = "Restore widget defaults?",
                Content = $"This removes all {count} widget{(count == 1 ? "" : "s")} from your desktop, with their settings and notes.",
                PrimaryButtonText = "Remove all", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        }
        Host.SetEditMode(false);
        Host.Update(d =>
        {
            var fresh = new DesktopSettings();
            d.Widgets = fresh.Widgets;
            d.SnapGrid = fresh.SnapGrid;
            d.Locked = fresh.Locked;
        });
        BuildPlaced();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page) Header.Bind(page);
    }

    private UIElement BuildGalleryItem(WidgetKind kind)
    {
        var title = Deskify.Design.HeadingStyle.Create(WidgetBody.TitleOf(kind), 13, 160, Microsoft.UI.Text.FontWeights.SemiBold);
        var body = new Grid { ColumnSpacing = 14 };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        body.Children.Add(new FontIcon { Glyph = WidgetBody.GlyphOf(kind), FontSize = 22, VerticalAlignment = VerticalAlignment.Center });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 3, Children = { title, new TextBlock { Text = WidgetBody.DescriptionOf(kind), Style = (Style)Application.Current.Resources["DkCaption"] } } };
        Grid.SetColumn(text, 1);
        body.Children.Add(text);
        var b = new PanelButton { Content = body, Padding = new Thickness(20, 12, 16, 12), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, $"Add {WidgetBody.TitleOf(kind)}");
        b.Click += (_, _) =>
        {
            Host.Update(d => d.Widgets.Add(new WidgetInstance { Kind = kind }));
            BuildPlaced();
        };
        return b;
    }

    private void BuildPlaced()
    {
        var open = Placed.Children.OfType<FoldingCard>().Where(c => c.IsExpanded).Select(c => c.Tag as string).ToHashSet();
        Placed.Children.Clear();
        var widgets = Host.Current.Widgets;
        foreach (var w in widgets)
        {
            var card = BuildCard(w);
            card.Tag = w.Id;
            Placed.Children.Add(card);
            if (open.Contains(w.Id)) card.Loaded += (_, _) => card.SetExpanded(true, false);
        }
        EmptyText.Visibility = widgets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Change(string id, Action<WidgetInstance> change)
    {
        if (_loading) return;
        Host.Update(d => { if (d.Widgets.FirstOrDefault(x => x.Id == id) is { } w) change(w); });
    }

    private FoldingCard BuildCard(WidgetInstance w)
    {
        var id = w.Id;
        var same = Host.Current.Widgets.Where(x => x.Kind == w.Kind).ToList();
        var card = new FoldingCard
        {
            Glyph = WidgetBody.GlyphOf(w.Kind),
            Header = WidgetBody.TitleOf(w.Kind) + (same.Count > 1 ? $" {same.FindIndex(x => x.Id == id) + 1}" : ""),
            Description = WidgetBody.DescriptionOf(w.Kind),
            Margin = new Thickness(0, 0, 0, 4),
        };
        var visible = new ToggleSwitch { IsOn = w.Visible, OnContent = "Shown", OffContent = "Hidden" };
        visible.Toggled += (_, _) => Change(id, x => x.Visible = visible.IsOn);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(visible, $"Show {card.Header}");
        card.AddAction(visible);

        var menu = new MenuFlyout();
        var reset = new MenuFlyoutItem { Text = "Move back to default spot", Icon = new FontIcon { Glyph = "" } };
        reset.Click += (_, _) => Change(id, x => { x.X = null; x.Y = null; });
        var remove = new MenuFlyoutItem { Text = "Remove", Icon = new FontIcon { Glyph = "" } };
        remove.Click += (_, _) => { Host.Update(d => d.Widgets.RemoveAll(x => x.Id == id)); BuildPlaced(); };
        menu.Items.Add(reset);
        menu.Items.Add(remove);
        var more = new Button { Content = new FontIcon { Glyph = "", FontSize = 14 }, Width = 40, Height = 40, Padding = new Thickness(0), Flyout = menu };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(more, $"More for {card.Header}");
        card.AddAction(more);

        var size = new LabeledSlider { Format = SliderFormat.Multiplier, Minimum = 0.6, Maximum = 2, StepFrequency = 0.05, Value = w.Size };
        size.ValueChanged += (_, v) => Change(id, x => x.Size = DesktopSettings.ClampSize(v));
        card.Rows.Children.Add(new SettingCard { Header = "Size", Action = size });

        var top = new ToggleSwitch { IsOn = w.OnTop, OnContent = "On", OffContent = "Off" };
        top.Toggled += (_, _) => Change(id, x => x.OnTop = top.IsOn);
        card.Rows.Children.Add(new SettingCard { Header = "Keep on top", Description = "Stays visible above all windows instead of only on the desktop.", Action = top });

        AddLookRows(card, w);

        ToggleSwitch Toggle(bool on, Action<WidgetInstance, bool> set)
        {
            var t = new ToggleSwitch { IsOn = on, OnContent = "On", OffContent = "Off" };
            t.Toggled += (_, _) => Change(id, x => set(x, t.IsOn));
            return t;
        }

        var designs = WidgetDesigns.Of(w.Kind);
        if (designs.Length > 1)
        {
            var design = new ComboBox { MinWidth = 220 };
            foreach (var d in designs) design.Items.Add(d.Title);
            var chosen = Math.Clamp(w.Variant, 0, designs.Length - 1);
            design.SelectedIndex = chosen;
            var designCard = new SettingCard { Header = "Design", Description = designs[chosen].Description, Action = design };
            design.SelectionChanged += (_, _) =>
            {
                if (design.SelectedIndex < 0) return;
                designCard.Description = designs[design.SelectedIndex].Description;
                Change(id, x => x.Variant = design.SelectedIndex);
            };
            card.Rows.Children.Add(designCard);
        }

        switch (w.Kind)
        {
            case WidgetKind.Weather:
                AddWeatherRows(card, w);
                break;
            case WidgetKind.Clock:
                card.Rows.Children.Add(new SettingCard { Header = "24-hour time", Action = Toggle(w.Use24Hour, (x, v) => x.Use24Hour = v) });
                card.Rows.Children.Add(new SettingCard { Header = "Date", Action = Toggle(w.ShowDate, (x, v) => x.ShowDate = v) });
                card.Rows.Children.Add(new SettingCard { Header = "Seconds bar", Action = Toggle(w.ShowSeconds, (x, v) => x.ShowSeconds = v) });
                break;
            case WidgetKind.Calendar:
                card.Rows.Children.Add(new SettingCard { Header = "Week line", Description = "Week number and days left this year.", Action = Toggle(w.ShowFooter, (x, v) => x.ShowFooter = v) });
                break;
            case WidgetKind.AnalogClock:
                card.Rows.Children.Add(new SettingCard { Header = "Second hand", Action = Toggle(w.ShowSeconds, (x, v) => x.ShowSeconds = v) });
                break;
            case WidgetKind.Countdown:
            {
                var title = new TextBox { Text = w.CountdownTitle, MinWidth = 220 };
                title.LostFocus += (_, _) => Change(id, x => x.CountdownTitle = string.IsNullOrWhiteSpace(title.Text) ? "Countdown" : title.Text.Trim());
                card.Rows.Children.Add(new SettingCard { Header = "Title", Action = title });
                var date = new CalendarDatePicker { Date = w.CountdownTarget is { } t ? new DateTimeOffset(t) : null, PlaceholderText = "Next New Year" };
                date.DateChanged += (_, e) => Change(id, x => x.CountdownTarget = e.NewDate?.Date);
                var newYear = new Button { Content = "New Year" };
                newYear.Click += (_, _) => { date.Date = null; Change(id, x => { x.CountdownTarget = null; x.CountdownTitle = "New Year"; }); title.Text = "New Year"; };
                card.Rows.Children.Add(new SettingCard
                {
                    Header = "Count down to", Description = "Empty means the next New Year.",
                    Action = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { date, newYear } },
                });
                card.Rows.Children.Add(new SettingCard { Header = "Seconds tile", Action = Toggle(w.CountdownSeconds, (x, v) => x.CountdownSeconds = v) });
                break;
            }
            case WidgetKind.Pomodoro:
            {
                var focus = new LabeledSlider { Minimum = 5, Maximum = 90, StepFrequency = 5, Value = w.FocusMinutes };
                focus.ValueChanged += (_, v) => Change(id, x => x.FocusMinutes = (int)v);
                var rest = new LabeledSlider { Minimum = 1, Maximum = 30, StepFrequency = 1, Value = w.BreakMinutes };
                rest.ValueChanged += (_, v) => Change(id, x => x.BreakMinutes = (int)v);
                card.Rows.Children.Add(new SettingCard { Header = "Focus minutes", Action = focus });
                card.Rows.Children.Add(new SettingCard { Header = "Break minutes", Action = rest });
                break;
            }
            case WidgetKind.Note:
                card.Rows.Children.Add(new SettingCard { Header = "Text", Description = "Click the note on your desktop and type. It's saved as you go." });
                break;
            case WidgetKind.Music:
            {
                var design = new ComboBox { MinWidth = 220 };
                foreach (var st in Enum.GetValues<MusicStyle>()) design.Items.Add(new ComboBoxItem { Content = MusicBodies.TitleOf(st), Tag = st });
                design.SelectedIndex = (int)w.MusicStyle;
                var designCard = new SettingCard { Header = "Design", Description = MusicBodies.DescriptionOf(w.MusicStyle), Action = design };
                design.SelectionChanged += (_, _) =>
                {
                    if (design.SelectedItem is not ComboBoxItem { Tag: MusicStyle st }) return;
                    designCard.Description = MusicBodies.DescriptionOf(st);
                    Change(id, x => x.MusicStyle = st);
                };
                card.Rows.Children.Add(designCard);
                card.Rows.Children.Add(new SettingCard { Header = "Source", Description = "Whatever is playing in apps that show Windows' media controls (Spotify, browsers, most players). Click the record to play or pause." });
                card.Rows.Children.Add(new SettingCard { Header = "Title and artist", Description = "Under the turntable and the visualizer.", Action = Toggle(w.ShowTitle, (x, v) => x.ShowTitle = v) });
                break;
            }
            case WidgetKind.RingClock:
                card.Rows.Children.Add(new SettingCard { Header = "24-hour time", Action = Toggle(w.Use24Hour, (x, v) => x.Use24Hour = v) });
                break;
            case WidgetKind.Apps:
            {
                card.Rows.Children.Add(BuildAppPicker(w));
                var icons = new LabeledSlider { Format = SliderFormat.Pixels, Minimum = WidgetInstance.MinIconSize, Maximum = WidgetInstance.MaxIconSize, StepFrequency = 2, Value = w.IconSize };
                icons.ValueChanged += (_, v) => Change(id, x => x.IconSize = (int)Math.Round(v));
                card.Rows.Children.Add(new SettingCard { Header = "Icon size", Action = icons });
                break;
            }
        }
        return card;
    }

    private sealed record PlaceItem(WeatherPlace Place)
    {
        public override string ToString() => Place.Label;
    }

    private void AddWeatherRows(FoldingCard card, WidgetInstance w)
    {
        var id = w.Id;
        var search = new AutoSuggestBox { PlaceholderText = "Search for a city", MinWidth = 260, QueryIcon = new SymbolIcon(Symbol.Find), Text = w.PlaceName ?? "" };
        var here = new Button { Content = "My location" };
        ToolTipService.SetToolTip(here, "Use Windows location (only if location access is on for desktop apps).");
        string Showing(string? name) => name is null ? "Type a city and pick it from the list. Only the place is sent to Open-Meteo." : $"Showing the weather for {name}.";
        var placeCard = new SettingCard
        {
            Header = "Place", Description = Showing(w.PlaceName),
            Action = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { search, here } },
        };
        card.Rows.Children.Add(placeCard);

        void Use(WeatherPlace p, string? label = null)
        {
            search.Text = p.Name;
            placeCard.Description = Showing(label ?? p.Label);
            Change(id, x => { x.PlaceName = p.Name; x.Latitude = p.Latitude; x.Longitude = p.Longitude; });
        }

        var version = 0;
        async Task<IReadOnlyList<WeatherPlace>> Find(string text)
        {
            try { return await WeatherService.SearchAsync(text); }
            catch (Exception ex)
            {
                Deskify.Core.Logging.Log.Warn("Weather", $"Place search failed: {ex.Message}");
                placeCard.Description = "Couldn't search right now. Check the connection and try again.";
                return [];
            }
        }
        search.TextChanged += async (s, e) =>
        {
            if (e.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            var mine = ++version;
            var text = s.Text.Trim();
            if (text.Length < 2) { s.ItemsSource = null; return; }
            await Task.Delay(300);
            if (mine != version) return;
            var found = await Find(text);
            if (mine == version) s.ItemsSource = found.Select(p => new PlaceItem(p)).ToList();
        };
        search.SuggestionChosen += (s, e) => { if (e.SelectedItem is PlaceItem item) s.Text = item.Place.Name; };
        search.QuerySubmitted += async (s, e) =>
        {
            if (e.ChosenSuggestion is PlaceItem chosen) { Use(chosen.Place); return; }
            var found = await Find(e.QueryText);
            if (found.Count == 0) placeCard.Description = $"No place called “{e.QueryText.Trim()}” was found.";
            else Use(found[0]);
        };
        here.Click += async (_, _) =>
        {
            here.IsEnabled = false;
            placeCard.Description = "Asking Windows where this PC is…";
            var p = await WeatherService.LocateAsync();
            here.IsEnabled = true;
            if (p is null) placeCard.Description = "Windows location is off or unavailable. Search for a city instead.";
            else Use(p, "this PC's location");
        };

        var units = new ToggleSwitch { IsOn = w.Fahrenheit, OnContent = "°F, mph", OffContent = "°C, km/h" };
        units.Toggled += (_, _) => Change(id, x => x.Fahrenheit = units.IsOn);
        card.Rows.Children.Add(new SettingCard { Header = "Units", Action = units });
        var h24 = new ToggleSwitch { IsOn = w.Use24Hour, OnContent = "On", OffContent = "Off" };
        h24.Toggled += (_, _) => Change(id, x => x.Use24Hour = h24.IsOn);
        card.Rows.Children.Add(new SettingCard { Header = "24-hour time", Description = "For the hours in the Hours design.", Action = h24 });
        card.Rows.Children.Add(new SettingCard { Header = "Source", Description = "Open-Meteo (open-meteo.com), free and without an account. Updated every 20 minutes." });
    }

    private static readonly string[] Fonts = ["Bahnschrift", "Segoe UI Variable Display", "Segoe UI", "Cascadia Mono", "Consolas", "Georgia", "Trebuchet MS"];

    private void AddLookRows(FoldingCard card, WidgetInstance w)
    {
        var id = w.Id;
        var refreshing = false;
        var look = new ComboBox { MinWidth = 220 };
        look.Items.Add(new ComboBoxItem { Content = "Global widget style", Tag = "" });
        look.Items.Add(new ComboBoxItem { Content = "Own style", Tag = "own" });
        foreach (var p in Enum.GetValues<SurfacePreset>()) look.Items.Add(new ComboBoxItem { Content = $"Own · start from {p}", Tag = p.ToString() });
        look.SelectedIndex = w.Style is null ? 0 : 1;
        card.Rows.Children.Add(new SettingCard { Header = "Look", Description = "Follow Settings › Widget style, or give this widget its own.", Action = look });

        SurfaceStyle Current() => Host.Current.Widgets.FirstOrDefault(x => x.Id == id)?.Style ?? App.Current!.Settings.Current.Appearance.WidgetStyle.Clone();
        void Edit(Action<SurfaceStyle> change)
        {
            if (refreshing) return;
            Change(id, x =>
            {
                var st = (x.Style ?? App.Current!.Settings.Current.Appearance.WidgetStyle).Clone();
                change(st);
                x.Style = st.Normalize();
            });
        }

        var bg = new ColorPickerButton();
        bg.ValueChanged += (_, v) => Edit(st => st.Background = v);
        var opacity = new LabeledSlider { Format = SliderFormat.WholePercent, Minimum = 0, Maximum = 1, StepFrequency = 0.01 };
        opacity.ValueChanged += (_, v) => Edit(st => st.BackgroundOpacity = Math.Round(v, 2));
        var blur = new ToggleSwitch { OnContent = "On", OffContent = "Off" };
        blur.Toggled += (_, _) => Edit(st => st.Material = blur.IsOn ? SurfaceMaterial.Blurred : SurfaceMaterial.Tinted);
        var edge = new LabeledSlider { Format = SliderFormat.WholePercent, Minimum = 0, Maximum = 1, StepFrequency = 0.01 };
        edge.ValueChanged += (_, v) => Edit(st => { st.BorderOpacity = Math.Round(v, 2); st.BorderWidth = v > 0 ? Math.Max(1, st.BorderWidth) : 0; });
        var radius = new LabeledSlider { Format = SliderFormat.Pixels, Minimum = 0, Maximum = 40, StepFrequency = 1 };
        radius.ValueChanged += (_, v) => Edit(st => st.CornerRadius = Math.Round(v));
        var text = new ColorPickerButton();
        text.ValueChanged += (_, v) => Edit(st => st.Foreground = v);
        var accent = new ColorPickerButton();
        accent.ValueChanged += (_, v) => Edit(st => { st.Highlight = v; st.UseAccent = false; });
        var font = new ComboBox { MinWidth = 220, ItemsSource = Fonts };
        font.SelectionChanged += (_, _) => { if (font.SelectedItem is string f) Edit(st => st.FontFamily = f == Fonts[0] ? null : f); };

        var rows = new[]
        {
            new SettingCard { Header = "Background", Action = bg },
            new SettingCard { Header = "Background opacity", Description = "Lower is more see-through.", Action = opacity },
            new SettingCard { Header = "Blur behind", Description = "Frosted glass: blurs the wallpaper under the widget.", Action = blur },
            new SettingCard { Header = "Edge", Description = "Brightness of the thin lit edge.", Action = edge },
            new SettingCard { Header = "Corners", Action = radius },
            new SettingCard { Header = "Text color", Action = text },
            new SettingCard { Header = "Accent color", Description = "Rings, bars and highlights.", Action = accent },
            new SettingCard { Header = "Font", Action = font },
        };
        foreach (var r in rows) card.Rows.Children.Add(r);

        void Refresh()
        {
            refreshing = true;
            var own = Host.Current.Widgets.FirstOrDefault(x => x.Id == id)?.Style is not null;
            foreach (var r in rows) r.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
            var st = Current();
            bg.Value = st.Background;
            opacity.Value = st.BackgroundOpacity;
            blur.IsOn = st.Material == SurfaceMaterial.Blurred;
            edge.Value = st.BorderWidth > 0 ? st.BorderOpacity : 0;
            radius.Value = st.CornerRadius;
            text.Value = st.Foreground;
            accent.Value = st.Highlight;
            font.SelectedItem = Fonts.Contains(st.FontFamily ?? Fonts[0]) ? st.FontFamily ?? Fonts[0] : null;
            refreshing = false;
        }

        look.SelectionChanged += (_, _) =>
        {
            if (refreshing || look.SelectedItem is not ComboBoxItem item) return;
            var tag = (string)item.Tag;
            Change(id, x => x.Style = tag switch
            {
                "" => null,
                "own" => x.Style ?? App.Current!.Settings.Current.Appearance.WidgetStyle.Clone(),
                _ => SurfaceStyle.FromPreset(Enum.Parse<SurfacePreset>(tag), keep: x.Style ?? App.Current!.Settings.Current.Appearance.WidgetStyle),
            });
            refreshing = true;
            look.SelectedIndex = tag == "" ? 0 : 1;
            refreshing = false;
            Refresh();
        };
        Refresh();
    }

    private SettingCard BuildAppPicker(WidgetInstance w)
    {
        var id = w.Id;
        var list = new StackPanel { Spacing = 4 };
        foreach (var path in w.Apps)
        {
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = System.IO.Path.GetFileNameWithoutExtension(path), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var remove = new Button { Content = new FontIcon { Glyph = "", FontSize = 11 }, Width = 32, Height = 32, Padding = new Thickness(0) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(remove, "Remove " + System.IO.Path.GetFileNameWithoutExtension(path));
            remove.Click += (_, _) => { Change(id, x => x.Apps.Remove(path)); BuildPlaced(); };
            Grid.SetColumn(remove, 1);
            row.Children.Add(remove);
            list.Children.Add(row);
        }
        var box = new AutoSuggestBox { PlaceholderText = "Add an app…", MinWidth = 240, IsEnabled = w.Apps.Count < WidgetInstance.MaxApps };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, "Add an app");
        box.TextChanged += (_, e) =>
        {
            if (e.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            var index = App.Current?.Launcher?.Index;
            box.ItemsSource = index is null || string.IsNullOrWhiteSpace(box.Text) ? null
                : index.Search(box.Text, 8).Where(i => i.Kind != Deskify.Core.Launcher.LaunchKind.Folder).Select(i => new AppChoice(i.Name, i.Path)).ToList();
        };
        box.SuggestionChosen += (_, e) => box.Text = ((AppChoice)e.SelectedItem).Name;
        box.QuerySubmitted += (_, e) =>
        {
            if ((e.ChosenSuggestion ?? (box.ItemsSource as List<AppChoice>)?.FirstOrDefault()) is not AppChoice choice) return;
            Change(id, x => { if (!x.Apps.Contains(choice.Path) && x.Apps.Count < WidgetInstance.MaxApps) x.Apps.Add(choice.Path); });
            BuildPlaced();
        };
        list.Children.Add(box);
        return new SettingCard { Header = "Apps", Description = $"Up to {WidgetInstance.MaxApps}. Click one on the desktop to start it.", Action = list };
    }

    private sealed record AppChoice(string Name, string Path)
    {
        public override string ToString() => Name;
    }

}
