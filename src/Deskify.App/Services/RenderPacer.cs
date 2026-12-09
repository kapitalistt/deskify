using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Deskify.Services;

public sealed class RenderPacer : IDisposable
{
    private readonly IntPtr _timer;
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private double _period = 1 / 60.0;
    private double _next;

    public RenderPacer()
    {
        _timer = CreateWaitableTimerExW(IntPtr.Zero, null, 0x2  , 0x1F0003  );
        if (_timer == IntPtr.Zero) _timer = CreateWaitableTimerExW(IntPtr.Zero, null, 0, 0x1F0003);
    }

    public bool Running { get; private set; }

    public static int ScreenHz
    {
        get
        {
            var mode = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
            return EnumDisplaySettings(null, -1  , ref mode) && mode.dmDisplayFrequency > 1 ? mode.dmDisplayFrequency : 60;
        }
    }

    public void Start(int fps)
    {
        var hz = ScreenHz;
        _period = 1.0 / Math.Clamp(fps <= 0 ? hz : Math.Min(fps, hz), 15, 360);
        _next = _watch.Elapsed.TotalSeconds;
        Running = true;
    }

    public void Stop()
    {
        Running = false;
        CancelWaitableTimer(_timer);
    }

    public void Next()
    {
        if (!Running) return;
        var now = _watch.Elapsed.TotalSeconds;
        _next += _period;
        if (_next < now) _next = now + _period * 0.5;
        Arm();
    }

    private void Arm()
    {
        var wait = Math.Max(0, _next - _watch.Elapsed.TotalSeconds);
        long due = -(long)(wait * 10_000_000);
        if (due == 0) due = -1;
        SetWaitableTimerEx(_timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0);
    }

    public void RunLoop(Action frame)
    {
        var handles = new[] { _timer };
        while (true)
        {
            var r = MsgWaitForMultipleObjectsEx(1, handles, 0xFFFFFFFF, 0x04FF  , 0x4  );
            if (r == 0 && Running) frame();
            while (PeekMessage(out var msg, IntPtr.Zero, 0, 0, 1  ))
            {
                if (msg.message == 0x0012  ) return;
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
    }

    public void Dispose() => CloseHandle(_timer);

    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWaitableTimerExW(IntPtr attrs, string? name, uint flags, uint access);
    [DllImport("kernel32.dll")] private static extern bool SetWaitableTimerEx(IntPtr timer, ref long due, int period, IntPtr completion, IntPtr arg, IntPtr wakeContext, uint tolerableDelay);
    [DllImport("kernel32.dll")] private static extern bool CancelWaitableTimer(IntPtr timer);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll")] private static extern uint MsgWaitForMultipleObjectsEx(uint count, IntPtr[] handles, uint ms, uint wake, uint flags);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG msg, IntPtr h, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string? device, int mode, ref DEVMODE dm);
}
