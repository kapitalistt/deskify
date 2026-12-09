using System.Text.Json.Nodes;
using Deskify.Core.Design;
using Deskify.Core.Input;
using Deskify.Core.Nimbus;
using Deskify.Design.Controls;
using Deskify.Modules;
using Deskify.Nimbus;
using Deskify.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Ellipse = Microsoft.UI.Xaml.Shapes.Ellipse;
using Windows.Storage.Pickers;

namespace Deskify.Pages.Nimbus;

public partial class NimbusPageBase : Page
{
    private protected NimbusRows Rows = null!;
    private protected static NimbusHost? Host => App.Current?.Nimbus;

    private protected void Setup(StackPanel body, PageHeader header, string subtitle)
    {
        header.Subtitle = subtitle;
        Rows = new NimbusRows(body);
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.High, Fill);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page && FindName("Header") is PageHeader h) h.Bind(page);
    }

    private protected void SaveRefill(Action<NimbusSettings> change)
    {
        Rows.Save(change);
        DispatcherQueue.TryEnqueue(Fill);
    }

    private protected virtual void Build(NimbusSettings s) { }

    private protected void Fill()
    {
        Rows.Loading = true;
        Rows.Body.Children.Clear();
        Build(NimbusRows.Read());
        Rows.Loading = false;
    }

    private protected TabStrip Tabs(int selected, Action<int> changed, params (string Text, string Glyph)[] tabs)
    {
        var strip = new TabStrip();
        foreach (var (text, glyph) in tabs) strip.Add(text, glyph);
        strip.SelectedIndex = selected;
        strip.SelectionChanged += (_, i) => { changed(i); Fill(); };
        Rows.Body.Children.Add(strip);
        return strip;
    }

    private protected static TabStrip Segmented<T>(T value, (T Value, string Label)[] options, Action<T> picked)
    {
        var strip = new TabStrip { Margin = new Thickness(0) };
        foreach (var (_, label) in options) strip.Add(label);
        strip.SelectedIndex = Math.Max(0, Array.FindIndex(options, o => Equals(o.Value, value)));
        strip.SelectionChanged += (_, i) => picked(options[i].Value);
        return strip;
    }

    private protected static Button Btn(string text, Action click, string? glyph = null, bool accent = false, bool enabled = true)
    {
        object content = glyph is null ? text : new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { new FontIcon { Glyph = glyph, FontSize = 14 }, new TextBlock { Text = text } },
        };
        var b = new Button { Content = content, IsEnabled = enabled };
        if (accent) b.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        b.Click += (_, _) => click();
        return b;
    }

    private protected static StackPanel HStack(params UIElement[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var i in items) p.Children.Add(i);
        return p;
    }

    private protected static SolidColorBrush Brush(Argb c) => new(Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B));

    private protected static Border Swatch(NimbusPalette p, double w = 120, double h = 46) => new()
    {
        Width = w, Height = h, CornerRadius = new CornerRadius(10), Background = Brush(p.Bg),
        BorderBrush = Brush(p.Fg with { A = 40 }), BorderThickness = new Thickness(1),
        Child = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
            Children =
            {
                new TextBlock { Text = "12:45", Foreground = Brush(p.Fg), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = "42%", Foreground = Brush(p.Muted), VerticalAlignment = VerticalAlignment.Center },
                new Ellipse { Width = 10, Height = 10, Fill = Brush(p.Accent), VerticalAlignment = VerticalAlignment.Center },
            },
        },
    };

    private protected static void InitPicker(object picker) =>
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.Current!.Window!));
}


public sealed partial class NimbusPanelsPage : NimbusPageBase
{
    private static int _panel;
    private static readonly HashSet<string> Open = [];

    public NimbusPanelsPage()
    {
        InitializeComponent();
        Setup(Body, Header, "As many panels as you like, each with its own style, place and modules. Pick a panel in the tabs.");
    }

    internal static readonly (string Key, string Label, string Desc, string Glyph)[] Styles =
    [
        (NimbusNames.Segments, "Chips", "Separate capsules, one per module.", ""),
        (NimbusNames.Bar, "Bar", "Everything in one strip with dividers.", ""),
        (NimbusNames.Island, "Island", "A capsule that opens into tiles on hover.", ""),
        (NimbusNames.Overlay, "Game overlay", "Compact text for games.", ""),
    ];

    private static readonly (string Key, string Arrow, string Label)[] Anchors =
    [
        ("top-left", "", "Top left"), ("top-center", "", "Top centre"), ("top-right", "", "Top right"),
        ("middle-left", "", "Middle left"), ("middle-center", "", "Centre"), ("middle-right", "", "Middle right"),
        ("bottom-left", "", "Bottom left"), ("bottom-center", "", "Bottom centre"), ("bottom-right", "", "Bottom right"),
    ];

    private void SavePanel(string id, Action<NimbusPanel> change, bool refill = false)
    {
        void Do(NimbusSettings x) { if (x.Current.Panels.FirstOrDefault(p => p.Id == id) is { } p) change(p); }
        if (refill) SaveRefill(Do); else Rows.Save(Do);
    }

