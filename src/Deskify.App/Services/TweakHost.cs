using System.ComponentModel;
using System.Diagnostics;
using Deskify.Core;
using Deskify.Core.Logging;
using Deskify.Core.Tweaks;
using Deskify.Core.Tweaks.Windhawk;

namespace Deskify.Services;

public static class TweakHost
{
    public const string HelperSwitch = "--apply-windhawk";

    public static ITweakBackend CreateBackend() =>
        new WindhawkBackend(RunElevatedAsync, Path.Combine(AppPaths.Root, "tmp"), AppPaths.BackupsDir);

    private static async Task<int?> RunElevatedAsync(string planFile, string resultFile)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(AppInfo.ExePath, $"{HelperSwitch} \"{planFile}\" \"{resultFile}\"")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (p is null) return -1;
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Log.Info("Tweaks", "Administrator prompt declined.");
            return null;
        }
    }

    public static void OpenWindhawk()
    {
        var exe = (App.Current?.Tweaks as WindhawkBackend)?.Install?.ExePath;
        if (exe is null || !File.Exists(exe)) return;
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn("Tweaks", "Could not open Windhawk.", ex); }
    }
}
