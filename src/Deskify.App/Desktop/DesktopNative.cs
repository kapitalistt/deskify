using System.Runtime.InteropServices;

namespace Deskify.Desktop;

internal static partial class DesktopNative
{
    private const uint WM_WINDOWPOSCHANGING = 0x0046;
    private const uint SWP_NOZORDER = 0x0004, SWP_NOMOVE = 0x0002, SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010;
    private static readonly IntPtr HWND_BOTTOM = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

    private delegate IntPtr SubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);
    private static readonly SubclassProc KeepAtBottomProc = KeepAtBottom;

    public static void PinToBottom(IntPtr hwnd)
    {
        SetWindowSubclass(hwnd, KeepAtBottomProc, 0xD35C, UIntPtr.Zero);
        SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private static readonly HashSet<IntPtr> Raised = [];
    private static readonly IntPtr HWND_TOPMOST = -1, HWND_NOTOPMOST = -2;

    public static void SetRaised(IntPtr hwnd, bool raised)
    {
        if (raised)
        {
            Raised.Add(hwnd);
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
        else if (Raised.Remove(hwnd) && !OnTop.Contains(hwnd))
        {
            SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }

    public static void Forget(IntPtr hwnd) { Raised.Remove(hwnd); OnTop.Remove(hwnd); }

    private static readonly HashSet<IntPtr> OnTop = [];

    public static void SetAlwaysOnTop(IntPtr hwnd, bool on)
    {
        if (on)
        {
            OnTop.Add(hwnd);
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
        else if (OnTop.Remove(hwnd) && !Raised.Contains(hwnd))
        {
            SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }

    public static void MakeBorderlessTransparent(IntPtr hwnd)
    {
        var style = GetWindowLongPtr(hwnd, GWL_STYLE);
        style &= ~(WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_BORDER | WS_DLGFRAME);
        style |= WS_POPUP;
        SetWindowLongPtr(hwnd, GWL_STYLE, style);
        var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        ex &= ~(WS_EX_APPWINDOW | WS_EX_WINDOWEDGE | WS_EX_CLIENTEDGE | WS_EX_DLGMODALFRAME | WS_EX_STATICEDGE);
        ex |= WS_EX_TOOLWINDOW;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, ex);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

        int doNotRound = 1, ncDisabled = 1;
        uint noBorder = 0xFFFFFFFE;
        _ = DwmSetWindowAttribute(hwnd, 33  , ref doNotRound, sizeof(int));
        _ = DwmSetWindowAttribute(hwnd, 2  , ref ncDisabled, sizeof(int));
        _ = DwmSetWindowAttribute(hwnd, 34  , ref noBorder, sizeof(uint));

        var empty = CreateRectRgn(-2, -2, -1, -1);
        var blur = new DwmBlurBehind { dwFlags = 0x1 | 0x2  , fEnable = true, hRgnBlur = empty };
        _ = DwmEnableBlurBehindWindow(hwnd, ref blur);
        DeleteObject(empty);
    }

    private static IntPtr KeepAtBottom(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        if (msg == WM_WINDOWPOSCHANGING && lParam != IntPtr.Zero && !Raised.Contains(hWnd) && !OnTop.Contains(hWnd))
        {
            var pos = Marshal.PtrToStructure<WindowPos>(lParam);
            pos.hwndInsertAfter = HWND_BOTTOM;
            pos.flags &= ~SWP_NOZORDER;
            Marshal.StructureToPtr(pos, lParam, false);
        }
        return DefSubclassProc(hWnd, msg, wParam, lParam);
    }

    public static void SetRoundedRegion(IntPtr hwnd, int width, int height, int radius)
    {
        var rgn = CreateRoundRectRgn(0, 0, width + 1, height + 1, radius * 2, radius * 2);
        if (SetWindowRgn(hwnd, rgn, true) == 0) DeleteObject(rgn);
    }

    public static void ClearRegion(IntPtr hwnd) => SetWindowRgn(hwnd, IntPtr.Zero, true);

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc proc, uint id, UIntPtr data);
    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr rgn, bool redraw);

    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const long WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_SYSMENU = 0x00080000, WS_MINIMIZEBOX = 0x00020000,
        WS_MAXIMIZEBOX = 0x00010000, WS_BORDER = 0x00800000, WS_DLGFRAME = 0x00400000, WS_POPUP = unchecked((int)0x80000000);
    private const long WS_EX_APPWINDOW = 0x00040000, WS_EX_WINDOWEDGE = 0x100, WS_EX_CLIENTEDGE = 0x200, WS_EX_DLGMODALFRAME = 0x1,
        WS_EX_STATICEDGE = 0x20000, WS_EX_TOOLWINDOW = 0x80;

    [StructLayout(LayoutKind.Sequential)]
    private struct DwmBlurBehind { public uint dwFlags; [MarshalAs(UnmanagedType.Bool)] public bool fEnable; public IntPtr hRgnBlur; [MarshalAs(UnmanagedType.Bool)] public bool fTransitionOnMaximized; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern long GetWindowLongPtr(IntPtr hWnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern long SetWindowLongPtr(IntPtr hWnd, int index, long value);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref uint value, int size);
    [DllImport("dwmapi.dll")]
    private static extern int DwmEnableBlurBehindWindow(IntPtr hwnd, ref DwmBlurBehind blur);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);
}

internal sealed class DesktopWatcher : IDisposable
{
    private readonly WinEventProc _proc;
    private readonly IntPtr _hook;
    private readonly Func<IntPtr, bool> _isOwn;
    private bool _front;

    public DesktopWatcher(Func<IntPtr, bool> isOwn)
    {
        _isOwn = isOwn;
        _proc = OnEvent;
        _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, 0  );
    }

    public bool DesktopInFront => _front;
    public event EventHandler<bool>? Changed;

    private void OnEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd == IntPtr.Zero || _isOwn(hwnd)) return;
        var cls = ClassOf(hwnd);
        if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland") return;
        var front = cls is "Progman" or "WorkerW";
        if (front == _front) return;
        _front = front;
        Changed?.Invoke(this, front);
    }

    private static string ClassOf(IntPtr hwnd)
    {
        var sb = new System.Text.StringBuilder(64);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
    }

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);
}