    private protected override void Build(NimbusSettings s)
    {
        var layout = s.Current;
        var panels = layout.Panels;
        _panel = Math.Clamp(_panel, 0, Math.Max(0, panels.Count - 1));

        var strip = new TabStrip();
        foreach (var p in panels)
            strip.Add($"{p.Name}  ·  {Styles.FirstOrDefault(x => x.Key == p.Style).Label}", Styles.FirstOrDefault(x => x.Key == p.Style).Glyph,
                p.Enabled ? null : "Off", dimmed: !p.Enabled);
        strip.SelectedIndex = _panel;
        strip.SelectionChanged += (_, i) => { _panel = i; Fill(); };
        var add = new DropDownButton { Content = HStack(new FontIcon { Glyph = "", FontSize = 12 }, new TextBlock { Text = "Panel" }), MinHeight = 38, CornerRadius = new CornerRadius(19) };
        var addMenu = new MenuFlyout();
        foreach (var (style, label, desc, _) in Styles)
        {
            var item = new MenuFlyoutItem { Text = label };
            ToolTipService.SetToolTip(item, desc);
            var st = style;
            item.Click += (_, _) =>
            {
                _panel = panels.Count;
                SaveRefill(x => x.Current.Panels.Add(new NimbusPanel
                {
                    Id = NimbusDefaults.NewId(), Name = $"Panel {x.Current.Panels.Count + 1}", Style = st, Anchor = "top-left", X = 12, Y = 8,
                    Widgets = [new NimbusModule("clock")],
                }));
            };
            addMenu.Items.Add(item);
        }
        add.Flyout = addMenu;
        strip.AddTrailing(add);
        Rows.Body.Children.Add(strip);

        Rows.Row("", "Show panels", $"All panels of “{layout.Name}”. {layout.General.HotkeyToggle} hides and shows them; layouts are switched under Configs.",
            Rows.Toggle(s.Enabled, (x, v) => x.Enabled = v));
        Rows.Row("", "Move panels with the mouse", $"Drag panels; they snap to edges and the centre. {layout.General.HotkeyEdit} also turns this on and off.",
            Btn("Move panels", () => Host?.ToggleEdit(), ""));

        if (panels.Count == 0)
        {
            NimbusRows.Note(Rows.Body, "No panels in this layout yet. Add one with “+ Panel” above.");
            return;
        }
        var pc = panels[_panel];
        var id = pc.Id;
        Basics(pc, id);
        Position(pc, id);
        if (pc.Style == NimbusNames.Island) Island(pc, id);
        ModuleChips(pc, id);
        ModuleList(pc, id);
    }

    private void Basics(NimbusPanel pc, string id)
    {
        Rows.Section("Basics");
        var name = new TextBox { Text = pc.Name, Width = 220 };
        name.LostFocus += (_, _) => { if (name.Text.Trim() is { Length: > 0 } n && n != pc.Name) SavePanel(id, x => x.Name = n, refill: true); };
        Rows.Row("", "Name", "", name);
        var on = new ToggleSwitch { IsOn = pc.Enabled, OnContent = "On", OffContent = "Off" };
        on.Toggled += (_, _) => SavePanel(id, x => x.Enabled = on.IsOn, refill: true);
        Rows.Row("", "Panel on", "", on);
        var style = Styles.First(x => x.Key == pc.Style);
        Rows.Row(style.Glyph, "Style", style.Desc,
            Segmented(pc.Style, Styles.Select(x => (x.Key, x.Label)).ToArray(), v => SavePanel(id, x => x.Style = v, refill: true)));
        Rows.Row("", "This panel", "Copy it (placed a little lower) or delete it.", HStack(
            Btn("Copy", () =>
            {
                _panel = int.MaxValue;
                SaveRefill(x =>
                {
                    var src = x.Current.Panels.FirstOrDefault(p => p.Id == id);
                    if (src is null) return;
                    var copy = x.Current.Clone().Panels.First(p => p.Id == id);
                    copy.Id = NimbusDefaults.NewId();
                    copy.Name = src.Name + " copy";
                    copy.Y += 50;
                    x.Current.Panels.Add(copy);
                });
            }, ""),
            Btn("Delete", async () =>
            {
                if (!await Dialogs.ConfirmAsync(XamlRoot, $"Delete “{pc.Name}”?", "The panel and its modules are removed from this layout.", "Delete")) return;
                SaveRefill(x => x.Current.Panels.RemoveAll(p => p.Id == id));
            }, "")));
    }

