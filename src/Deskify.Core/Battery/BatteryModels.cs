using Deskify.Core.Design;

namespace Deskify.Core.Battery;

public enum DeviceKind { Headset, Headphones, Mouse, Keyboard, Controller, Phone, Speaker, Pen, Computer, Other }

public enum ChargeState { Unknown, Discharging, Charging, Full }

public sealed record BatteryDevice(
    string Id,
    string Name,
    DeviceKind Kind,
    int? Level,
    ChargeState State,
    bool Connected,
    string Source,
    DateTime UpdatedAt)
{
    public bool IsLow(int threshold) => Level is { } l && l <= threshold && State != ChargeState.Charging;
}

public interface IBatteryProvider
{
    string Name { get; }
    Task<IReadOnlyList<BatteryDevice>> ReadAsync(CancellationToken ct);
}

public interface IBatteryWatcher
{
    event EventHandler? Changed;
    void StartWatching();
    void StopWatching();
}

public enum PillPlacement { Taskbar, Desktop, Floating }

public enum ExpandTrigger { ArrowHover, ArrowClick }

public enum TaskbarLook { Ring, Capsule, Bar }

public sealed class BatteryHubSettings
{
    public const string ModuleId = "battery";

    public bool Enabled { get; set; } = true;
    public bool SampleDevices { get; set; }
    public PillPlacement Placement { get; set; } = PillPlacement.Taskbar;
    public int? X { get; set; }
    public int? Y { get; set; }

    public ExpandTrigger Trigger { get; set; } = ExpandTrigger.ArrowHover;
    public int HoverDelayMs { get; set; } = 300;
    public int CloseDelayMs { get; set; } = 450;

    public int PillDevices { get; set; } = 1;
    public bool ShowPercent { get; set; } = true;
    public TaskbarLook Look { get; set; } = TaskbarLook.Ring;
    public bool CycleInfo { get; set; } = true;
    public bool Animations { get; set; } = true;
    public bool HideDisconnected { get; set; } = true;
    public int LowThreshold { get; set; } = 20;
    public bool NotifyLow { get; set; } = true;
    public int RefreshSeconds { get; set; } = 60;

    public SurfaceStyle? Style { get; set; }
    public string? LevelColor { get; set; }
    public string LowColor { get; set; } = "#FF5A52";
    public string ChargingColor { get; set; } = "#4CD964";

    public List<string> Hidden { get; set; } = [];
    public List<string> Pinned { get; set; } = [];
    public Dictionary<string, string> Names { get; set; } = [];

    public const int MinHoverDelay = 0, MaxHoverDelay = 1500, MinRefresh = 15, MaxRefresh = 900;

    public BatteryHubSettings Normalize()
    {
        HoverDelayMs = Math.Clamp(HoverDelayMs, MinHoverDelay, MaxHoverDelay);
        CloseDelayMs = Math.Clamp(CloseDelayMs, 100, 3000);
        PillDevices = Math.Clamp(PillDevices, 1, 4);
        LowThreshold = Math.Clamp(LowThreshold, 5, 50);
        RefreshSeconds = Math.Clamp(RefreshSeconds, MinRefresh, MaxRefresh);
        return this;
    }

    public string DisplayName(BatteryDevice d) => Names.TryGetValue(d.Id, out var n) && !string.IsNullOrWhiteSpace(n) ? n : d.Name;

    public IReadOnlyList<BatteryDevice> Visible(IEnumerable<BatteryDevice> all) =>
        all.Where(d => !Hidden.Contains(d.Id) && (d.Connected || !HideDisconnected))
           .OrderBy(d => Pinned.IndexOf(d.Id) is var i && i >= 0 ? i : int.MaxValue)
           .ThenBy(d => d.Kind == DeviceKind.Mouse ? 0 : 1)
           .ThenBy(d => d.Level ?? 101)
           .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
           .ToList();

    public IReadOnlyList<BatteryDevice> ForPill(IEnumerable<BatteryDevice> all) => Visible(all).Take(PillDevices).ToList();
}

public static class DeviceKinds
{
    public static DeviceKind Guess(string name, uint? classOfDevice = null)
    {
        if (classOfDevice is { } cod)
        {
            var major = (cod >> 8) & 0x1F;
            var minor = (cod >> 2) & 0x3F;
            switch (major)
            {
                case 0x01: return DeviceKind.Computer;
                case 0x02: return DeviceKind.Phone;
                case 0x04: return minor is 0x01 or 0x02 ? DeviceKind.Headset : minor == 0x06 ? DeviceKind.Headphones : DeviceKind.Speaker;
                case 0x05:
                    if ((minor & 0x10) != 0) return DeviceKind.Keyboard;
                    if ((minor & 0x20) != 0) return DeviceKind.Mouse;
                    if ((minor & 0x0F) is 0x01 or 0x02) return DeviceKind.Controller;
                    if ((minor & 0x0F) == 0x05) return DeviceKind.Pen;
                    break;
            }
        }
        var n = name.ToLowerInvariant();
        bool Has(params string[] words) => words.Any(n.Contains);
        if (Has("mouse", "mx master", "mx anywhere", "trackball", "viper", "deathadder", "g pro", "g502", "g305")) return DeviceKind.Mouse;
        if (Has("keyboard", "keys", "mx mechanical", "k380", "k780")) return DeviceKind.Keyboard;
        if (Has("controller", "gamepad", "xbox", "dualsense", "dualshock", "joy-con", "8bitdo")) return DeviceKind.Controller;
        if (Has("buds", "airpods", "earbuds", "wf-", "earphones")) return DeviceKind.Headphones;
        if (Has("headset", "headphone", "wh-", "arctis", "hyperx", "cloud", "quietcomfort", "bose", "jbl tune")) return DeviceKind.Headset;
        if (Has("speaker", "soundlink", "flip", "charge ", "boom")) return DeviceKind.Speaker;
        if (Has("pen", "stylus")) return DeviceKind.Pen;
        if (Has("phone", "iphone", "galaxy", "pixel")) return DeviceKind.Phone;
        return DeviceKind.Other;
    }
}
