namespace Deskify.Core.Battery.Providers;

public sealed class SampleBatteryProvider(Func<bool> enabled) : IBatteryProvider
{
    public const string EnvVar = "DESKIFY_SAMPLE_BATTERY";
    public static bool Requested => Environment.GetEnvironmentVariable(EnvVar) == "1";

    public string Name => "Sample devices";

    public Task<IReadOnlyList<BatteryDevice>> ReadAsync(CancellationToken ct)
    {
        if (!enabled() && !Requested) return Task.FromResult<IReadOnlyList<BatteryDevice>>([]);
        var now = DateTime.Now;
        var drift = now.Minute % 10;
        IReadOnlyList<BatteryDevice> list =
        [
            new("sample:headset", "WH-1000XM5", DeviceKind.Headset, 64 - drift, ChargeState.Discharging, true, Name, now),
            new("sample:mouse", "MX Master 3S", DeviceKind.Mouse, 14, ChargeState.Discharging, true, Name, now),
            new("sample:keyboard", "MX Keys Mini", DeviceKind.Keyboard, 88, ChargeState.Charging, true, Name, now),
            new("sample:pad", "Xbox Wireless Controller", DeviceKind.Controller, 41, ChargeState.Discharging, true, Name, now),
            new("sample:buds", "Galaxy Buds2 Pro", DeviceKind.Headphones, null, ChargeState.Unknown, false, Name, now.AddHours(-3)),
        ];
        return Task.FromResult(list);
    }
}
