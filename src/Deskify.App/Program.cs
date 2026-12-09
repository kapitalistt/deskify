using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Deskify;

public static class Program
{
    private const string InstanceKey = "Deskify.Main";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == Services.TweakHost.HelperSwitch)
            return Deskify.Core.Tweaks.Windhawk.WindhawkBackend.RunHelper(args[1], args[2]);

        WinRT.ComWrappersSupport.InitializeComWrappers();

        var key = AppInstance.FindOrRegisterForKey(InstanceKey);
        if (!key.IsCurrent)
        {
            RedirectActivationTo(AppInstance.GetCurrent().GetActivatedEventArgs(), key);
            return 0;
        }

        key.Activated += (_, _) => App.Current?.OnSecondInstance();

        Application.Start(_p =>
        {
            var ctx = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(ctx);
            _ = new App(args);
        });
        return 0;
    }

    private static void RedirectActivationTo(AppActivationArguments args, AppInstance target)
    {
        var done = CreateEvent(IntPtr.Zero, true, false, null);
        Task.Run(() =>
        {
            try { target.RedirectActivationToAsync(args).AsTask().Wait(); }
            finally { SetEvent(done); }
        });
        _ = CoWaitForMultipleObjects(0, 0xFFFFFFFF, 1, [done], out _);
        CloseHandle(done);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateEvent(IntPtr attrs, bool manualReset, bool initialState, string? name);
    [DllImport("kernel32.dll")]
    private static extern bool SetEvent(IntPtr handle);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
    [DllImport("ole32.dll")]
    private static extern uint CoWaitForMultipleObjects(uint flags, uint timeout, uint count, IntPtr[] handles, out uint index);
}
