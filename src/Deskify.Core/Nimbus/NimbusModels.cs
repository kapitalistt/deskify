using System.Text.Json.Nodes;

namespace Deskify.Core.Nimbus;

public sealed class NimbusSettings
{
    public bool Enabled { get; set; }
    public string Active { get; set; } = "";
    public List<NimbusLayout> Layouts { get; set; } = [];

    public NimbusLayout Current =>
        Layouts.FirstOrDefault(l => l.Name == Active) ?? Layouts.FirstOrDefault() ?? NimbusDefaults.Layouts()[0];

    public void EnsureLayouts()
    {
        if (Layouts.Count == 0) Layouts = NimbusDefaults.Layouts();
        if (Layouts.All(l => l.Name != Active)) Active = Layouts[0].Name;
    }
}

public sealed class NimbusLayout
{
    public string Name { get; set; } = "Layout";
    public NimbusTheme Theme { get; set; } = new();
    public NimbusAnimations Animations { get; set; } = new();
    public NimbusGeneral General { get; set; } = new();
    public List<NimbusPanel> Panels { get; set; } = [];

    public NimbusLayout Normalize()
    {
        Theme ??= new();
        Animations ??= new();
        General ??= new();
        Panels = (Panels ?? []).Where(p => p is not null).ToList();
        foreach (var p in Panels) p.Normalize();
        return this;
    }

    public NimbusLayout Clone(string? name = null)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this, Settings.SettingsService.JsonOptions);
        var copy = System.Text.Json.JsonSerializer.Deserialize<NimbusLayout>(json, Settings.SettingsService.JsonOptions)!;
        if (name is not null) copy.Name = name;
        return copy;
    }
}

public sealed class NimbusTheme
{
    public string Mode { get; set; } = NimbusNames.ThemeWallpaper;
    public string Preset { get; set; } = "obsidian";
    public string WallSource { get; set; } = "auto";
    public string WallTone { get; set; } = "auto";
    public double WallStrength { get; set; } = 0.6;
    public string Bg { get; set; } = "#16181D";
    public string Fg { get; set; } = "#F3F4F6";
    public string Muted { get; set; } = "#9CA3AF";
    public string Accent { get; set; } = "#8AB4FF";
    public double Opacity { get; set; } = 0.88;
    public double Radius { get; set; } = 10;
    public bool Border { get; set; } = true;
    public bool Shadow { get; set; } = true;
    public bool Glow { get; set; } = true;
    public string Font { get; set; } = "Segoe UI Variable Display";
    public double FontSize { get; set; } = 13;
    public bool Bold { get; set; } = true;
    public bool ColoredValues { get; set; } = true;
}

public sealed class NimbusAnimations
{
    public bool Enabled { get; set; } = true;
    public string Physics { get; set; } = "spring";
    public double Speed { get; set; } = 1.0;
    public string Intro { get; set; } = "cascade";
    public string Hover { get; set; } = "lift";
    public bool HoverReveal { get; set; } = true;
    public bool ValueTween { get; set; } = true;
    public bool Alerts { get; set; } = true;
    public bool ThemeFade { get; set; } = true;
    public int Fps { get; set; } = 0;
}

public sealed class NimbusGeneral
{
    public int UpdateMs { get; set; } = 1000;
    public string HotkeyToggle { get; set; } = "Ctrl+Alt+N";
    public string HotkeyEdit { get; set; } = "Ctrl+Alt+E";
    public string HotkeyNext { get; set; } = "Ctrl+Alt+C";
    public string PingHost { get; set; } = "1.1.1.1";
    public string WeatherCity { get; set; } = "";
    public string? PlaceName { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double TempWarn { get; set; } = 75;
    public double TempCrit { get; set; } = 90;
    public double LoadWarn { get; set; } = 75;
    public double LoadCrit { get; set; } = 90;
}

public sealed class NimbusPanel
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "Panel";
    public bool Enabled { get; set; } = true;
    public string Style { get; set; } = NimbusNames.Segments;
    public string Placement { get; set; } = "floating";
    public string Surface { get; set; } = "classic";
    public int Monitor { get; set; }
    public string Anchor { get; set; } = "top-center";
    public int X { get; set; }
    public int Y { get; set; } = 8;
    public double Scale { get; set; } = 1.0;
    public double Gap { get; set; } = 6;
    public bool ClickThrough { get; set; }
    public bool HideFullscreen { get; set; } = true;
    public string OverlayBg { get; set; } = "faint";
    public string IslandFace { get; set; } = "auto";
    public string IslandBadge { get; set; } = "";
    public string IslandCaption { get; set; } = "";
    public string IslandVisibility { get; set; } = "always";
    public string IslandLeft { get; set; } = "clock";
    public string IslandRight { get; set; } = "cpu";
    public string? IslandIcon { get; set; }
    public bool IslandPinned { get; set; }
    public bool ExpandOnHover { get; set; } = true;
    public bool ExpandOnPlayback { get; set; }
    public bool IslandActivity { get; set; } = true;
    public List<NimbusModule> Widgets { get; set; } = [];

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(Id)) Id = NimbusDefaults.NewId();
        if (IslandFace == "icon")
        {
            IslandFace = "modules";
            IslandBadge = string.IsNullOrEmpty(IslandIcon) ? "note" : IslandIcon;
            IslandLeft = IslandRight = "";
        }
        IslandIcon = null;
        if (!NimbusNames.Styles.Contains(Style)) Style = NimbusNames.Segments;
        if (!NimbusNames.Anchors.Contains(Anchor)) Anchor = "top-center";
        Scale = Math.Clamp(Scale <= 0 ? 1 : Scale, 0.5, 3);
        Widgets = (Widgets ?? []).Where(w => w is not null && !string.IsNullOrWhiteSpace(w.Type)).ToList();
        foreach (var w in Widgets) w.Options ??= [];
    }
}

