using System.Runtime.InteropServices;

namespace Deskify.Desktop;

internal static class AudioLevel
{
    private static IAudioMeterInformation? _meter;
    private static DateTime _retryAt;

    public static float Peak()
    {
        if (_meter is null && DateTime.Now >= _retryAt) Open();
        if (_meter is null) return 0;
        try
        {
            return _meter.GetPeakValue(out var peak) == 0 ? Math.Clamp(peak, 0, 1) : 0;
        }
        catch
        {
            _meter = null;
            return 0;
        }
    }

    private static void Open()
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (enumerator.GetDefaultAudioEndpoint(0  , 1  , out var device) != 0 || device is null) throw new InvalidOperationException();
            var iid = typeof(IAudioMeterInformation).GUID;
            if (device.Activate(ref iid, 1  , IntPtr.Zero, out var o) != 0) throw new InvalidOperationException();
            _meter = (IAudioMeterInformation)o;
            Deskify.Core.Logging.Log.Info("Media", "Output level meter opened.");
        }
        catch (Exception ex)
        {
            Deskify.Core.Logging.Log.Warn("Media", "Output level meter not available.", ex);
            _meter = null;
            _retryAt = DateTime.Now.AddSeconds(5);
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorCom;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }
}
