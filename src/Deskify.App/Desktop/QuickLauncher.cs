using Deskify.Core.Desktop;
using Deskify.Core.Input;
using Deskify.Core.Launcher;
using Deskify.Core.Logging;
using Deskify.Services;

namespace Deskify.Desktop;

public sealed class QuickLauncher(HotkeyService hotkeys)
{
    private const string HotkeyName = "quick-launcher";
    private readonly LauncherIndex _index = new();
    private LauncherWindow? _window;
    private LauncherSettings _applied = new() { Enabled = false };

    public LauncherIndex Index => _index;

    public HotkeyResult Apply(LauncherSettings s)
    {
        var result = HotkeyResult.Ok;
        if (!s.Enabled) hotkeys.Register(HotkeyName, null, Show);
        else if (Hotkey.TryParse(s.Hotkey, out var hk)) result = hotkeys.Register(HotkeyName, hk, Show);
        if (s.Enabled && (!_applied.Enabled || s.SearchApps != _applied.SearchApps || s.SearchFolders != _applied.SearchFolders
                          || s.SearchFiles != _applied.SearchFiles || _index.Count == 0))
            _ = RebuildAsync(s);
        _applied = new LauncherSettings { Enabled = s.Enabled, Hotkey = s.Hotkey, SearchApps = s.SearchApps, SearchFolders = s.SearchFolders, SearchFiles = s.SearchFiles, IconSize = s.IconSize };
        if (result != HotkeyResult.Ok) Log.Warn("Launcher", $"Shortcut {s.Hotkey} could not be registered ({result}).");
        return result;
    }

    public async Task RebuildAsync(LauncherSettings s)
    {
        try { await _index.RebuildAsync(new LauncherScope(s.SearchApps, s.SearchFolders, s.SearchFiles)); }
        catch (Exception ex) { Log.Warn("Launcher", "Indexing failed.", ex); }
    }

    public void Show()
    {
        if ((DateTime.Now - _index.BuiltAt).TotalMinutes > 30) _ = RebuildAsync(_applied);
        _window ??= new LauncherWindow(_index);
        _window.IconSize = Math.Clamp(_applied.IconSize, LauncherSettings.MinIconSize, LauncherSettings.MaxIconSize);
        _window.ShowCentered();
    }

    public void Close()
    {
        try { _window?.Close(); } catch { }
    }
}
