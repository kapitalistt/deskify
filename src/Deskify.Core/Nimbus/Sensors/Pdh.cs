using System.Runtime.InteropServices;

namespace Deskify.Core.Nimbus.Sensors;

public sealed class PdhCounter : IDisposable
{
    private IntPtr _query, _counter;
    public string Path { get; }
    public bool Ok { get; }

    public PdhCounter(string path)
    {
        Path = path;
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) return;
        if (PdhAddEnglishCounter(_query, path, IntPtr.Zero, out _counter) != 0)
        {
            PdhCloseQuery(_query);
            _query = IntPtr.Zero;
            return;
        }
        PdhCollectQueryData(_query);
        Ok = true;
    }

    public Dictionary<string, double> Read()
    {
        var result = new Dictionary<string, double>();
        if (!Ok || PdhCollectQueryData(_query) != 0) return result;
        uint size = 0, count;
        var status = PdhGetFormattedCounterArray(_counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out count, IntPtr.Zero);
        if (status != PDH_MORE_DATA || size == 0) return result;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(_counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out count, buffer) != 0) return result;
            var item = Marshal.SizeOf<PdhItem>();
            for (int i = 0; i < count; i++)
            {
                var it = Marshal.PtrToStructure<PdhItem>(buffer + i * item);
                if (it.CStatus is 0 or 1)
                    result[Marshal.PtrToStringUni(it.Name) ?? ""] = it.Value;
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return result;
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }

    private const uint PDH_FMT_DOUBLE = 0x00000200, PDH_FMT_NOCAP100 = 0x00008000;
    private const int PDH_MORE_DATA = unchecked((int)0x800007D2);

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhItem
    {
        public IntPtr Name;
        public uint CStatus;
        private uint _pad;
        public double Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")]
    private static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
    [DllImport("pdh.dll")]
    private static extern int PdhCloseQuery(IntPtr query);
}
