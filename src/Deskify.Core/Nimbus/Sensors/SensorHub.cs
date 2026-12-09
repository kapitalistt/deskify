using System.Collections.Concurrent;
using Deskify.Core.Desktop;
using Deskify.Core.Logging;

namespace Deskify.Core.Nimbus.Sensors;

public sealed class SensorHub : IDisposable
{
    private const string Src = "Nimbus";
    private const int HistoryLength = 60;

    private readonly ConcurrentDictionary<string, double> _values = new();
    private readonly ConcurrentDictionary<string, double[]> _history = new();
    private readonly HashSet<string> _failed = [];
    private readonly SystemStats _stats = new();
    private readonly NetworkSpeed _net = new();
    private readonly PingSensor _ping = new();
    private GpuLoad? _gpu;
    private Nvml? _nvml;
    private CpuTemperature? _temp;
    private CpuClock? _clock;
    private FpsSensor? _fps;
    private CancellationTokenSource? _cts;
    private volatile HashSet<string> _wanted = [];
    private NimbusGeneral _general = new();
    private readonly object _gate = new();

    public event Action? Changed;

    public string? Lang { get; private set; }
    public string? CpuTempSource => _temp?.Source;
    public string? FpsStatus => _fps?.Status;
    public string? GpuName => _nvml is { Ok: true } n ? n.Name : null;
    public PowerStatus.State? Battery { get; private set; }
    public NimbusGeneral General => _general;

    public double? Get(string key) => _values.TryGetValue(key, out var v) ? v : null;

    public IReadOnlyList<double> History(string key) => _history.TryGetValue(key, out var h) ? h : [];

    public void Configure(IEnumerable<string> wanted, NimbusGeneral general)
    {
        lock (_gate)
        {
            _wanted = [.. wanted];
            _general = general;
            if (_wanted.Contains("fps")) (_fps ??= new FpsSensor()).Start();
            else { _fps?.Dispose(); _fps = null; }
            if (_cts is null)
            {
                _cts = new CancellationTokenSource();
                var token = _cts.Token;
                _ = Task.Run(() => LoopAsync(token), token);
            }
        }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        long lastMain = 0, lastTemp = 0, lastPing = 0, lastFps = 0;
        try
        {
            do
            {
                var now = Environment.TickCount64;
                var w = _wanted;
                var changed = false;
                if (w.Contains("lang"))
                {
                    var lang = Safe("lang", KeyboardLayout.Current);
                    if (lang is not null && lang != Lang) { Lang = lang; changed = true; }
                }
                if (now - lastMain >= Math.Max(250, _general.UpdateMs))
                {
                    lastMain = now;
                    changed |= SampleMain(w);
                }
                if ((w.Contains("cpu_temp") || w.Contains("cpu")) && now - lastTemp >= 3000)
                {
                    lastTemp = now;
                    _temp ??= new CpuTemperature();
                    changed |= Put("cpu_temp", Safe("cpu_temp", _temp.Read));
                }
                if (w.Contains("ping") && now - lastPing >= 2000)
                {
                    lastPing = now;
                    var host = string.IsNullOrWhiteSpace(_general.PingHost) ? "1.1.1.1" : _general.PingHost.Trim();
                    changed |= Put("ping", await _ping.ReadAsync(host, ct));
                }
                if (_fps is not null && now - lastFps >= 500)
                {
                    lastFps = now;
                    changed |= Put("fps", _fps.Read());
                }
                if (changed) Changed?.Invoke();
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Error(Src, "Sensor loop stopped.", ex); }
    }

    private bool SampleMain(HashSet<string> w)
    {
        var changed = false;
        if (w.Contains("cpu") || w.Contains("ram"))
        {
            _stats.Sample();
            changed |= Put("cpu", _stats.CpuPercent) | Put("ram", _stats.MemoryPercent)
                | Put("ram_used", _stats.MemoryUsedBytes) | Put("ram_total", _stats.MemoryTotalBytes, history: false);
            if (w.Contains("cpu")) changed |= Put("cpu_freq", Safe("cpu_freq", () => (_clock ??= new CpuClock()).Ghz()));
        }
        if (w.Contains("gpu") || w.Contains("gpu_temp"))
        {
            _gpu ??= new GpuLoad();
            _nvml ??= new Nvml();
            changed |= Put("gpu", Safe("gpu", _gpu.Percent));
            changed |= Put("gpu_temp", _nvml.Temperature());
            if (_nvml.Memory() is { } m) changed |= Put("gpu_mem", 100 * m.Used / m.Total) | Put("gpu_mem_used", m.Used, history: false);
            else changed |= Put("gpu_mem_used", _gpu.MemoryUsed(), history: false);
        }
        if (w.Contains("disk") && SystemDrive.Read() is { } d)
            changed |= Put("disk", d.Percent) | Put("disk_free", d.Free, history: false);
        if (w.Contains("net") && _net.Read() is { } n)
            changed |= Put("net_down", n.Down) | Put("net_up", n.Up);
        if (w.Contains("battery"))
        {
            var b = PowerStatus.Read();
            if (b != Battery) { Battery = b; changed = true; }
        }
        return changed;
    }

    private bool Put(string key, double? value, bool history = true)
    {
        if (value is not { } v || double.IsNaN(v))
            return _values.TryRemove(key, out _);
        if (history)
            _history.AddOrUpdate(key, _ => [v], (_, old) => old.Length < HistoryLength ? [.. old, v] : [.. old.Skip(1), v]);
        var before = _values.TryGetValue(key, out var old2) ? old2 : double.NaN;
        _values[key] = v;
        return Math.Abs(before - v) > 1e-9 || double.IsNaN(before);
    }

    private T? Safe<T>(string name, Func<T?> read)
    {
        try { return read(); }
        catch (Exception ex)
        {
            lock (_failed)
                if (_failed.Add(name)) Log.Warn(Src, $"Reading '{name}' failed; it will show as a dash.", ex);
            return default;
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts = null;
        _fps?.Dispose();
        _gpu?.Dispose();
        _nvml?.Dispose();
        _temp?.Dispose();
        _clock?.Dispose();
    }
}
