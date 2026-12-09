using Deskify.Core.Logging;

namespace Deskify.Core.Battery;

public sealed class BatteryMonitor : IDisposable
{
    private const string Src = "Battery";
    private static readonly TimeSpan KeepDisconnected = TimeSpan.FromDays(1);
    private readonly IReadOnlyList<IBatteryProvider> _providers;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<string> _failedOnce = [];
    private CancellationTokenSource? _cts;
    private IReadOnlyList<BatteryDevice> _devices = [];

    private int _pending;

    public BatteryMonitor(IEnumerable<IBatteryProvider> providers)
    {
        _providers = providers.ToList();
        foreach (var w in _providers.OfType<IBatteryWatcher>()) w.Changed += (_, _) => Soon();
    }

    private void Soon()
    {
        if (_cts is not { } cts || Interlocked.Exchange(ref _pending, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try { await Task.Delay(400, cts.Token); } catch (OperationCanceledException) { return; }
            Interlocked.Exchange(ref _pending, 0);
            await RefreshAsync(cts.Token, wait: true);
        });
    }

    public IReadOnlyList<BatteryDevice> Devices => _devices;
    public DateTime? LastRefresh { get; private set; }
    public IReadOnlyList<string> ProviderNames => _providers.Select(p => p.Name).ToList();

    public event EventHandler? Changed;

    public void Start(TimeSpan interval)
    {
        Stop();
        var cts = _cts = new CancellationTokenSource();
        foreach (var w in _providers.OfType<IBatteryWatcher>()) w.StartWatching();
        _ = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                await RefreshAsync(cts.Token);
                try { await Task.Delay(interval, cts.Token); } catch (OperationCanceledException) { break; }
            }
        });
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
        foreach (var w in _providers.OfType<IBatteryWatcher>()) w.StopWatching();
    }

    public async Task RefreshAsync(CancellationToken ct = default, bool wait = false)
    {
        try
        {
            if (wait) await _gate.WaitAsync(ct);
            else if (!await _gate.WaitAsync(0, ct)) return;
        }
        catch (OperationCanceledException) { return; }
        try
        {
            var readings = new List<BatteryDevice>();
            foreach (var p in _providers)
            {
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(TimeSpan.FromSeconds(20));
                    readings.AddRange(await p.ReadAsync(timeout.Token));
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch (Exception ex)
                {
                    if (_failedOnce.Add(p.Name)) Log.Warn(Src, $"{p.Name} could not be read.", ex);
                }
            }
            var now = DateTime.Now;
            var merged = Merge(_devices, readings, now);
            LastRefresh = now;
            var changed = !Same(_devices, merged);
            _devices = merged;
            if (changed) Changed?.Invoke(this, EventArgs.Empty);
        }
        finally { _gate.Release(); }
    }

    public static IReadOnlyList<BatteryDevice> Merge(IReadOnlyList<BatteryDevice> previous, IReadOnlyList<BatteryDevice> readings, DateTime now)
    {
        var result = new List<BatteryDevice>();
        foreach (var r in readings)
        {
            var dup = result.FindIndex(x => x.Id == r.Id || (x.Source != r.Source && Normalize(x.Name) == Normalize(r.Name) && x.Kind != DeviceKind.Computer));
            if (dup < 0) result.Add(r);
            else if (result[dup].Level is null && r.Level is not null) result[dup] = r;
        }
        foreach (var p in previous)
        {
            if (result.Any(x => x.Id == p.Id) || now - p.UpdatedAt > KeepDisconnected || p.Id.StartsWith("sample:", StringComparison.Ordinal)) continue;
            result.Add(p with { Connected = false });
        }
        return result;
    }

    private static string Normalize(string name) => new(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static bool Same(IReadOnlyList<BatteryDevice> a, IReadOnlyList<BatteryDevice> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First with { UpdatedAt = default } == p.Second with { UpdatedAt = default });

    public void Dispose() => Stop();
}

public sealed class LowBatteryAlerts
{
    public const int Rearm = 5;
    private readonly HashSet<string> _alerted = [];

    public IReadOnlyList<BatteryDevice> Check(IEnumerable<BatteryDevice> devices, int threshold)
    {
        var fire = new List<BatteryDevice>();
        foreach (var d in devices)
        {
            if (d.Level is not { } level || !d.Connected) continue;
            if (d.State is ChargeState.Charging or ChargeState.Full || level > threshold + Rearm) _alerted.Remove(d.Id);
            else if (d.IsLow(threshold) && _alerted.Add(d.Id)) fire.Add(d);
        }
        return fire;
    }
}
