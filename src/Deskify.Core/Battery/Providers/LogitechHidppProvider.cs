using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Deskify.Core.Logging;
using Microsoft.Win32.SafeHandles;
using Windows.Devices.Enumeration;

namespace Deskify.Core.Battery.Providers;

public sealed class LogitechHidppProvider : IBatteryProvider, IBatteryWatcher
{
    private const string Src = "Logitech";
    private const ushort LogitechVid = 0x046D;
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan EmptySlotRecheck = TimeSpan.FromMinutes(5);
    private readonly HashSet<string> _known = [];
    private readonly Dictionary<string, DateTime> _empty = [];
    private readonly HashSet<string> _logged = [];
    private bool Once(string key) { lock (_logged) return _logged.Add(key); }
    private readonly ConcurrentDictionary<(string Path, byte Slot), byte[]> _watched = new();
    private CancellationTokenSource? _watch;
    private DateTime _lastEventLog;

    public event EventHandler? Changed;

    public string Name => "Logitech (HID++)";

    public async Task<IReadOnlyList<BatteryDevice>> ReadAsync(CancellationToken ct)
    {
        var result = new List<BatteryDevice>();
        foreach (var (path, pid) in await FindInterfacesAsync(ct))
        {
            try
            {
                using var dev = Open(path);
                if (dev is null) continue;
                byte[] slots = Hidpp.IsReceiver(pid) ? [1, 2, 3, 4, 5, 6] : [Hidpp.Direct];
                foreach (var slot in slots)
                {
                    ct.ThrowIfCancellationRequested();
                    var key = $"{path}|{slot}";
                    if (!_known.Contains(key) && _empty.TryGetValue(key, out var at) && DateTime.Now - at < EmptySlotRecheck) continue;
                    if (await ReadDeviceAsync(dev, path, pid, slot, ct) is { } d)
                    {
                        result.Add(d);
                        _known.Add(key);
                        _empty.Remove(key);
                    }
                    else if (!_known.Contains(key)) _empty[key] = DateTime.Now;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                if (Once(path)) Log.Warn(Src, $"Could not read {path}.", ex);
            }
        }
        return result;
    }

    private async Task<BatteryDevice?> ReadDeviceAsync(FileStream dev, string path, ushort pid, byte slot, CancellationToken ct)
    {
        (int? Level, ChargeState State)? battery = null;
        byte batteryIndex = 0;
        foreach (var feature in new[] { Hidpp.UnifiedBattery, Hidpp.BatteryStatus, Hidpp.BatteryVoltage })
        {
            var index = await FeatureIndexAsync(dev, slot, feature, ct);
            if (index is null) return null;
            if (index == 0) continue;
            var function = feature == Hidpp.UnifiedBattery ? (byte)1 : (byte)0;
            var p = await CallAsync(dev, slot, index.Value, function, [], ct);
            if (p is null) continue;
            batteryIndex = index.Value;
            battery = feature switch
            {
                Hidpp.UnifiedBattery => Hidpp.ParseUnified(p),
                Hidpp.BatteryStatus => Hidpp.ParseStatus(p),
                _ => Hidpp.ParseVoltage(p),
            };
            break;
        }
        if (battery is not { } b) return null;

        if (!_watched.ContainsKey((path, slot)))
        {
            var wireless = await FeatureIndexAsync(dev, slot, Hidpp.WirelessStatus, ct) ?? 0;
            _watched[(path, slot)] = wireless > 0 ? [batteryIndex, wireless] : [batteryIndex];
        }

        var (name, kind) = await NameAsync(dev, slot, ct);
        name ??= "Logitech device";
        if (kind == DeviceKind.Other) kind = DeviceKinds.Guess(name);
        var id = $"logi:{pid:x4}:{slot}:{name.ToLowerInvariant()}";
        if (Once(id)) Log.Info(Src, $"Found {name} ({kind}) on {(slot == Hidpp.Direct ? "cable" : $"receiver {pid:x4} slot {slot}")}: {b.Level}% {b.State}.");
        return new BatteryDevice(id, name, kind, b.Level, b.State, true, Name, DateTime.Now);
    }

    private static async Task<(string? Name, DeviceKind Kind)> NameAsync(FileStream dev, byte slot, CancellationToken ct)
    {
        var index = await FeatureIndexAsync(dev, slot, Hidpp.DeviceName, ct);
        if (index is not > 0) return (null, DeviceKind.Other);
        var kind = DeviceKind.Other;
        if (await CallAsync(dev, slot, index.Value, 2, [], ct) is { } t) kind = Hidpp.KindOf(t[0]);
        if (await CallAsync(dev, slot, index.Value, 0, [], ct) is not { } c || c[0] == 0) return (null, kind);
        var length = c[0];
        var chars = new List<byte>();
        while (chars.Count < length)
        {
            var part = await CallAsync(dev, slot, index.Value, 1, [(byte)chars.Count], ct);
            if (part is null) break;
            var take = Math.Min(length - chars.Count, part.Length);
            var before = chars.Count;
            for (var i = 0; i < take && part[i] != 0; i++) chars.Add(part[i]);
            if (chars.Count == before) break;
        }
        var name = System.Text.Encoding.UTF8.GetString(chars.ToArray()).Trim();
        return (name.Length > 0 ? name : null, kind);
    }

    private static async Task<byte?> FeatureIndexAsync(FileStream dev, byte slot, ushort feature, CancellationToken ct)
    {
        var p = await ExchangeAsync(dev, slot, 0, 0, Hidpp.GetFeature(slot, feature), ct);
        return p switch
        {
            null => null,
            { Length: 0 } => 0,
            _ => p[0],
        };
    }

    private static async Task<byte[]?> CallAsync(FileStream dev, byte slot, byte index, byte function, byte[] args, CancellationToken ct)
    {
        var p = await ExchangeAsync(dev, slot, index, function, Hidpp.Request(slot, index, function, args), ct);
        return p is { Length: > 0 } ? p : null;
    }

    private static async Task<byte[]?> ExchangeAsync(FileStream dev, byte slot, byte index, byte function, byte[] request, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ReplyTimeout);
        try
        {
            await dev.WriteAsync(request, timeout.Token);
            var buffer = new byte[Hidpp.LongLength];
            while (true)
            {
                var n = await dev.ReadAsync(buffer, timeout.Token);
                if (n <= 0) return null;
                switch (Hidpp.Classify(buffer.AsSpan(0, n), slot, index, function))
                {
                    case Hidpp.Reply.Answer: return buffer[4..n];
                    case Hidpp.Reply.Error: return [];
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (IOException) { return null; }
    }


    public void StartWatching()
    {
        StopWatching();
        var cts = _watch = new CancellationTokenSource();
        _ = Task.Run(() => WatchAsync(cts.Token));
    }

    public void StopWatching()
    {
        _watch?.Cancel();
        _watch = null;
    }

    private async Task WatchAsync(CancellationToken ct)
    {
        var listeners = new Dictionary<string, Task>();
        while (!ct.IsCancellationRequested)
        {
            try
            {
                foreach (var (path, pid) in await FindInterfacesAsync(ct))
                    if (!listeners.TryGetValue(path, out var t) || t.IsCompleted)
                        listeners[path] = Task.Run(() => ListenAsync(path, pid, ct), ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { if (Once("watch")) Log.Warn(Src, "Could not look for Logitech receivers to listen to.", ex); }
            try { await Task.Delay(TimeSpan.FromMinutes(1), ct); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task ListenAsync(string path, ushort pid, CancellationToken ct)
    {
        using var dev = Open(path);
        if (dev is null) return;
        if (Once("listen:" + path)) Log.Info(Src, $"Listening to {(Hidpp.IsReceiver(pid) ? "receiver" : "device")} {pid:x4} for battery changes.");
        var buffer = new byte[Hidpp.LongLength];
        while (!ct.IsCancellationRequested)
        {
            int n;
            try { n = await dev.ReadAsync(buffer, ct); }
            catch (OperationCanceledException) { return; }
            catch (IOException) { return; }
            if (n <= 0) return;
            if (Hidpp.Event(buffer.AsSpan(0, n)) is not { } e) continue;
            if (!_watched.TryGetValue((path, e.Device), out var indexes) || !indexes.Contains(e.FeatureIndex)) continue;
            if (DateTime.Now - _lastEventLog > TimeSpan.FromMinutes(10))
            {
                _lastEventLog = DateTime.Now;
                Log.Info(Src, $"Device in slot {e.Device} reported a battery or connection change; refreshing now.");
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }


    private static async Task<List<(string Path, ushort Pid)>> FindInterfacesAsync(CancellationToken ct)
    {
        const string selector =
            "System.Devices.InterfaceClassGuid:=\"{4D1E55B2-F16F-11CF-88CB-001111000030}\" AND " +
            "System.Devices.InterfaceEnabled:=System.StructuredQueryType.Boolean#True AND " +
            "System.DeviceInterface.Hid.UsagePage:=65280 AND System.DeviceInterface.Hid.UsageId:=2 AND " +
            "System.DeviceInterface.Hid.VendorId:=1133";
        var found = await DeviceInformation.FindAllAsync(selector, ["System.DeviceInterface.Hid.ProductId"]).AsTask(ct);
        var list = new List<(string, ushort)>();
        foreach (var d in found)
        {
            var pid = d.Properties.TryGetValue("System.DeviceInterface.Hid.ProductId", out var v) && v is not null ? Convert.ToUInt16(v) : (ushort)0;
            list.Add((d.Id, pid));
        }
        return list;
    }

    private static FileStream? Open(string path)
    {
        var handle = CreateFile(path, 0xC0000000  , 3  , IntPtr.Zero, 3  , 0x40000000  , IntPtr.Zero);
        if (handle.IsInvalid) { handle.Dispose(); return null; }
        return new FileStream(handle, FileAccess.ReadWrite, 0, isAsync: true);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
}
