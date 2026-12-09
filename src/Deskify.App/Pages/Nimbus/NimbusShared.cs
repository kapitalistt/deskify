using System.Text.Json.Nodes;
using Deskify.Core.Input;
using Deskify.Core.Nimbus;
using Deskify.Core.Settings;
using Deskify.Design.Controls;
using Deskify.Modules;
using Deskify.Nimbus;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Deskify.Pages.Nimbus;

internal sealed class NimbusRows(StackPanel body)
{
    public bool Loading;
    public StackPanel Body => body;

    private static SettingsService? Store => App.Current?.Settings;

    public static NimbusSettings Read()
    {
        var s = Store?.GetModule<NimbusSettings>(NimbusHost.ModuleId) ?? new NimbusSettings();
        s.EnsureLayouts();
        return s;
    }

    public void Save(Action<NimbusSettings> change)
    {
        if (Loading || Store is null) return;
        var s = Read();
        change(s);
        Store.SetModule(NimbusHost.ModuleId, s);
    }

    public void Section(string text, StackPanel? into = null) =>
        (into ?? body).Children.Add(new TextBlock { Text = text, Style = (Style)Application.Current.Resources["DkSectionHeader"] });

    public SettingCard Row(string glyph, string header, string description, object? action, StackPanel? into = null)
    {
        var card = new SettingCard { Glyph = glyph, Header = header, Description = description, Action = action };
        (into ?? body).Children.Add(card);
        return card;
    }

    public ToggleSwitch Toggle(bool value, Action<NimbusSettings, bool> set)
    {
        var t = new ToggleSwitch { IsOn = value, OnContent = "On", OffContent = "Off" };
        t.Toggled += (_, _) => Save(s => set(s, t.IsOn));
        return t;
    }

    public LabeledSlider Slider(SliderFormat format, double min, double max, double step, double value, Action<NimbusSettings, double> set)
    {
        var s = new LabeledSlider { Format = format, Minimum = min, Maximum = max, StepFrequency = step, Value = value };
        s.ValueChanged += (_, v) => Save(x => set(x, v));
        return s;
    }

    public ComboBox Choice(string value, (string Value, string Label)[] options, Action<NimbusSettings, string> set, double width = 220)
    {
        var c = new ComboBox { MinWidth = width };
        foreach (var (v, label) in options) c.Items.Add(new ComboBoxItem { Content = label, Tag = v });
        var i = Array.FindIndex(options, o => o.Value == value);
        c.SelectedIndex = i >= 0 ? i : 0;
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem { Tag: string v }) Save(s => set(s, v)); };
        return c;
    }

    public TextBox Text(string value, string placeholder, Action<NimbusSettings, string> set, double width = 220)
    {
        var t = new TextBox { Text = value, PlaceholderText = placeholder, Width = width };
        t.LostFocus += (_, _) => Save(s => set(s, t.Text.Trim()));
        return t;
    }

    public static void Note(StackPanel into, string text) => into.Children.Add(new TextBlock
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(20, 10, 0, 0), FontSize = 12,
    });
}

internal static class ModuleCatalog
{
    public sealed record Opt(string Key, string Label, string Kind, JsonNode? Default, (string Value, string Label)[]? Choices = null);

    public static string Title(string type) => type switch
    {
        "cpu" => "Processor", "cpu_temp" => "CPU temperature", "gpu" => "Graphics", "gpu_temp" => "GPU temperature",
        "ram" => "Memory", "disk" => "Disk", "net" => "Network", "ping" => "Ping", "fps" => "FPS",
        "media" => "Music", "volume" => "Volume", "clock" => "Clock", "date" => "Date", "weather" => "Weather",
        "battery" => "Battery", "lang" => "Keyboard language", "label" => "Label", "launcher" => "Shortcut", _ => type,
    };

    public static string Glyph(string type) => type switch
    {
        "cpu" or "gpu" or "ram" or "disk" => "\uE9D9", "cpu_temp" or "gpu_temp" => "\uE9CA", "net" => "\uE774", "ping" or "fps" => "\uE7FC",
        "media" => "\uE8D6", "volume" => "\uE767", "clock" => "\uE823", "date" => "\uE787", "weather" => "\uE753", "battery" => "\uE83F",
        "lang" => "\uE765", "label" => "\uE8D2", "launcher" => "\uE8A7", _ => "\uE9D9",
    };

