using Microsoft.Win32;

namespace Deskify.Core.Platform;

public static class WindowsVersion
{
    public static int Build { get; } = Environment.OSVersion.Version.Build;
    public static bool IsWindows11 => Build >= 22000;
    public static bool IsSupported => Build >= 17763;

    public static int Ubr
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return key?.GetValue("UBR") is int i ? i : 0;
        }
    }

    public static string DisplayVersion
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return key?.GetValue("DisplayVersion") as string ?? key?.GetValue("ReleaseId") as string ?? "";
        }
    }

    public static string FriendlyName =>
        $"Windows {(IsWindows11 ? "11" : "10")} {DisplayVersion} (build {Build}.{Ubr})".Replace("  ", " ");
}
