using Windows.System.Power;

namespace Deskify.Core.Battery.Providers;

public sealed class SystemBatteryProvider : IBatteryProvider
{
    public string Name => "This PC";

    public Task<IReadOnlyList<BatteryDevice>> ReadAsync(CancellationToken ct)
    {
        var report = Windows.Devices.Power.Battery.AggregateBattery.GetReport();
        if (report.Status == BatteryStatus.NotPresent || report.FullChargeCapacityInMilliwattHours is not { } full || full <= 0
            || report.RemainingCapacityInMilliwattHours is not { } left)
            return Task.FromResult<IReadOnlyList<BatteryDevice>>([]);
        var level = (int)Math.Round(Math.Clamp(left * 100.0 / full, 0, 100));
        var state = report.Status switch
        {
            BatteryStatus.Charging => ChargeState.Charging,
            BatteryStatus.Idle => level >= 99 ? ChargeState.Full : ChargeState.Unknown,
            BatteryStatus.Discharging => ChargeState.Discharging,
            _ => ChargeState.Unknown,
        };
        return Task.FromResult<IReadOnlyList<BatteryDevice>>([new BatteryDevice("pc", "This PC", DeviceKind.Computer, level, state, true, Name, DateTime.Now)]);
    }
}
