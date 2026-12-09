using System.Runtime.InteropServices;
using Deskify.Core.Logging;
using Deskify.Core.Platform;

namespace Deskify.Shell;

public sealed class TrayIcon : IDisposable
{
    private const string Src = "Tray";
    private const int WM_APP_TRAY = 0x8000 + 1;
    private const int WM_LBUTTONUP = 0x0202, WM_RBUTTONUP = 0x0205, WM_CONTEXTMENU = 0x007B;
    private const int NIN_SELECT = 0x0400, NIN_KEYSELECT = 0x0401;
    private const uint NIM_ADD = 0, NIM_DELETE = 2, NIM_SETVERSION = 4;
    private const uint NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_SHOWTIP = 0x80;
    private const uint MENU_OPEN = 1, MENU_EXIT = 2, MENU_EXTRA = 100;

    private readonly string _tooltip;
    private readonly IntPtr _icon;
    private readonly MessageWindow _window;
    private readonly uint _taskbarCreatedMsg;
    private bool _added, _disposed;

    public Action? OpenRequested { get; init; }
    public Action? ExitRequested { get; init; }
    public Func<IEnumerable<(string Text, bool Checked, Action Run)>>? ExtraItems { get; init; }

    public TrayIcon(string tooltip, string iconPath, MessageWindow window)
    {
        _tooltip = tooltip;
        _window = window;
        _icon = LoadImage(IntPtr.Zero, iconPath, 1  , GetSystemMetrics(49), GetSystemMetrics(50), 0x10  );
        if (_icon == IntPtr.Zero) Log.Warn(Src, $"Could not load tray icon from {iconPath}.");
        _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
        _window.AddHandler(OnMessage);
    }

    public void Show()
    {
        var data = CreateData(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        _added = Shell_NotifyIcon(NIM_ADD, ref data);
        if (!_added) { Log.Warn(Src, "Shell_NotifyIcon(NIM_ADD) failed."); return; }
        data.uVersion = 4;
        Shell_NotifyIcon(NIM_SETVERSION, ref data);
    }

    public void ShowBalloon(string title, string text)
    {
        if (!_added) return;
        var data = CreateData(0x10  );
        data.szInfoTitle = title.Length > 63 ? title[..63] : title;
        data.szInfo = text.Length > 255 ? text[..255] : text;
        data.dwInfoFlags = 0x2  | 0x80  ;
        if (!Shell_NotifyIcon(1  , ref data)) Log.Warn(Src, "Could not show a notification.");
    }

    public static void SetMenuTheme(bool dark)
    {
        if (WindowsVersion.Build < 18362) return;
        try
        {
            SetPreferredAppMode(dark ? 2  : 3  );
            FlushMenuThemes();
        }
        catch (Exception ex) { Log.Debug(Src, "Menu theming not available: " + ex.Message); }
    }

    private NOTIFYICONDATA CreateData(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
        hWnd = _window.Handle,
        uID = 1,
        uFlags = flags,
        uCallbackMessage = WM_APP_TRAY,
        hIcon = _icon,
        szTip = _tooltip,
    };

    private bool OnMessage(uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_APP_TRAY)
        {
            switch ((int)(lParam.ToInt64() & 0xFFFF))
            {
                case WM_LBUTTONUP or NIN_SELECT or NIN_KEYSELECT: OpenRequested?.Invoke(); break;
                case WM_RBUTTONUP or WM_CONTEXTMENU: ShowMenu(); break;
            }
            return true;
        }
        if (_taskbarCreatedMsg != 0 && msg == _taskbarCreatedMsg)
        {
            Log.Info(Src, "Explorer restarted; re-adding tray icon.");
            Show();
            return true;
        }
        return false;
    }

    private void ShowMenu()
    {
        var menu = CreatePopupMenu();
        AppendMenu(menu, 0, MENU_OPEN, "Open Deskify");
        var extra = ExtraItems?.Invoke().ToList() ?? [];
        if (extra.Count > 0) AppendMenu(menu, 0x800  , 0, null);
        for (int i = 0; i < extra.Count; i++) AppendMenu(menu, extra[i].Checked ? 0x8u  : 0, MENU_EXTRA + (uint)i, extra[i].Text);
        AppendMenu(menu, 0x800  , 0, null);
        AppendMenu(menu, 0, MENU_EXIT, "Exit");
        SetMenuDefaultItem(menu, MENU_OPEN, 0);
        GetCursorPos(out var pt);
        SetForegroundWindow(_window.Handle);
        var cmd = TrackPopupMenuEx(menu, 0x0100  | 0x0002  , pt.X, pt.Y, _window.Handle, IntPtr.Zero);
        DestroyMenu(menu);
        if (cmd == MENU_OPEN) OpenRequested?.Invoke();
        else if (cmd == MENU_EXIT) ExitRequested?.Invoke();
        else if (cmd >= MENU_EXTRA && cmd - MENU_EXTRA < extra.Count) extra[(int)(cmd - MENU_EXTRA)].Run();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_added)
        {
            var data = CreateData(0);
            Shell_NotifyIcon(NIM_DELETE, ref data);
        }
        if (_icon != IntPtr.Zero) DestroyIcon(_icon);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID, uFlags, uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(uint msg, ref NOTIFYICONDATA data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadImage(IntPtr inst, string name, uint type, int cx, int cy, uint load);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, uint flags, uint id, string? text);
    [DllImport("user32.dll")] private static extern bool SetMenuDefaultItem(IntPtr menu, uint item, uint byPos);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("uxtheme.dll", EntryPoint = "#135")] private static extern int SetPreferredAppMode(int mode);
    [DllImport("uxtheme.dll", EntryPoint = "#136")] private static extern void FlushMenuThemes();
}
