using System.Runtime.InteropServices;
using Deskify.Core.Input;
using Deskify.Core.Logging;
using Deskify.Shell;

namespace Deskify.Services;

public enum HotkeyResult { Ok, Invalid, InUse }

public sealed class HotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private readonly MessageWindow _window;
    private readonly Dictionary<string, (int Id, Hotkey Key, Action Callback)> _byName = [];
    private int _nextId = 1;

    public HotkeyService(MessageWindow window)
    {
        _window = window;
        _window.AddHandler((msg, wParam, _) =>
        {
            if (msg != WM_HOTKEY) return false;
            var id = wParam.ToInt32();
            var entry = _byName.Values.FirstOrDefault(e => e.Id == id);
            entry.Callback?.Invoke();
            return true;
        });
    }

    public HotkeyResult Register(string name, Hotkey? hotkey, Action callback)
    {
        Unregister(name);
        if (hotkey is not { } hk) return HotkeyResult.Ok;
        if (!hk.IsValid) return HotkeyResult.Invalid;

        var id = _nextId++;
        const uint MOD_NOREPEAT = 0x4000;
        if (!RegisterHotKey(_window.Handle, id, (uint)hk.Modifiers | MOD_NOREPEAT, (uint)hk.Key))
        {
            Log.Warn("Hotkeys", $"'{hk}' for {name} is already used by another app (error {Marshal.GetLastWin32Error()}).");
            return HotkeyResult.InUse;
        }
        _byName[name] = (id, hk, callback);
        Log.Info("Hotkeys", $"Registered {hk} for {name}.");
        return HotkeyResult.Ok;
    }

    public void Unregister(string name)
    {
        if (_byName.Remove(name, out var e)) UnregisterHotKey(_window.Handle, e.Id);
    }

    public void Dispose()
    {
        foreach (var e in _byName.Values) UnregisterHotKey(_window.Handle, e.Id);
        _byName.Clear();
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
