using Deskify.Core.Battery;
using Xunit;

namespace Deskify.Core.Tests;

public sealed class BatteryHistoryTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 8, 0, 0);
    private static BatteryDevice Mouse(int level, ChargeState state = ChargeState.Discharging) =>
        new("m", "Mouse", DeviceKind.Mouse, level, state, true, "x", T0);

    [Fact]
    public void Estimates_time_left_from_the_discharge_rate()
    {
        var h = new BatteryHistory();
        for (var i = 0; i <= 5; i++) h.Record([Mouse(60 - 2 * i)], T0.AddHours(i));
        var left = h.Estimate("m", T0.AddHours(5));
        Assert.NotNull(left);
        Assert.InRange(left!.Value.TotalHours, 24, 26);
    }

    [Fact]
    public void Needs_enough_change_before_guessing()
    {
        var h = new BatteryHistory();
        h.Record([Mouse(60)], T0);
        h.Record([Mouse(60)], T0.AddMinutes(10));
        Assert.Null(h.Estimate("m", T0.AddMinutes(10)));
        h.Record([Mouse(59)], T0.AddMinutes(15));
        Assert.Null(h.Estimate("m", T0.AddMinutes(15)));
    }

    [Fact]
    public void Plugging_in_starts_a_new_run_and_estimates_time_to_full()
    {
        var h = new BatteryHistory();
        for (var i = 0; i <= 4; i++) h.Record([Mouse(50 - 5 * i)], T0.AddHours(i));
        var t = T0.AddHours(5);
        h.Record([Mouse(30, ChargeState.Charging)], t);
        Assert.Null(h.Estimate("m", t));
        h.Record([Mouse(50, ChargeState.Charging)], t.AddMinutes(30));
        h.Record([Mouse(70, ChargeState.Charging)], t.AddMinutes(60));
        var full = h.Estimate("m", t.AddMinutes(60));
        Assert.NotNull(full);
        Assert.InRange(full!.Value.TotalMinutes, 40, 50);
    }

    [Fact]
    public void Only_changes_or_anchors_are_stored()
    {
        var h = new BatteryHistory();
        Assert.True(h.Record([Mouse(60)], T0));
        Assert.False(h.Record([Mouse(60)], T0.AddMinutes(5)));
        Assert.True(h.Record([Mouse(60)], T0 + BatteryHistory.Anchor));
        Assert.True(h.Record([Mouse(59)], T0 + BatteryHistory.Anchor + TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void Survives_a_save_and_load()
    {
        var path = Path.Combine(Path.GetTempPath(), $"deskify-history-{Guid.NewGuid():N}.json");
        try
        {
            var h = new BatteryHistory();
            for (var i = 0; i <= 3; i++) h.Record([Mouse(80 - 3 * i)], T0.AddHours(i));
            h.Save(path);
            var back = BatteryHistory.Load(path);
            Assert.Equal(h.Estimate("m", T0.AddHours(3)), back.Estimate("m", T0.AddHours(3)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Short_labels()
    {
        Assert.Equal("≈45 min", BatteryHistory.Short(TimeSpan.FromMinutes(45)));
        Assert.Equal("≈18 h", BatteryHistory.Short(TimeSpan.FromHours(18.2)));
        Assert.Equal("≈3 d", BatteryHistory.Short(TimeSpan.FromHours(70)));
    }
}
