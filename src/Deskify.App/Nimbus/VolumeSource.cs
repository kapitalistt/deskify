using System.Runtime.InteropServices;
using Deskify.Core.Logging;

namespace Deskify.Nimbus;

internal sealed class VolumeSource : IDisposable
{
    private IMMDeviceEnumerator? _enumerator;
    private IAudioEndpointVolume? _volume;
    private Callback? _callback;
    private string? _deviceId;
    private DateTime _checkedAt;

    public event Action? Changed;

    public VolumeNow? Read()
    {
        try
        {
            if (DateTime.UtcNow - _checkedAt > TimeSpan.FromSeconds(5)) Reopen();
            if (_volume is null) return null;
            _volume.GetMasterVolumeLevelScalar(out var level);
            _volume.GetMute(out var muted);
            return new VolumeNow(Math.Clamp(level, 0, 1), muted);
        }
        catch (COMException) { Close(); return null; }
        catch (InvalidCastException) { Close(); return null; }
    }

    public void ToggleMute()
    {
        try
        {
            if (_volume is null) return;
            _volume.GetMute(out var muted);
            var ctx = Guid.Empty;
            _volume.SetMute(!muted, ref ctx);
        }
        catch (COMException ex) { Log.Warn("Nimbus", "Could not change mute.", ex); }
    }

    private void Reopen()
    {
        _checkedAt = DateTime.UtcNow;
        try
        {
            _enumerator ??= (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (_enumerator.GetDefaultAudioEndpoint(0  , 1  , out var device) != 0 || device is null) { Close(); return; }
            device.GetId(out var idPtr);
            var id = Marshal.PtrToStringUni(idPtr);
            Marshal.FreeCoTaskMem(idPtr);
            if (id == _deviceId && _volume is not null) return;
            Close();
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 1, IntPtr.Zero, out var o) != 0) return;
            _volume = (IAudioEndpointVolume)o;
            _callback = new Callback(this);
            _volume.RegisterControlChangeNotify(_callback);
            _deviceId = id;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Log.Warn("Nimbus", "Output volume is not available.", ex);
            Close();
        }
    }

    private void Close()
    {
        try { if (_volume is not null && _callback is not null) _volume.UnregisterControlChangeNotify(_callback); }
        catch (COMException) {  }
        _volume = null;
        _callback = null;
        _deviceId = null;
    }

    public void Dispose() => Close();

    [ComVisible(true)]
    private sealed class Callback(VolumeSource owner) : IAudioEndpointVolumeCallback
    {
        public int OnNotify(IntPtr data)
        {
            owner.Changed?.Invoke();
            return 0;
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
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId(out IntPtr id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolumeCallback
    {
        [PreserveSig] int OnNotify(IntPtr data);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
        void UnregisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float db, ref Guid ctx);
        void SetMasterVolumeLevelScalar(float level, ref Guid ctx);
        void GetMasterVolumeLevel(out float db);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float db, ref Guid ctx);
        void SetChannelVolumeLevelScalar(uint channel, float level, ref Guid ctx);
        void GetChannelVolumeLevel(uint channel, out float db);
        void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
