using Deskify.Core.Design;

namespace Deskify.Core.Desktop;

public enum WidgetKind { Clock, AnalogClock, Calendar, Note, Countdown, Pomodoro, SystemMonitor, Music, RingClock, Apps, Weather }

public enum MusicStyle { Turntable, Classic, Mini, Cassette, Pulse }

public sealed class WidgetInstance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public WidgetKind Kind { get; set; }
    public int? X { get; set; }
    public int? Y { get; set; }
    public bool Visible { get; set; } = true;
    public double Size { get; set; } = 1.0;
    public SurfaceStyle? Style { get; set; }

    public bool Use24Hour { get; set; } = !System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('t');
    public bool ShowSeconds { get; set; }
    public string NoteText { get; set; } = "";
    public string CountdownTitle { get; set; } = "New Year";
    public DateTime? CountdownTarget { get; set; }
    public int FocusMinutes { get; set; } = 25;
    public int BreakMinutes { get; set; } = 5;
    public bool OnTop { get; set; }
    public int Variant { get; set; }
    public string? PlaceName { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public bool Fahrenheit { get; set; } = System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName is "US" or "LR" or "MM";
    public MusicStyle MusicStyle { get; set; } = MusicStyle.Turntable;
    public bool ShowDate { get; set; } = true;
    public bool ShowFooter { get; set; } = true;
    public bool CountdownSeconds { get; set; } = true;
    public bool ShowTitle { get; set; } = true;
    public int IconSize { get; set; } = 32;
    public const int MinIconSize = 20, MaxIconSize = 56;
    public List<string> Apps { get; set; } = [];
    public const int MaxApps = 4;
}

public sealed class DesktopSettings
{
    public const string ModuleId = "desktop";

    public List<WidgetInstance> Widgets { get; set; } = [];
    public bool Locked { get; set; } = true;
    public int SnapGrid { get; set; } = 8;

    public LauncherSettings Launcher { get; set; } = new();

    public static double ClampSize(double v) => Math.Clamp(Math.Round(v, 2), 0.6, 2.0);
}

public sealed class LauncherSettings
{
    public bool Enabled { get; set; } = true;
    public string Hotkey { get; set; } = "Alt+Shift+Space";
    public bool SearchApps { get; set; } = true;
    public bool SearchFolders { get; set; } = true;
    public bool SearchFiles { get; set; } = true;
    public int IconSize { get; set; } = 20;
    public const int MinIconSize = 16, MaxIconSize = 40;
}