    private void Position(NimbusPanel pc, string id)
    {
        Rows.Section("Position and look");
        Rows.Row("", "Placement", "A docked strip reserves room, so maximized windows don't cover it (like the taskbar).",
            Pick(pc.Placement, [("floating", "Over windows"), ("top", "Docked strip at the top"), ("bottom", "Docked strip at the bottom")],
                v => SavePanel(id, x =>
                {
                    x.Placement = v;
                    if (v != "floating") x.Anchor = v + "-" + x.Anchor.Split('-')[1];
                }, refill: true)));
        Rows.Row("", "Surface", "", Pick(pc.Surface,
            [("classic", "Classic"), ("pill", "Pill"), ("square", "Square corners"), ("outline", "Accent outline"), ("gradient", "Gradient"), ("underline", "Underline")],
            v => SavePanel(id, x => x.Surface = v)));

        var floating = pc.Placement == "floating";
        var grid = new Grid { ColumnSpacing = 4, RowSpacing = 4 };
        for (int i = 0; i < 3; i++) { grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); }
        for (int i = 0; i < Anchors.Length; i++)
        {
            var (key, arrow, label) = Anchors[i];
            var visible = floating || key.StartsWith(pc.Placement + "-");
            var on = floating ? pc.Anchor == key : key.Split('-')[1] == pc.Anchor.Split('-')[1];
            var b = new ToggleButton
            {
                IsChecked = on, Width = 40, Height = 30, Padding = new Thickness(0),
                Content = new FontIcon { Glyph = arrow, FontSize = 12, RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5), RenderTransform = new RotateTransform { Angle = ArrowTurn(key) } },
                Visibility = visible ? Visibility.Visible : Visibility.Collapsed,
            };
            ToolTipService.SetToolTip(b, label);
            var k = key;
            b.Click += (_, _) => SavePanel(id, x => { x.Anchor = k; x.X = 0; x.Y = k.StartsWith("middle") ? 0 : k.StartsWith("top") ? 8 : -8; }, refill: true);
            Grid.SetRow(b, i / 3);
            Grid.SetColumn(b, i % 3);
            grid.Children.Add(b);
        }
        Rows.Row("", "Anchor", "The corner or edge the panel sticks to.", grid);
        if (floating)
        {
            NumberBox Offset(double v, Action<NimbusPanel, int> set)
            {
                var n = new NumberBox { Value = v, Minimum = -4000, Maximum = 4000, SmallChange = 1, LargeChange = 10, Width = 120, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline };
                n.ValueChanged += (_, e) => { if (!double.IsNaN(e.NewValue)) SavePanel(id, x => set(x, (int)e.NewValue)); };
                return n;
            }
            Rows.Row("", "Offset (X, Y)", "Pixels from the anchor. Dragging the panel sets these too.",
                HStack(Offset(pc.X, (x, v) => x.X = v), Offset(pc.Y, (x, v) => x.Y = v)));
        }
        Rows.Row("", "Screen", "", Pick(pc.Monitor.ToString(), Screens(), v => SavePanel(id, x => x.Monitor = int.Parse(v))));
        var scale = new LabeledSlider { Format = SliderFormat.Percent, Minimum = 0.6, Maximum = 2, StepFrequency = 0.05, Value = pc.Scale };
        scale.ValueChanged += (_, v) => SavePanel(id, x => x.Scale = v);
        Rows.Row("", "Size", "", scale);
        if (pc.Style == NimbusNames.Segments)
        {
            var gap = new LabeledSlider { Format = SliderFormat.Pixels, Minimum = 0, Maximum = 40, StepFrequency = 1, Value = pc.Gap };
            gap.ValueChanged += (_, v) => SavePanel(id, x => x.Gap = v);
            Rows.Row("", "Gap between chips", "", gap);
        }
        if (pc.Style == NimbusNames.Overlay)
            Rows.Row("", "Overlay background", "", Pick(pc.OverlayBg, [("none", "None (text shadow)"), ("faint", "Faint"), ("solid", "Solid")], v => SavePanel(id, x => x.OverlayBg = v)));
        Rows.Row("", "Clicks pass through", pc.Style == NimbusNames.Island ? "The island then can't open on hover." : "The panel never gets in the mouse's way; handy for game overlays.",
            Flag(pc.ClickThrough, v => SavePanel(id, x => x.ClickThrough = v)));
        Rows.Row("", "Hide in fullscreen apps", "Games and videos in borderless fullscreen.", Flag(pc.HideFullscreen, v => SavePanel(id, x => x.HideFullscreen = v)));
    }

    private static double ArrowTurn(string anchor) => anchor switch
    {
        "top-right" => 90, "bottom-left" => 90, _ => 0,
    };

    private void Island(NimbusPanel pc, string id)
    {
        var types = pc.Widgets.Select(w => w.Type).Distinct().Select(t => (t, ModuleCatalog.Title(t))).Prepend(("", "Nothing")).ToArray();
        Rows.Section("Island");
        Rows.Row("", "Show the island", "", Pick(pc.IslandVisibility, [("always", "Always"), ("playing", "Only while music plays")], v => SavePanel(id, x => x.IslandVisibility = v)));

        Rows.Section("Outside · closed island");
        Rows.Row("", "Shows", "", Pick(pc.IslandFace, [("auto", "Modules; the cover while music plays"), ("modules", "Always the chosen modules")], v => SavePanel(id, x => x.IslandFace = v)));
        Rows.Row("", "First module", "", Pick(pc.IslandLeft, types, v => SavePanel(id, x => x.IslandLeft = v)));
        Rows.Row("", "Second module", "", Pick(pc.IslandRight, types, v => SavePanel(id, x => x.IslandRight = v)));
        Rows.Row("", "Extra icon", "", Pick(pc.IslandBadge, ModuleCatalog.PanelIconNames().Prepend(("", "No icon")).ToArray(), v => SavePanel(id, x => x.IslandBadge = v)));
        var caption = new TextBox { Text = pc.IslandCaption, PlaceholderText = "None", Width = 220 };
        caption.LostFocus += (_, _) => SavePanel(id, x => x.IslandCaption = caption.Text.Trim());
        Rows.Row("", "Text next to the modules", "", caption);
        Rows.Row("", "Grow briefly on track or volume change", "", Flag(pc.IslandActivity, v => SavePanel(id, x => x.IslandActivity = v)));

        Rows.Section("Inside · open island");
        for (int i = 0; i < pc.Widgets.Count; i++)
        {
            var w = pc.Widgets[i];
            var index = i;
            Rows.Row(ModuleCatalog.Glyph(w.Type), w.Text("text") is { Length: > 0 } t ? t : ModuleCatalog.Title(w.Type), "Has a tile in the open island.",
                Flag(w.Bool("island_tile", true), v => SavePanel(id, x => { if (index < x.Widgets.Count) x.Widgets[index].Options["island_tile"] = v; })));
        }
        Rows.Row("", "Always keep the island open", "", Flag(pc.IslandPinned, v => SavePanel(id, x => x.IslandPinned = v, refill: true)));
        var playback = Flag(pc.ExpandOnPlayback, v => SavePanel(id, x => x.ExpandOnPlayback = v));
        playback.IsEnabled = !pc.IslandPinned;
        Rows.Row("", "Keep open while music plays", "Needs the Music module.", playback);
        var hover = Flag(pc.ExpandOnHover, v => SavePanel(id, x => x.ExpandOnHover = v));
        hover.IsEnabled = !pc.IslandPinned;
        Rows.Row("", "Open on hover", "", hover);
    }

    private void ModuleChips(NimbusPanel pc, string id)
    {
        Rows.Section("Modules · click to turn on or off");
        var present = pc.Widgets.Select(w => w.Type).ToHashSet();
        var card = new Border { Style = (Style)Application.Current.Resources["DkCard"], Padding = new Thickness(20, 14, 20, 16) };
        var stack = new StackPanel { Spacing = 8 };
        foreach (var (group, types) in NimbusNames.ModuleGroups)
        {
            stack.Children.Add(new TextBlock { Text = group, Opacity = 0.7, FontSize = 12, Margin = new Thickness(2, 4, 0, 0) });
            var row = new WrapRow { Spacing = 8, LineSpacing = 8 };
            foreach (var t in types)
            {
                var type = t;
                var chip = new ToggleButton
                {
                    IsChecked = present.Contains(t), CornerRadius = new CornerRadius(17), Padding = new Thickness(14, 6, 14, 6),
                    Content = HStack(new FontIcon { Glyph = ModuleCatalog.Glyph(t), FontSize = 13 }, new TextBlock { Text = ModuleCatalog.Title(t) }),
                };
                ToolTipService.SetToolTip(chip, ModuleCatalog.Describe(t));
                chip.Click += (_, _) =>
                {
                    var on = chip.IsChecked == true;
                    if (on) Open.Add($"{id}/{pc.Widgets.Count}");
                    SavePanel(id, x =>
                    {
                        if (on) x.Widgets.Add(new NimbusModule(type));
                        else x.Widgets.RemoveAll(w => w.Type == type);
                    }, refill: true);
                };
                row.Children.Add(chip);
            }
            stack.Children.Add(row);
        }
        card.Child = stack;
        Rows.Body.Children.Add(card);
    }

    private void ModuleList(NimbusPanel pc, string id)
    {
        Rows.Section("Order and module settings");
        if (pc.Widgets.Count == 0) { NimbusRows.Note(Rows.Body, "No modules yet: turn some on above."); return; }
        for (int i = 0; i < pc.Widgets.Count; i++) Rows.Body.Children.Add(ModuleCard(pc, id, pc.Widgets[i], i));
    }

    private FoldingCard ModuleCard(NimbusPanel pc, string panelId, NimbusModule m, int index)
    {
        var count = pc.Widgets.Count;
        var key = $"{panelId}/{index}";
        var card = new FoldingCard
        {
            Glyph = ModuleCatalog.Glyph(m.Type),
            Header = ModuleCatalog.Title(m.Type) + (m.Text("text") is { Length: > 0 } t ? $" · {t}" : m.Text("caption") is { Length: > 0 } cap ? $" · {cap}" : ""),
            Description = ModuleCatalog.Describe(m.Type),
            Tag = key,
        };
        if (Open.Contains(key)) card.SetExpanded(true, false);
        card.Tapped += (_, _) => { if (card.IsExpanded) Open.Add(key); else Open.Remove(key); };

        void Mod(Action<NimbusModule> change, bool refill = false) =>
            SavePanel(panelId, p => { if (index < p.Widgets.Count) change(p.Widgets[index]); }, refill);

        Button Icon(string glyph, string tip, bool enabled, Action click)
        {
            var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 12 }, Width = 34, Height = 32, Padding = new Thickness(0), IsEnabled = enabled };
            ToolTipService.SetToolTip(b, tip);
            b.Click += (_, _) => click();
            return b;
        }
        void Swap(int a, int b)
        {
            if (Open.Remove(key)) Open.Add($"{panelId}/{b}");
            SavePanel(panelId, p => (p.Widgets[a], p.Widgets[b]) = (p.Widgets[b], p.Widgets[a]), true);
        }
        card.AddAction(Icon("", "Move earlier", index > 0, () => Swap(index, index - 1)));
        card.AddAction(Icon("", "Move later", index < count - 1, () => Swap(index, index + 1)));
        card.AddAction(Icon("", "One more like this", true, () => SavePanel(panelId, p =>
        {
            var copy = new NimbusModule(p.Widgets[index].Type, p.Widgets[index].Options.DeepClone().AsObject());
            p.Widgets.Insert(index + 1, copy);
        }, true)));
        card.AddAction(Icon("", "Remove", true, () => { Open.Remove(key); SavePanel(panelId, p => p.Widgets.RemoveAt(index), true); }));

        foreach (var o in ModuleCatalog.For(m.Type).Concat(ModuleCatalog.Common))
        {
            var k = o.Key;
            object action;
            switch (o.Kind)
            {
                case "bool":
                {
                    var fallback = o.Default?.GetValue<bool>() ?? false;
                    var t2 = new ToggleSwitch { IsOn = m.Bool(k, fallback), OnContent = "On", OffContent = "Off" };
                    t2.Toggled += (_, _) => Mod(x => x.Options[k] = t2.IsOn);
                    action = t2;
                    break;
                }
                case "int":
                {
                    var s = new LabeledSlider { Format = SliderFormat.Pixels, Minimum = 60, Maximum = 400, StepFrequency = 10, Value = m.Number(k, o.Default?.GetValue<int>() ?? 150) };
                    s.ValueChanged += (_, v) => Mod(x => x.Options[k] = (int)v);
                    action = s;
                    break;
                }
                case "choice":
                {
                    var numeric = o.Default is JsonValue d && d.TryGetValue<int>(out _);
                    var current = m.Options[k] is JsonValue jv
                        ? (jv.TryGetValue<bool>(out var bv) ? (bv ? "1" : "0") : jv.ToString())
                        : (k == "icon" && m.Type is "clock" or "date" or "lang" ? "none" : o.Default?.ToString() ?? "");
                    action = Pick(current, o.Choices!, v => Mod(x => x.Options[k] = numeric ? JsonValue.Create(int.Parse(v)) : JsonValue.Create(v)), 180);
                    break;
                }
                default:
                {
                    var tb = new TextBox { Text = m.Text(k, o.Default?.GetValue<string>() ?? ""), Width = 220 };
                    tb.LostFocus += (_, _) => Mod(x => x.Options[k] = tb.Text, refill: k is "caption" or "text");
                    action = tb;
                    break;
                }
            }
            card.Rows.Children.Add(new SettingCard { Header = o.Label, Action = action });
        }
        return card;
    }

    private static ComboBox Pick(string value, (string Value, string Label)[] options, Action<string> set, double width = 240)
    {
        var c = new ComboBox { MinWidth = width };
        foreach (var (v, l) in options) c.Items.Add(new ComboBoxItem { Content = l, Tag = v });
        var i = Array.FindIndex(options, o => o.Value == value);
        c.SelectedIndex = i >= 0 ? i : 0;
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem { Tag: string v }) set(v); };
        return c;
    }

    private static ToggleSwitch Flag(bool value, Action<bool> set)
    {
        var t = new ToggleSwitch { IsOn = value, OnContent = "On", OffContent = "Off" };
        t.Toggled += (_, _) => set(t.IsOn);
        return t;
    }

    private static (string, string)[] Screens()
    {
        var list = new List<(string, string)> { ("0", "Main screen") };
        var n = 0;
        foreach (var m in PanelWindow.Monitors())
        {
            n++;
            list.Add((n.ToString(), $"Screen {n} · {m.Bounds.R - m.Bounds.L}×{m.Bounds.B - m.Bounds.T}{(m.Primary ? " (main)" : "")}"));
        }
        return [.. list];
    }
}