public sealed class NimbusModule
{
    public string Type { get; set; } = "";
    public JsonObject Options { get; set; } = [];

    public NimbusModule() { }
    public NimbusModule(string type, JsonObject? options = null) { Type = type; Options = options ?? []; }

    public bool Bool(string key, bool fallback = false) =>
        Options[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : fallback;

    public string Text(string key, string fallback = "") =>
        Options[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : fallback;

    public double Number(string key, double fallback = 0)
    {
        if (Options[key] is not JsonValue v) return fallback;
        if (v.TryGetValue<double>(out var d)) return d;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<bool>(out var b)) return b ? 1 : 0;
        return fallback;
    }
}

public static class NimbusNames
{
    public const string Segments = "segments", Bar = "bar", Island = "island", Overlay = "overlay";
    public const string ThemeWallpaper = "wallpaper", ThemePreset = "preset", ThemeCustom = "custom";
    public static readonly string[] Styles = [Segments, Bar, Island, Overlay];
    public static readonly string[] Anchors =
        ["top-left", "top-center", "top-right", "middle-left", "middle-center", "middle-right", "bottom-left", "bottom-center", "bottom-right"];
    public static readonly string[] Surfaces = ["classic", "pill", "square", "outline", "gradient", "underline"];

    public static readonly (string Group, string[] Types)[] ModuleGroups =
    [
        ("Hardware", ["cpu", "cpu_temp", "gpu", "gpu_temp", "ram", "disk", "net"]),
        ("Games", ["fps", "ping"]),
        ("Media", ["media", "volume"]),
        ("Info", ["clock", "date", "weather", "battery", "lang", "label", "launcher"]),
    ];

    public static bool IsKnownModule(string type) => ModuleGroups.Any(g => g.Types.Contains(type));
}

public static class NimbusDefaults
{
    public static string NewId() => Guid.NewGuid().ToString("N")[..8];

    private static NimbusModule M(string type, params (string Key, JsonNode? Value)[] options)
    {
        var o = new JsonObject();
        foreach (var (k, v) in options) o[k] = v;
        return new NimbusModule(type, o);
    }

    private static NimbusPanel P(string name, string style, string anchor, int x, int y, params NimbusModule[] modules) =>
        new() { Id = NewId(), Name = name, Style = style, Anchor = anchor, X = x, Y = y, Widgets = [.. modules] };

    public static List<NimbusLayout> Layouts() =>
    [
        new()
        {
            Name = "Segments",
            Theme = { Mode = NimbusNames.ThemePreset },
            Panels = [P("Top chips", NimbusNames.Segments, "top-center", 0, 8,
                M("lang"), M("cpu", ("temp", true)), M("gpu"), M("ram"), M("volume"), M("clock"), M("media", ("max_width", 150)))],
        },
        new()
        {
            Name = "Island",
            Animations = { Physics = "bouncy", Intro = "scale" },
            Panels = [P("Island", NimbusNames.Island, "top-center", 0, 6,
                M("media", ("cover", true)), M("clock"), M("cpu", ("temp", true)), M("cpu_temp"), M("gpu"), M("ram"),
                M("net"), M("volume"), M("battery"), M("weather"))],
        },
        new()
        {
            Name = "Gamer",
            Theme = { Mode = NimbusNames.ThemePreset, Preset = "neon" },
            Animations = { Physics = "snappy", Intro = "drop" },
            Panels =
            [
                Overlay(P("Game overlay", NimbusNames.Overlay, "top-right", -12, 10,
                    M("label", ("text", "DESKIFY")), M("fps"), M("ping"), M("cpu_temp"), M("gpu", ("temp", true)))),
                P("Bottom bar", NimbusNames.Bar, "bottom-right", -12, -8, M("cpu"), M("ram"), M("net"), M("clock")),
            ],
        },
        new()
        {
            Name = "Minimal",
            Animations = { Physics = "smooth", Intro = "fade" },
            Panels = [P("Clock", NimbusNames.Bar, "top-right", -10, 8, M("lang"), M("volume"), M("clock", ("date", true)))],
        },
    ];

    private static NimbusPanel Overlay(NimbusPanel p)
    {
        p.ClickThrough = true;
        p.HideFullscreen = false;
        return p;
    }
}
