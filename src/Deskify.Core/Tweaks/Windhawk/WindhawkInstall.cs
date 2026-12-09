using System.Diagnostics;
using Deskify.Core.Logging;

namespace Deskify.Core.Tweaks.Windhawk;

public sealed record WindhawkInstall(string Folder, string? EngineVersion, bool Portable, string RegistryKey)
{
    public string ExePath => Path.Combine(Folder, "windhawk.exe");

    public static IEnumerable<string> CandidateFolders()
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return Path.Combine(pf, "Windhawk");
        string? running = null;
        try
        {
            running = Process.GetProcessesByName("windhawk")
                .Select(p => { try { return p.MainModule?.FileName; } catch { return null; } })
                .FirstOrDefault(f => f is not null);
        }
        catch { }
        if (running is not null) yield return Path.GetDirectoryName(running)!;
    }

    public static WindhawkInstall? Detect()
    {
        foreach (var folder in CandidateFolders().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var ini = Path.Combine(folder, "windhawk.ini");
            if (!File.Exists(ini) || !File.Exists(Path.Combine(folder, "windhawk.exe"))) continue;
            try { return Parse(folder, File.ReadAllLines(ini)); }
            catch (Exception ex) { Log.Warn("Windhawk", $"Could not read {ini}.", ex); }
        }
        return null;
    }

    public static WindhawkInstall Parse(string folder, IEnumerable<string> iniLines)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var section = "";
        foreach (var raw in iniLines)
        {
            var line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1]; continue; }
            var eq = line.IndexOf('=');
            if (eq > 0 && section.Equals("Storage", StringComparison.OrdinalIgnoreCase))
                values[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        var portable = values.TryGetValue("Portable", out var p) && p == "1";
        var engine = values.GetValueOrDefault("EnginePath");
        var version = engine is null ? null : Path.GetFileName(engine.TrimEnd('\\', '/'));
        if (version is not null && !char.IsDigit(version.FirstOrDefault())) version = null;
        var key = values.GetValueOrDefault("RegistryKey") ?? @"HKLM\SOFTWARE\Windhawk";
        return new WindhawkInstall(folder, version, portable, key);
    }

    public static bool IsRunning()
    {
        try { return Process.GetProcessesByName("windhawk").Length > 0; }
        catch { return false; }
    }
}
