using System.Runtime.InteropServices;

namespace Deskify.Core.Desktop;

public sealed class SystemStats
{
    private ulong _idle, _kernel, _user;

    public double CpuPercent { get; private set; }
    public double MemoryPercent { get; private set; }
    public ulong MemoryUsedBytes { get; private set; }
    public ulong MemoryTotalBytes { get; private set; }

    public void Sample()
    {
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong i = idle.Value, k = kernel.Value, u = user.Value;
            if (_kernel != 0)
            {
                var total = (k - _kernel) + (u - _user);
                var busy = total - (i - _idle);
                CpuPercent = total == 0 ? 0 : Math.Clamp(100.0 * busy / total, 0, 100);
            }
            (_idle, _kernel, _user) = (i, k, u);
        }
        var mem = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            MemoryTotalBytes = mem.TotalPhys;
            MemoryUsedBytes = mem.TotalPhys - mem.AvailPhys;
            MemoryPercent = mem.TotalPhys == 0 ? 0 : 100.0 * MemoryUsedBytes / mem.TotalPhys;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime { public uint Low, High; public readonly ulong Value => ((ulong)High << 32) | Low; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