public sealed partial class NimbusLookPage : NimbusPageBase
{
    private static int _tab;

    public NimbusLookPage()
    {
        InitializeComponent();
        Setup(Body, Header, "Colors, shape, font and motion of the active layout's panels.");
        Loaded += (_, _) => { if (Host is { } h) h.WallpaperRead += OnWallpaper; };
        Unloaded += (_, _) => { if (Host is { } h) h.WallpaperRead -= OnWallpaper; };
    }

    private void OnWallpaper() { if (_tab == 0) Fill(); }

    private static NimbusTheme T(NimbusSettings x) => x.Current.Theme;
    private static NimbusAnimations A(NimbusSettings x) => x.Current.Animations;

    private protected override void Build(NimbusSettings s)
    {
        Tabs(_tab, i => _tab = i, ("Colors", ""), ("Shape", ""), ("Font", ""), ("Motion", ""));
        switch (_tab)
        {
            case 0: Colors(s); break;
            case 1: Shape(s.Current.Theme); break;
            case 2: Font(s.Current.Theme); break;
            default: Motion(s.Current.Animations); break;
        }
    }

    private void Colors(NimbusSettings s)
    {
        var t = s.Current.Theme;
        Rows.Section($"Colors of “{s.Current.Name}”");
        Rows.Row("", "Colors", "Follow your wallpaper (and re-tint smoothly when it changes), use a palette, or pick your own.",
            Segmented(t.Mode, [(NimbusNames.ThemeWallpaper, "From the wallpaper"), ("preset", "Palette"), (NimbusNames.ThemeCustom, "My colors")], v => SaveRefill(x => T(x).Mode = v)));

        if (t.Mode == NimbusNames.ThemeWallpaper)
        {
            Rows.Section("Colors from the wallpaper");
            Rows.Row("", "Wallpaper source", Host?.WallSourceName ?? (s.Enabled ? "Reading the wallpaper…" : "Turn panels on to read the wallpaper."),
                Rows.Choice(t.WallSource, [("auto", "Automatic · Wallpaper Engine or Windows"), ("windows", "Windows wallpaper")], (x, v) => T(x).WallSource = v, 280));
            var found = new WrapRow { Spacing = 4, LineSpacing = 4 };
            if (Host?.WallColors is { Count: > 0 } colors)
                foreach (var (c, share) in colors)
                {
                    var r = new Border { Height = 30, Width = 30 + 260 * share, CornerRadius = new CornerRadius(6), Background = Brush(c) };
                    ToolTipService.SetToolTip(r, $"#{c.R:X2}{c.G:X2}{c.B:X2} · {share:P0}");
                    found.Children.Add(r);
                }
            else found.Children.Add(new TextBlock { Text = "Not read yet.", Opacity = 0.7 });
            Rows.Row("", "Colors found", "The wallpaper's main colors and how much of it each covers.", found);
            var result = NimbusPalettes.Resolve(t, Host?.WallColors?.ToList());
            Rows.Row("", "Resulting palette", "What the panels use.", Swatch(result, 200, 52));
            Rows.Row("", "Tone", "", Rows.Choice(t.WallTone, [("auto", "Automatic (contrast with the wallpaper)"), ("dark", "Dark"), ("light", "Light")], (x, v) => T(x).WallTone = v, 280));
            Rows.Row("", "Tint strength", "How much of the wallpaper's hue goes into the background.",
                Rows.Slider(SliderFormat.Percent, 0, 1, 0.05, t.WallStrength, (x, v) => T(x).WallStrength = v));
            Rows.Row("", "Wallpaper", "", HStack(
                Btn("Read again", () => Host?.ReloadWallpaper(), ""),
                Btn("Save as my colors", () => SaveAsCustom(result), "")));
        }
        else if (t.Mode == "preset")
        {
            Rows.Section("Palettes");
            var grid = new WrapRow { Spacing = 10, LineSpacing = 10, Margin = new Thickness(0, 0, 0, 8) };
            foreach (var p in NimbusPalettes.Presets)
            {
                var key = p.Key;
                var on = t.Preset == key;
                var b = new ToggleButton
                {
                    IsChecked = on, Padding = new Thickness(8), CornerRadius = new CornerRadius(14), Width = 232,
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 12,
                        Children = { Swatch(NimbusPalettes.Preset(key), 120, 44), new TextBlock { Text = p.Name, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Width = 80 } },
                    },
                };
                b.Click += (_, _) => SaveRefill(x => T(x).Preset = key);
                grid.Children.Add(b);
            }
            Rows.Body.Children.Add(grid);
        }
        else
        {
            Rows.Section("My colors");
            foreach (var (label, get, set) in new (string, Func<NimbusTheme, string>, Action<NimbusTheme, string>)[]
                     {
                         ("Background", x => x.Bg, (x, v) => x.Bg = v), ("Text", x => x.Fg, (x, v) => x.Fg = v),
                         ("Secondary text", x => x.Muted, (x, v) => x.Muted = v), ("Accent", x => x.Accent, (x, v) => x.Accent = v),
                     })
            {
                var pick = new ColorPickerButton { Value = get(t) };
                pick.ValueChanged += (_, v) => Rows.Save(x => set(T(x), v));
                Rows.Row("", label, "", pick);
            }
            Rows.Row("", "Preview", "", Swatch(NimbusPalettes.Resolve(t, null), 200, 52));
            Rows.Row("", "Start from the current colors", "Takes the palette the panels show right now.",
                Btn("Use current colors", () => SaveAsCustom(Host?.TargetPalette ?? NimbusPalettes.Resolve(t, Host?.WallColors?.ToList())), ""));
        }
    }

    private void SaveAsCustom(NimbusPalette p) => SaveRefill(x =>
    {
        var th = T(x);
        th.Mode = NimbusNames.ThemeCustom;
        (th.Bg, th.Fg, th.Muted, th.Accent) = (Hex(p.Bg), Hex(p.Fg), Hex(p.Muted), Hex(p.Accent));
    });

    private static string Hex(Argb c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private void Shape(NimbusTheme t)
    {
        Rows.Section("Shape and material");
        Rows.Row("", "Background opacity", "", Rows.Slider(SliderFormat.Percent, 0, 1, 0.01, t.Opacity, (x, v) => T(x).Opacity = v));
        Rows.Row("", "Corner radius", "", Rows.Slider(SliderFormat.Pixels, 0, 24, 1, t.Radius, (x, v) => T(x).Radius = v));
        Rows.Row("", "Thin border", "", Rows.Toggle(t.Border, (x, v) => T(x).Border = v));
        Rows.Row("", "Soft shadow", "", Rows.Toggle(t.Shadow, (x, v) => T(x).Shadow = v));
        Rows.Row("", "Accent glow on hover", "", Rows.Toggle(t.Glow, (x, v) => T(x).Glow = v));
        Rows.Row("", "Warn with color", "High load and heat turn amber, then red (levels under General › Data).", Rows.Toggle(t.ColoredValues, (x, v) => T(x).ColoredValues = v));
    }

    private void Font(NimbusTheme t)
    {
        Rows.Section("Font");
        var fonts = FontCatalog.ForPicker().Select(f => (f, f)).ToArray();
        if (fonts.All(f => f.Item1 != t.Font)) fonts = [(t.Font, t.Font), .. fonts];
        Rows.Row("", "Family", "", Rows.Choice(t.Font, fonts, (x, v) => T(x).Font = v, 260));
        Rows.Row("", "Size", "", Rows.Slider(SliderFormat.Pixels, 8, 32, 1, t.FontSize, (x, v) => T(x).FontSize = v));
        Rows.Row("", "Bold", "", Rows.Toggle(t.Bold, (x, v) => T(x).Bold = v));
    }

    private void Motion(NimbusAnimations a)
    {
        Rows.Section("General");
        Rows.Row("", "Animations", "Spring physics: lively but out of the way. Also off while Windows' own animations are off.", Rows.Toggle(a.Enabled, (x, v) => A(x).Enabled = v));
        Rows.Row("", "Feel", "", Rows.Choice(a.Physics, [("smooth", "Smooth"), ("spring", "Springy"), ("snappy", "Snappy"), ("bouncy", "Bouncy")], (x, v) => A(x).Physics = v));
        Rows.Row("", "Speed", "", Rows.Slider(SliderFormat.Multiplier, 0.3, 2.5, 0.05, a.Speed, (x, v) => A(x).Speed = v));
        Rows.Row("", "Frame rate", "Higher is smoother; never faster than the screen. Panels only draw while something moves.", Rows.Choice(a.Fps.ToString(), [("0", $"Screen rate ({RenderPacer.ScreenHz} Hz)"), ("30", "30 fps"), ("60", "60 fps"), ("120", "120 fps"), ("144", "144 fps"), ("165", "165 fps"), ("240", "240 fps")], (x, v) => A(x).Fps = int.Parse(v)));
        Rows.Section("Effects");
        Rows.Row("", "Panels appear", "", Rows.Choice(a.Intro, [("cascade", "One after another"), ("drop", "Slide in from the edge"), ("scale", "Grow from a point"), ("fade", "Fade in"), ("none", "No animation")], (x, v) => A(x).Intro = v));
        Rows.Row("", "On hover", "", Rows.Choice(a.Hover, [("lift", "Lift"), ("glow", "Glow"), ("none", "Nothing")], (x, v) => A(x).Hover = v));
        Rows.Row("", "Details on hover", "A chip widens to show more: clock speed for the processor, the date for the clock.", Rows.Toggle(a.HoverReveal, (x, v) => A(x).HoverReveal = v));
        Rows.Row("", "Numbers glide", "", Rows.Toggle(a.ValueTween, (x, v) => A(x).ValueTween = v));
        Rows.Row("", "Pulse when overheated or overloaded", "", Rows.Toggle(a.Alerts, (x, v) => A(x).Alerts = v));
        Rows.Row("", "Fade between colors", "When the wallpaper or palette changes.", Rows.Toggle(a.ThemeFade, (x, v) => A(x).ThemeFade = v));
        Rows.Row("", "Try it", "", Btn("Play the intro", () => Host?.PlayIntro(), "", accent: true));
    }
}


