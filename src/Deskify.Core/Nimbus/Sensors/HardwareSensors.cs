using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Deskify.Core.Logging;

namespace Deskify.Core.Nimbus.Sensors;

public sealed class GpuLoad : IDisposable
{
    private readonly PdhCounter _engines = new(@"\GPU Engine(*)\Utilization Percentage");
    private readonly PdhCounter _memory = new(@"\GPU Adapter Memory(*)\Dedicated Usage");

    public bool Ok => _engines.Ok;

    public double? Percent()
    {
        var values = _engines.Read();
        if (values.Count == 0) return null;
        return Math.Clamp(Busiest(values), 0, 100);
    }

    public static double Busiest(IReadOnlyDictionary<string, double> instances)
    {
        var perEngine = new Dictionary<string, double>();
        foreach (var (name, v) in instances)
        {
            var i = name.IndexOf("luid_", StringComparison.Ordinal);
            var key = i >= 0 ? name[i..] : name;
            perEngine[key] = perEngine.GetValueOrDefault(key) + v;
        }
        return perEngine.Count == 0 ? 0 : perEngine.Values.Max();
    }

    public double? MemoryUsed()
    {
        var v = _memory.Read();
        return v.Count == 0 ? null : v.Values.Max();
    }

    public void Dispose() { _engines.Dispose(); _memory.Dispose(); }
}

public sealed class Nvml : IDisposable
{
    private readonly IntPtr _device;
    public bool Ok { get; }
    public string Name { get; } = "";

    public Nvml()
    {
        try
        {
            if (!NativeLibrary.TryLoad("nvml.dll", out _) &&
                !NativeLibrary.TryLoad(@"C:\Program Files\NVIDIA Corporation\NVSMI\nvml.dll", out _))
                return;
            if (nvmlInit_v2() != 0 || nvmlDeviceGetHandleByIndex_v2(0, out _device) != 0) return;
            var sb = new byte[96];
            if (nvmlDeviceGetName(_device, sb, (uint)sb.Length) == 0)
                Name = System.Text.Encoding.UTF8.GetString(sb).TrimEnd('\0');
            Ok = true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            Ok = false;
        }
    }

    public double? Temperature() => Ok && nvmlDeviceGetTemperature(_device, 0, out var t) == 0 ? t : null;

    public (double Used, double Total)? Memory()
    {
        if (!Ok || nvmlDeviceGetMemoryInfo(_device, out var m) != 0 || m.Total == 0) return null;
        return (m.Used, m.Total);
    }

    public void Dispose()
    {
        if (Ok) try { nvmlShutdown(); } catch {  }
    }

    [StructLayout(LayoutKind.Sequential)] private struct MemInfo { public ulong Total, Free, Used; }
    [DllImport("nvml.dll")] private static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] private static extern int nvmlShutdown();
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetName(IntPtr device, byte[] name, uint length);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out MemInfo memory);
}

public sealed class CpuTemperature : IDisposable
{
    private readonly PdhCounter _zones = new(@"\Thermal Zone Information(*)\High Precision Temperature");
    private readonly Dictionary<string, (double Min, double Max)> _seen = [];
    private readonly DateTime _start = DateTime.UtcNow;
    private DateTime _nextMonitorTry = DateTime.MinValue;
    private string? _monitorNs;

    public string? Source { get; private set; }

    public double? Read()
    {
        if (ReadMonitorApp() is { } exact) return exact;
        var values = _zones.Read();
        var celsius = new Dictionary<string, double>();
        foreach (var (zone, tenthsKelvin) in values)
        {
            var c = tenthsKelvin / 10.0 - 273.15;
            if (c is <= 5 or >= 125) continue;
            celsius[zone] = c;
            _seen[zone] = _seen.TryGetValue(zone, out var r) ? (Math.Min(r.Min, c), Math.Max(r.Max, c)) : (c, c);
        }
        Source = celsius.Count > 0 ? "Windows thermal zones" : null;
        return Pick(celsius, _seen, DateTime.UtcNow - _start);
    }

    private double? ReadMonitorApp()
    {
        if (_monitorNs is null && DateTime.UtcNow < _nextMonitorTry) return null;
        foreach (var ns in _monitorNs is { } known ? new[] { known } : new[] { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" })
        {
            try
            {
                using var search = new System.Management.ManagementObjectSearcher(ns, "SELECT Name, Value, Identifier FROM Sensor WHERE SensorType='Temperature'");
                var cpu = new List<(string Name, double Value)>();
                foreach (var o in search.Get())
                    using (o)
                        if ((o["Identifier"]?.ToString() ?? "").Contains("cpu", StringComparison.OrdinalIgnoreCase) && o["Value"] is { } v)
                            cpu.Add((o["Name"]?.ToString() ?? "", Convert.ToDouble(v)));
                if (cpu.Count == 0) continue;
                _monitorNs = ns;
                Source = ns.EndsWith("LibreHardwareMonitor") ? "LibreHardwareMonitor" : "OpenHardwareMonitor";
                return PickMonitor(cpu);
            }
            catch (Exception ex) when (ex is System.Management.ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidCastException or FormatException)
            {
                if (_monitorNs == ns) _monitorNs = null;
            }
        }
        _monitorNs = null;
        _nextMonitorTry = DateTime.UtcNow.AddSeconds(30);
        return null;
    }

    public static double? PickMonitor(IReadOnlyList<(string Name, double Value)> cpu)
    {
        if (cpu.Count == 0) return null;
        foreach (var pref in new[] { "CPU Package", "Core (Tctl/Tdie)", "Core Max", "Core Average" })
            foreach (var (name, v) in cpu)
                if (name == pref) return v;
        return cpu.Max(c => c.Value);
    }

    public static double? Pick(IReadOnlyDictionary<string, double> now, IReadOnlyDictionary<string, (double Min, double Max)> seen, TimeSpan watched)
    {
        if (now.Count == 0) return null;
        var moving = now.Where(z => seen.TryGetValue(z.Key, out var r) && r.Max - r.Min >= 0.5).ToList();
        if (watched >= TimeSpan.FromMinutes(3) && moving.Count > 0) return moving.Max(z => z.Value);
        return now.Values.Max();
    }

    public void Dispose() => _zones.Dispose();
}

public sealed class CpuClock : IDisposable
{
    private readonly PdhCounter _perf = new(@"\Processor Information(_Total)\% Processor Performance");
    private readonly double _baseMhz = ReadBaseMhz();

    public double? Ghz()
    {
        if (_baseMhz <= 0) return null;
        var v = _perf.Read();
        return v.Count == 0 ? null : _baseMhz * v.Values.First() / 100 / 1000;
    }

    private static double ReadBaseMhz()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return key?.GetValue("~MHz") is int mhz ? mhz : 0;
        }
        catch { return 0; }
    }

