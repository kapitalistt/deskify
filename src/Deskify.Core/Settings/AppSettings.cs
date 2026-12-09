using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Deskify.Core.Design;

namespace Deskify.Core.Settings;

public enum AppTheme { System, Dark, Light }
public enum BackdropKind { Mica, MicaAlt, Acrylic, Solid }

public sealed class AppSettings
{
    public const int CurrentVersion = 5;

    public int Version { get; set; } = CurrentVersion;

    public string ActiveConfig { get; set; } = "Main";
    public AppearanceSettings Appearance { get; set; } = new();
    public BehaviorSettings Behavior { get; set; } = new();
    public WindowSettings Window { get; set; } = new();

    public Dictionary<string, JsonObject> Modules { get; set; } = new();
}

public sealed class AppearanceSettings
{
    [JsonConverter(typeof(JsonStringEnumConverter<AppTheme>))]
    public AppTheme Theme { get; set; } = AppTheme.Dark;

    [JsonConverter(typeof(JsonStringEnumConverter<BackdropKind>))]
    public BackdropKind Backdrop { get; set; } = BackdropKind.Acrylic;

    public double WindowTransparency { get; set; } = 0.9;

    public double PanelOpacity { get; set; } = 0.28;

    public const string DefaultHeadingFont = "Bahnschrift";

    public string HeadingFont { get; set; } = DefaultHeadingFont;

    public bool UseSystemAccent { get; set; } = true;
    public string CustomAccent { get; set; } = "#7CA0FF";

    public SurfaceStyle WidgetStyle { get; set; } = SurfaceStyle.FromPreset(SurfacePreset.Standard);
}

public sealed class BehaviorSettings
{
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    public bool CloseToTray { get; set; } = true;
    public string OpenHotkey { get; set; } = "";
}

public sealed class WindowSettings
{
    public int Width { get; set; } = 1180;
    public int Height { get; set; } = 760;
    public int? X { get; set; }
    public int? Y { get; set; }
    public bool Maximized { get; set; }
    public string? LastPage { get; set; }
    public bool SidebarCollapsed { get; set; }
}