public sealed partial class NimbusConfigsPage : NimbusPageBase
{
    private static int _tab;
    private string? _result;

    public NimbusConfigsPage()
    {
        InitializeComponent();
        Setup(Body, Header, "A layout is a whole look: its panels, styles, places, colors and motion. Switch in one click or with a shortcut.");
    }

    private protected override void Build(NimbusSettings s)
    {
        Tabs(_tab, i => { _tab = i; _result = null; }, ("My layouts", ""), ("From the Nimbus app", ""));
        if (_result is not null) Rows.Row("", "Done", _result, null);
        if (_tab == 0) Mine(s); else FromNimbus();
    }

    private void Mine(NimbusSettings s)
    {
        var create = new DropDownButton { Content = HStack(new FontIcon { Glyph = "", FontSize = 12 }, new TextBlock { Text = "New" }) };
        var menu = new MenuFlyout();
        foreach (var d in NimbusDefaults.Layouts())
        {
            var item = new MenuFlyoutItem { Text = $"From the “{d.Name}” template" };
            var template = d;
            item.Click += async (_, _) => await New(template);
            menu.Items.Add(item);
        }
        var empty = new MenuFlyoutItem { Text = "Empty" };
        empty.Click += async (_, _) => await New(null);
        menu.Items.Add(empty);
        create.Flyout = menu;
        Rows.Row("", "Layouts", $"{s.Layouts.Count} layout(s). {s.Current.General.HotkeyNext} switches to the next one.", HStack(
            create,
            Btn("Import file…", async () => await ImportFile(), ""),
            Btn("Save as new", () => SaveRefill(NimbusHost.SaveAsNew), "")));

        Rows.Section("My layouts");
        foreach (var l in s.Layouts)
        {
            var name = l.Name;
            var layout = l;
            var active = name == s.Active;
            var actions = HStack(
                active ? new Border
                {
                    Style = (Style)Application.Current.Resources["DkBadge"],
                    Child = new TextBlock { Text = "Active", FontSize = 12 },
                    VerticalAlignment = VerticalAlignment.Center,
                } : Btn("Use", () => SaveRefill(x => x.Active = name), "", accent: true),
                Icon("", "Duplicate", () => SaveRefill(x =>
                {
                    var src = x.Layouts.First(y => y.Name == name);
                    var copy = src.Clone(NimbusHost.UniqueName(x, name + " copy"));
                    foreach (var p in copy.Panels) p.Id = NimbusDefaults.NewId();
                    x.Layouts.Add(copy);
                })),
                Icon("", "Rename", async () =>
                {
                    var n = (await Dialogs.AskNameAsync(XamlRoot, "Rename layout", name, "Rename"))?.Trim();
                    if (string.IsNullOrEmpty(n) || n == name) return;
                    SaveRefill(x =>
                    {
                        var unique = NimbusHost.UniqueName(x, n);
                        x.Layouts.First(y => y.Name == name).Name = unique;
                        if (x.Active == name) x.Active = unique;
                    });
                }),
                Icon("", "Export as a Nimbus file…", async () => await Export(layout)),
                Icon("", "Delete", async () =>
                {
                    if (!await Dialogs.ConfirmAsync(XamlRoot, $"Delete “{name}”?", "This layout and its panels are removed. Export it first to keep a copy.", "Delete")) return;
                    SaveRefill(x =>
                    {
                        x.Layouts.RemoveAll(y => y.Name == name);
                        x.EnsureLayouts();
                        if (x.Layouts.All(y => y.Name != x.Active)) x.Active = x.Layouts[0].Name;
                    });
                }, s.Layouts.Count > 1));
            var panels = string.Join(" · ", l.Panels.Select(p => $"{p.Name} ({NimbusPanelsPage.Styles.FirstOrDefault(x => x.Key == p.Style).Label})"));
            Rows.Row(active ? "" : "", name, panels.Length > 0 ? panels : "No panels", actions);
        }
        NimbusRows.Note(Rows.Body, "Exported files are ordinary Nimbus JSON configs: share them, keep them in the cloud, or open them in the Nimbus app.");
    }

