using Deskify.Core.Battery;
using Xunit;

namespace Deskify.Core.Tests;

public sealed class BatteryTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 12, 0, 0);
    private static DateTime Ms(int ms) => T0.AddMilliseconds(ms);

    private static BatteryDevice Dev(string id, int? level, string source = "a", bool connected = true, ChargeState state = ChargeState.Discharging, string? name = null) =>
        new(id, name ?? id, DeviceKind.Other, level, state, connected, source, T0);

    [Fact]
    public void Hovering_device_icons_never_opens_the_panel()
    {
        var h = new HoverIntent(ExpandTrigger.ArrowHover, 300, 450);
        Assert.Equal(PanelAction.None, h.PointerAt(PillZone.Devices, Ms(0)));
        Assert.Equal(PanelAction.None, h.Tick(Ms(5000)));
        Assert.False(h.IsOpen);
        Assert.Null(h.NextDeadline);
    }

    [Fact]
    public void Arrow_opens_only_after_resting_for_the_delay()
    {
        var h = new HoverIntent(ExpandTrigger.ArrowHover, 300, 450);
        h.PointerAt(PillZone.Arrow, Ms(0));
        Assert.Equal(Ms(300), h.NextDeadline);
        Assert.Equal(PanelAction.None, h.Tick(Ms(299)));
        Assert.Equal(PanelAction.Open, h.Tick(Ms(300)));
        Assert.True(h.IsOpen);
    }

    [Fact]
    public void Brushing_past_the_arrow_cancels_and_restarts_the_delay()
    {
        var h = new HoverIntent(ExpandTrigger.ArrowHover, 300, 450);
        h.PointerAt(PillZone.Arrow, Ms(0));
        h.PointerAt(PillZone.Devices, Ms(200));
        Assert.Equal(PanelAction.None, h.Tick(Ms(400)));
        h.PointerAt(PillZone.Arrow, Ms(500));
        Assert.Equal(PanelAction.None, h.Tick(Ms(700)));
        Assert.Equal(PanelAction.Open, h.Tick(Ms(800)));
    }

    [Fact]
    public void Open_panel_survives_crossing_the_gap_and_closes_after_grace()
    {
        var h = new HoverIntent(ExpandTrigger.ArrowHover, 0, 450);
        Assert.Equal(PanelAction.Open, h.PointerAt(PillZone.Arrow, Ms(0)));
        h.PointerAt(PillZone.None, Ms(100));
        h.PointerAt(PillZone.Panel, Ms(300));
        Assert.Equal(PanelAction.None, h.Tick(Ms(2000)));
        h.PointerAt(PillZone.Devices, Ms(2100));
        Assert.True(h.IsOpen);
        h.PointerAt(PillZone.None, Ms(3000));
        Assert.Equal(PanelAction.None, h.Tick(Ms(3449)));
        Assert.Equal(PanelAction.Close, h.Tick(Ms(3450)));
    }

    [Fact]
    public void Click_toggles_and_does_not_reopen_while_resting_on_arrow()
    {
        var h = new HoverIntent(ExpandTrigger.ArrowHover, 300, 450);
        h.PointerAt(PillZone.Arrow, Ms(0));
        Assert.Equal(PanelAction.Open, h.Click(Ms(50)));
        Assert.Equal(PanelAction.None, h.Tick(Ms(300)));
        Assert.Equal(PanelAction.Close, h.Click(Ms(1000)));
        Assert.Equal(PanelAction.None, h.Tick(Ms(5000)));
        Assert.False(h.IsOpen);
    }

    [Fact]
    public void Click_trigger_ignores_hover_and_stays_open_until_dismissed()
    {
        var h = new HoverIntent(ExpandTrigger.ArrowClick, 300, 450);
        h.PointerAt(PillZone.Arrow, Ms(0));
        Assert.Equal(PanelAction.None, h.Tick(Ms(2000)));
        Assert.Equal(PanelAction.Open, h.Click(Ms(2100)));
        h.PointerAt(PillZone.None, Ms(2200));
        Assert.Equal(PanelAction.None, h.Tick(Ms(9000)));
        Assert.Equal(PanelAction.Close, h.Dismiss());
        Assert.Equal(PanelAction.None, h.Dismiss());
    }

    [Fact]
    public void Visible_hides_pins_and_sorts_lowest_first()
    {
        var s = new BatteryHubSettings { Hidden = ["h"], Pinned = ["p"], PillDevices = 2 };
        var all = new[] { Dev("a", 80), Dev("b", 20), Dev("h", 5), Dev("p", 90), Dev("off", 10, connected: false) };
        Assert.Equal(["p", "b", "a"], s.Visible(all).Select(d => d.Id));
        Assert.Equal(["p", "b"], s.ForPill(all).Select(d => d.Id));
        s.HideDisconnected = false;
        Assert.Contains(s.Visible(all), d => d.Id == "off");
    }

    [Fact]
    public void Merge_dedupes_across_sources_and_keeps_missing_devices_as_disconnected()
    {
        var readings = new[]
        {
            Dev("bt:1", null, "windows", name: "MX Master 3S"),
            Dev("ble:1", 55, "ble", name: "MX  master 3s"),
            Dev("pad-1", 40, "ble", name: "Controller"),
            Dev("pad-2", 60, "ble", name: "Controller"),
        };
        var merged = BatteryMonitor.Merge([], readings, T0);
        Assert.Equal(3, merged.Count);
        Assert.Equal(55, merged.Single(d => d.Name.StartsWith("MX")).Level);

        var later = BatteryMonitor.Merge(merged, [Dev("pad-1", 39, "ble", name: "Controller")], T0.AddMinutes(1));
        Assert.True(later.Single(d => d.Id == "pad-1").Connected);
        Assert.False(later.Single(d => d.Id == "pad-2").Connected);
        Assert.Equal(60, later.Single(d => d.Id == "pad-2").Level);

        var nextDay = BatteryMonitor.Merge(later, [], T0.AddDays(2));
        Assert.Empty(nextDay);
    }

    [Fact]
    public void Low_alerts_fire_once_per_drop_with_hysteresis()
    {
        var alerts = new LowBatteryAlerts();
        Assert.Single(alerts.Check([Dev("m", 15)], 20));
        Assert.Empty(alerts.Check([Dev("m", 12)], 20));
        Assert.Empty(alerts.Check([Dev("m", 23)], 20));
        Assert.Empty(alerts.Check([Dev("m", 19)], 20));
        Assert.Empty(alerts.Check([Dev("m", 30, state: ChargeState.Charging)], 20));
        Assert.Single(alerts.Check([Dev("m", 18)], 20));
        Assert.Empty(alerts.Check([Dev("x", 5, connected: false)], 20));
    }

    [Fact]
    public void Kinds_are_guessed_from_class_of_device_then_name()
    {
        Assert.Equal(DeviceKind.Mouse, DeviceKinds.Guess("Whatever", 0x000580));
        Assert.Equal(DeviceKind.Keyboard, DeviceKinds.Guess("Whatever", 0x000540));
        Assert.Equal(DeviceKind.Headset, DeviceKinds.Guess("Whatever", 0x240404));
        Assert.Equal(DeviceKind.Controller, DeviceKinds.Guess("Xbox Wireless Controller"));
        Assert.Equal(DeviceKind.Headphones, DeviceKinds.Guess("Galaxy Buds2 Pro"));
        Assert.Equal(DeviceKind.Other, DeviceKinds.Guess("Thing"));
    }

    [Fact]
    public void Settings_are_clamped()
    {
        var s = new BatteryHubSettings { HoverDelayMs = 99999, PillDevices = 0, LowThreshold = 90, RefreshSeconds = 1 }.Normalize();
        Assert.Equal(BatteryHubSettings.MaxHoverDelay, s.HoverDelayMs);
        Assert.Equal(1, s.PillDevices);
        Assert.Equal(50, s.LowThreshold);
        Assert.Equal(BatteryHubSettings.MinRefresh, s.RefreshSeconds);
    }
}