    public static string Describe(string type) => type switch
    {
        "cpu" => "Processor load; optionally its temperature.",
        "cpu_temp" => "Processor temperature from Windows' thermal zones.",
        "gpu" => "Graphics load (any vendor); temperature and video memory on NVIDIA.",
        "gpu_temp" => "NVIDIA graphics temperature.",
        "ram" => "Memory in use.",
        "disk" => "How full the system drive is.",
        "net" => "Download and upload speed.",
        "ping" => "Delay to a server (the host is set under General).",
        "fps" => "Frames per second of the active game. Needs PresentMon in %LOCALAPPDATA%\\Deskify\\tools.",
        "media" => "Cover, title and buttons for whatever is playing.",
        "volume" => "Output volume. Click to mute.",
        "clock" => "Time, optionally with seconds and date.",
        "date" => "Weekday and date.",
        "weather" => "Temperature and sky from Open-Meteo (place under General).",
        "battery" => "The PC's own battery (laptops).",
        "lang" => "Current input language (EN, RU…).",
        "label" => "Your own text; {time}, {date} and {day} can fill in.",
        "launcher" => "A button that shows the desktop or opens an app, folder or link.",
        _ => "",
    };

    private static readonly (string, string)[] IconChoices =
        [("auto", "Automatic"), ("none", "No icon"), .. PanelIconNames()];

    public static IEnumerable<(string, string)> PanelIconNames() =>
        Deskify.Nimbus.PanelIcons.Names.Select(n => (n, char.ToUpperInvariant(n[0]) + n[1..]));

    public static readonly Opt[] Common =
    [
        new("caption", "Caption before the value", "str", ""),
        new("icon", "Icon", "choice", "auto", IconChoices),
        new("icon_color", "Icon color", "choice", "auto", [("auto", "Automatic"), ("accent", "Accent"), ("fg", "Like the text"), ("muted", "Muted")]),
        new("island_tile", "Tile when the island opens", "bool", true),
    ];

    public static Opt[] For(string type) => type switch
    {
        "cpu" => [new("decimals", "Decimals", "choice", 1, [("0", "None"), ("1", "One")]), new("temp", "Show temperature", "bool", false)],
        "cpu_temp" or "gpu_temp" => [new("unit", "Unit", "choice", "°C", [("°C", "°C"), ("°", "°")])],
        "gpu" => [new("temp", "Show temperature", "bool", false)],
        "ram" => [new("mode", "Show as", "choice", "percent", [("percent", "Percent"), ("gb", "Gigabytes")])],
        "disk" => [new("free", "Show free space", "bool", false)],
        "net" => [new("upload", "Show upload next to download", "bool", false)],
        "ping" => [new("unit", "Unit", "choice", "MS", [("MS", "MS"), ("ms", "ms"), ("мс", "мс")])],
        "fps" => [new("unit", "Add \"FPS\" after the number", "bool", true)],
        "volume" => [new("mute_click", "Click to mute", "bool", true)],
        "clock" => [new("h24", "24-hour time", "bool", true), new("seconds", "Seconds", "bool", false), new("date", "Date in front", "bool", false)],
        "date" => [new("format", "Format", "choice", "short", [("short", "Mon, 2 Dec"), ("numeric", "Short numeric"), ("long", "2 December 2026")])],
        "battery" => [new("charge_icon", "Bolt while charging", "bool", true)],
        "weather" => [new("fahrenheit", "°F instead of °C", "bool", false)],
        "lang" => [new("lower", "Lowercase", "bool", false)],
        "label" =>
        [
            new("text", "Text", "str", "DESKIFY"), new("template", "Fill in {time}, {date}, {day}", "bool", false),
            new("case", "Letters", "choice", "keep", [("keep", "As typed"), ("upper", "UPPERCASE"), ("lower", "lowercase")]),
            new("color", "Color", "choice", "fg", [("fg", "Like the text"), ("accent", "Accent"), ("muted", "Muted")]),
        ],
        "launcher" => [new("text", "Label", "str", ""), new("command", "Opens", "str", "desktop")],
        "media" =>
        [
            new("max_width", "Longest title (px)", "int", 150), new("cover", "Cover", "bool", false), new("artist", "Artist", "bool", false),
            new("buttons", "Buttons", "bool", true), new("eq", "Moving bars while playing", "bool", true),
            new("hide_idle", "Hide when nothing plays", "bool", false),
        ],
        _ => [],
    };
}