    public void Dispose() => _perf.Dispose();
}

public sealed class NetworkSpeed
{
    private long _rx, _tx;
    private DateTime _at;
    private DateTime _listedAt;
    private NetworkInterface[] _adapters = [];

    private static readonly string[] Virtual =
        ["Hyper-V", "vEthernet", "Virtual", "VMware", "VirtualBox", "TAP-", "WireGuard", "Wintun", "Loopback", "Npcap", "Bluetooth"];

    public static bool Counts(NetworkInterfaceType type, string description) =>
        type is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp)
        && !Virtual.Any(v => description.Contains(v, StringComparison.OrdinalIgnoreCase));

    public (double Down, double Up)? Read()
    {
        var now = DateTime.UtcNow;
        if (now - _listedAt > TimeSpan.FromSeconds(30))
        {
            _listedAt = now;
            try
            {
                _adapters = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && Counts(n.NetworkInterfaceType, n.Description)).ToArray();
            }
            catch (NetworkInformationException) { _adapters = []; }
        }
        long rx = 0, tx = 0;
        foreach (var a in _adapters)
        {
            try
            {
                var s = a.GetIPStatistics();
                rx += s.BytesReceived;
                tx += s.BytesSent;
            }
            catch (NetworkInformationException) {  }
        }
        (double, double)? result = null;
        var dt = (now - _at).TotalSeconds;
        if (_at != default && dt > 0.05 && rx >= _rx && tx >= _tx) result = ((rx - _rx) / dt, (tx - _tx) / dt);
        (_rx, _tx, _at) = (rx, tx, now);
        return result;
    }
}

public sealed class PingSensor
{
    private readonly Ping _ping = new();
    private IPAddress? _address;
    private string _host = "";
    private DateTime _resolvedAt;

    public async Task<double?> ReadAsync(string host, CancellationToken ct)
    {
        try
        {
            if (host != _host || _address is null || DateTime.UtcNow - _resolvedAt > TimeSpan.FromMinutes(1))
            {
                _host = host;
                _address = IPAddress.TryParse(host, out var ip) ? ip : (await Dns.GetHostAddressesAsync(host, ct)).FirstOrDefault();
                _resolvedAt = DateTime.UtcNow;
            }
            if (_address is null) return null;
            var reply = await _ping.SendPingAsync(_address, TimeSpan.FromSeconds(1), cancellationToken: ct);
            return reply.Status == IPStatus.Success ? Math.Max(1, reply.RoundtripTime) : null;
        }
        catch (Exception ex) when (ex is PingException or System.Net.Sockets.SocketException or ArgumentException)
        {
            _address = null;
            return null;
        }
    }
}

public static class KeyboardLayout
{
    private static readonly Dictionary<int, string> Names = [];

    public static string? Current()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return null;
        var thread = GetWindowThreadProcessId(fg, out _);
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        if (GetGUIThreadInfo(thread, ref info) && info.Focus != IntPtr.Zero)
            thread = GetWindowThreadProcessId(info.Focus, out _);
        var lang = (int)((long)GetKeyboardLayout(thread) & 0xFFFF);
        if (lang == 0) return null;
        if (!Names.TryGetValue(lang, out var name))
        {
            try { name = new System.Globalization.CultureInfo(lang).TwoLetterISOLanguageName.ToUpperInvariant(); }
            catch (System.Globalization.CultureNotFoundException) { name = "??"; }
            Names[lang] = name;
        }
        return name;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int L, T, R, B;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
}

public static class PowerStatus
{
    public sealed record State(double Percent, bool Plugged, TimeSpan? Left);

    public static State? Read()
    {
        if (!GetSystemPowerStatus(out var s) || s.BatteryFlag == 128 || s.BatteryLifePercent == 255) return null;
        TimeSpan? left = s.BatteryLifeTime is > 0 and < 1_000_000 ? TimeSpan.FromSeconds(s.BatteryLifeTime) : null;
        return new(s.BatteryLifePercent, s.ACLineStatus == 1, left);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
}

public static class SystemDrive
{
    public static (double Percent, long Free)? Read()
    {
        try
        {
            var d = new DriveInfo(Environment.GetEnvironmentVariable("SystemDrive") ?? "C:");
            if (!d.IsReady || d.TotalSize == 0) return null;
            return (100.0 * (d.TotalSize - d.TotalFreeSpace) / d.TotalSize, d.TotalFreeSpace);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Warn("Nimbus", "System drive could not be read.", ex);
            return null;
        }
    }
}