    private static Button Icon(string glyph, string tip, Action click, bool enabled = true)
    {
        var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 13 }, Width = 36, Height = 32, Padding = new Thickness(0), IsEnabled = enabled };
        ToolTipService.SetToolTip(b, tip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    private async Task New(NimbusLayout? template)
    {
        var s = NimbusRows.Read();
        var n = (await Dialogs.AskNameAsync(XamlRoot, "New layout", NimbusHost.UniqueName(s, template?.Name ?? "New"), "Create"))?.Trim();
        if (string.IsNullOrEmpty(n)) return;
        SaveRefill(x =>
        {
            var name = NimbusHost.UniqueName(x, n);
            var layout = template?.Clone(name) ?? new NimbusLayout
            {
                Name = name,
                Panels = [new NimbusPanel { Id = NimbusDefaults.NewId(), Name = "Panel", Anchor = "top-center", Y = 8, Widgets = [new NimbusModule("clock")] }],
            };
            foreach (var p in layout.Panels) p.Id = NimbusDefaults.NewId();
            x.Layouts.Add(layout);
            x.Active = name;
        });
    }

    private async Task ImportFile()
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".json");
        InitPicker(picker);
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        try
        {
            var layout = NimbusImporter.ReadFile(file.Path);
            _result = $"Imported “{layout.Name}” and switched to it.";
            SaveRefill(x =>
            {
                layout.Name = NimbusHost.UniqueName(x, layout.Name);
                x.Layouts.Add(layout);
                x.Active = layout.Name;
            });
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await Dialogs.ShowErrorAsync(XamlRoot, $"That file couldn't be read as a Nimbus config.\n{ex.Message}");
        }
    }

    private async Task Export(NimbusLayout layout)
    {
        var picker = new FileSavePicker { SuggestedFileName = layout.Name, SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeChoices.Add("Nimbus config", [".json"]);
        InitPicker(picker);
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;
        try
        {
            await File.WriteAllTextAsync(file.Path, NimbusImporter.Export(layout));
            _result = $"Saved “{layout.Name}” to {file.Path}.";
            Fill();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.ShowErrorAsync(XamlRoot, $"The file couldn't be written.\n{ex.Message}");
        }
    }

    private void FromNimbus()
    {
        var folder = NimbusImporter.DefaultFolder;
        if (!NimbusImporter.Available())
        {
            Rows.Row("", "Nothing to import", $"No Nimbus configs in {folder}\\configs.", null);
            return;
        }
        var read = NimbusImporter.Read();
        Rows.Row("", "Nimbus configs", $"{read.Layouts.Count} found in {folder}\\configs" + (read.Active is { } a ? $" · active there: {a}" : ""),
            Btn("Import all", () =>
            {
                var again = NimbusImporter.Read();
                _result = $"Imported {again.Layouts.Count} layout(s){(again.Skipped.Count > 0 ? $"; skipped {string.Join(", ", again.Skipped)} (unreadable)" : "")}. Panels are on.";
                SaveRefill(x =>
                {
                    if (x.Layouts.All(l => NimbusDefaults.Layouts().Any(d => d.Name == l.Name))) x.Layouts.Clear();
                    NimbusImporter.Merge(x, again);
                    x.Enabled = true;
                });
            }, "", accent: true));

        Rows.Section("Found");
        var mine = NimbusRows.Read().Layouts.Select(l => l.Name).ToHashSet();
        foreach (var l in read.Layouts)
        {
            var layout = l;
            var panels = string.Join(" · ", l.Panels.Select(p => $"{p.Name} ({NimbusPanelsPage.Styles.FirstOrDefault(x => x.Key == p.Style).Label}, {p.Widgets.Count} modules)"));
            Rows.Row(l.Name == read.Active ? "" : "", l.Name, panels.Length > 0 ? panels : "No panels",
                Btn(mine.Contains(l.Name) ? "Import again" : "Import", () =>
                {
                    _result = $"Imported “{layout.Name}” and switched to it.";
                    SaveRefill(x =>
                    {
                        var i = x.Layouts.FindIndex(y => y.Name == layout.Name);
                        if (i >= 0) x.Layouts[i] = layout; else x.Layouts.Add(layout);
                        x.Active = layout.Name;
                        x.Enabled = true;
                    });
                }, ""));
        }
        NimbusRows.Note(Rows.Body, "Nimbus' own files are only read, never changed. Importing again replaces the layout with the same name. Quit the Nimbus app first, or both will draw panels and fight over Ctrl+Alt+N/E/C.");
    }
}


