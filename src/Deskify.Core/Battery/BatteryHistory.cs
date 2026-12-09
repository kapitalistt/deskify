using System.Text.Json;
using Deskify.Core.Logging;

namespace Deskify.Core.Battery;

public sealed class BatteryHistory
{
    public sealed record Sample(DateTime At, int Level, bool Charging);

    public static readonly TimeSpan Anchor = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Keep = TimeSpan.FromDays(10);
    private const int MaxSamples = 600;
    private static readonly TimeSpan MinSpan = TimeSpan.FromMinutes(20);
    private const int MinDelta = 2;

    private readonly Dictionary<string, List<Sample>> _samples = [];

    public IReadOnlyDictionary<string, List<Sample>> Samples => _samples;

    public bool Record(IEnumerable<BatteryDevice> devices, DateTime now)
    {
        var changed = false;
        foreach (var d in devices)
        {
            if (!d.Connected || d.Level is not { } level) continue;
            var charging = d.State is ChargeState.Charging or ChargeState.Full;
            if (!_samples.TryGetValue(d.Id, out var list)) _samples[d.Id] = list = [];
            var last = list.Count > 0 ? list[^1] : null;
            if (last is not null && last.Level == level && last.Charging == charging && now - last.At < Anchor) continue;
            list.Add(new Sample(now, level, charging));
            list.RemoveAll(s => now - s.At > Keep);
            if (list.Count > MaxSamples) list.RemoveRange(0, list.Count - MaxSamples);
            changed = true;
        }
        return changed;
    }

    public TimeSpan? Estimate(string id, DateTime now)
    {
        if (!_samples.TryGetValue(id, out var list) || list.Count < 2) return null;
        var charging = list[^1].Charging;
        var start = list.Count - 1;
        while (start > 0 && list[start - 1].Charging == charging) start--;
        var run = list.Skip(start).ToList();
        if (run.Count < 2 || run[^1].At - run[0].At < MinSpan || Math.Abs(run[^1].Level - run[0].Level) < MinDelta) return null;

        var t0 = run[0].At;
        double n = run.Count, sx = 0, sy = 0, sxx = 0, sxy = 0;
        foreach (var s in run)
        {
            var x = (s.At - t0).TotalHours;
            sx += x; sy += s.Level; sxx += x * x; sxy += x * s.Level;
        }
        var denominator = n * sxx - sx * sx;
        if (Math.Abs(denominator) < 1e-9) return null;
        var slope = (n * sxy - sx * sy) / denominator;
        var level = run[^1].Level;
        double hours;
        if (charging)
        {
            if (slope <= 0.05) return null;
            hours = (100 - level) / slope;
        }
        else
        {
            if (slope >= -0.05) return null;
            hours = level / -slope;
        }
        hours -= Math.Max(0, (now - run[^1].At).TotalHours);
        return hours is > 0 and < 24 * 60 ? TimeSpan.FromHours(hours) : null;
    }

    public static string Short(TimeSpan t) =>
        t.TotalMinutes < 60 ? $"≈{Math.Max(1, (int)Math.Round(t.TotalMinutes))} min"
        : t.TotalHours < 48 ? $"≈{(int)Math.Round(t.TotalHours)} h"
        : $"≈{(int)Math.Round(t.TotalDays)} d";

    public static string Compact(TimeSpan t) =>
        t.TotalMinutes < 60 ? $"≈{Math.Max(1, (int)Math.Round(t.TotalMinutes))}m"
        : t.TotalHours < 48 ? $"≈{(int)Math.Round(t.TotalHours)}h"
        : $"≈{(int)Math.Round(t.TotalDays)}d";


    public static string FilePath => Path.Combine(AppPaths.Root, "battery-history.json");

    public void Save(string? path = null)
    {
        try
        {
            path ??= FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_samples));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) { Log.Warn("Battery", "Could not save battery history.", ex); }
    }

    public static BatteryHistory Load(string? path = null)
    {
        var h = new BatteryHistory();
        try
        {
            path ??= FilePath;
            if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, List<Sample>>>(File.ReadAllText(path)) is { } data)
                foreach (var (id, list) in data) h._samples[id] = list;
        }
        catch (Exception ex) { Log.Warn("Battery", "Battery history couldn't be read; starting fresh.", ex); }
        return h;
    }
}
