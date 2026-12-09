using System.Runtime.InteropServices;

namespace Deskify.Shell;

internal static partial class Native
{
    [LibraryImport("user32.dll")]
    internal static partial uint GetDpiForWindow(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetForegroundWindow(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ShowWindow(IntPtr hwnd, int cmd);

    internal const int SW_RESTORE = 9;

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref uint value, int size);

    internal static void RemoveAccentBorder(IntPtr hwnd)
    {
        if (Environment.OSVersion.Version.Build < 22000) return;
        uint none = 0xFFFFFFFE;
        _ = DwmSetWindowAttribute(hwnd, 34  , ref none, sizeof(uint));
    }

    internal static void ForceForeground(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        SetForegroundWindow(hwnd);
    }
}