public sealed partial class NimbusGeneralPage : NimbusPageBase
{
    private static int _tab;

    public NimbusGeneralPage()
    {
        InitializeComponent();
        Setup(Body, Header, "Shortcuts, where the values come from, and what the sensors found. Set per layout.");
    }

    private static NimbusGeneral G(NimbusSettings x) => x.Current.General;

    private protected override void Build(NimbusSettings s)
    {
        Tabs(_tab, i => _tab = i, ("Shortcuts", ""), ("Data", ""), ("Sensors", ""));
        var g = s.Current.General;
        switch (_tab)
        {
            case 0: Shortcuts(g); break;
            case 1: Data(g); break;
            default: Sensors(s); break;
        }
    }

    private void Shortcuts(NimbusGeneral g)
    {
        Rows.Section("Shortcuts");
        var busy = Host?.HotkeysInUse ?? [];
        foreach (var (label, get, set) in new (string, Func<NimbusGeneral, string>, Action<NimbusGeneral, string>)[]
                 {
                     ("Hide or show all panels", x => x.HotkeyToggle, (x, v) => x.HotkeyToggle = v),
                     ("Move panels with the mouse", x => x.HotkeyEdit, (x, v) => x.HotkeyEdit = v),
                     ("Next layout", x => x.HotkeyNext, (x, v) => x.HotkeyNext = v),
                 })
        {
            var box = new HotkeyBox { Value = Hotkey.TryParse(get(g), out var hk) ? hk : null };
            box.HotkeyChanged += (_, v) => SaveRefill(x => set(G(x), v?.ToString() ?? ""));
            var text = get(g);
            Rows.Row("", label, busy.Contains(text) ? $"⚠ {text} is already taken by another app (the Nimbus app itself, if it runs)." : "", box);
        }
    }

    private void Data(NimbusGeneral g)
    {
        Rows.Section("Updates");
        Rows.Row("", "Refresh values every", "", Rows.Slider(SliderFormat.Milliseconds, 250, 5000, 250, g.UpdateMs, (x, v) => G(x).UpdateMs = (int)v));
        Rows.Row("", "Ping server", "Address or IP for the Ping module, e.g. 1.1.1.1.", Rows.Text(g.PingHost, "1.1.1.1", (x, v) => G(x).PingHost = v));

        var place = new AutoSuggestBox { PlaceholderText = "Search a city", Width = 280, Text = g.PlaceName ?? g.WeatherCity };
        CancellationTokenSource? cts = null;
        place.TextChanged += async (box, e) =>
        {
            if (e.Reason != AutoSuggestionBoxTextChangeReason.UserInput || box.Text.Trim().Length < 2) return;
            cts?.Cancel();
            cts = new CancellationTokenSource();
            var token = cts.Token;
            try
            {
                await Task.Delay(350, token);
                var found = await Deskify.Desktop.WeatherService.SearchAsync(box.Text.Trim());
                if (!token.IsCancellationRequested) box.ItemsSource = found.Select(f => new PlaceChoice(f)).ToList();
            }
            catch (TaskCanceledException) { }
            catch (HttpRequestException) { box.ItemsSource = null; }
        };
        place.SuggestionChosen += (_, e) =>
        {
            if (e.SelectedItem is not PlaceChoice c) return;
            Rows.Save(x => (G(x).PlaceName, G(x).Latitude, G(x).Longitude, G(x).WeatherCity) = (c.Place.Label, c.Place.Latitude, c.Place.Longitude, c.Place.Name));
        };
        Rows.Row("", "Weather place", "For the Weather module. Forecasts come from Open-Meteo (no account, no IP lookup).", place);

        Rows.Section("Warning colors");
        Rows.Row("", "Temperature: amber from", "°C", Rows.Slider(SliderFormat.Number, 40, 110, 1, g.TempWarn, (x, v) => G(x).TempWarn = v));
        Rows.Row("", "Temperature: red from", "°C", Rows.Slider(SliderFormat.Number, 40, 120, 1, g.TempCrit, (x, v) => G(x).TempCrit = v));
        Rows.Row("", "Load: amber from", "%", Rows.Slider(SliderFormat.Number, 10, 100, 1, g.LoadWarn, (x, v) => G(x).LoadWarn = v));
        Rows.Row("", "Load: red from", "%", Rows.Slider(SliderFormat.Number, 10, 100, 1, g.LoadCrit, (x, v) => G(x).LoadCrit = v));
    }

    private void Sensors(NimbusSettings s)
    {
        var hub = Host?.Hub;
        Rows.Section("What was found");
        if (!s.Enabled || hub is null) NimbusRows.Note(Rows.Body, "Panels are off, so sensors aren't running. Turn panels on to see what they find.");
        var temp = hub?.CpuTempSource;
        Rows.Row("", "CPU temperature", temp is null ? "No data yet (needs a module that shows it)."
            : temp + (temp.Contains("HardwareMonitor") ? " · exact core temperatures." : " · may be a case sensor. For exact core temperatures run LibreHardwareMonitor; Deskify reads it automatically."), null);
        Rows.Row("", "Graphics", hub?.GpuName is { } gpu ? $"{gpu} · load, temperature and video memory" : "Load from Windows for any card; temperature and video memory need an NVIDIA card (or the GPU module turned on).", null);
        Rows.Row("", "FPS", (hub?.FpsStatus is { } f ? f + " · " : "") + "Needs Intel's free PresentMon: put PresentMon*.exe into the tools folder. It may need Deskify to run as administrator.",
            Btn("Open tools folder", () =>
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Deskify", "tools");
                Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dir) { UseShellExecute = true });
            }, ""));
        Rows.Row("", "Refresh this page", "", Btn("Refresh", Fill, ""));
    }

    private sealed record PlaceChoice(Core.Weather.WeatherPlace Place)
    {
        public override string ToString() => Place.Label;
    }
}
