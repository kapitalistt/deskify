using Deskify.Core.Battery;
using Deskify.Core.Battery.Providers;
using Xunit;

namespace Deskify.Core.Tests;

public sealed class HidppTests
{
    [Fact]
    public void Requests_are_long_reports_with_our_software_id()
    {
        var r = Hidpp.GetFeature(1, Hidpp.UnifiedBattery);
        Assert.Equal(Hidpp.LongLength, r.Length);
        Assert.Equal([0x11, 0x01, 0x00, 0x0A, 0x10, 0x04], r[..6]);
        Assert.Equal(0x1A, Hidpp.Request(2, 6, 1)[3]);
    }

    [Fact]
    public void Replies_errors_and_other_traffic_are_told_apart()
    {
        byte[] answer = [0x11, 1, 6, 0x1A, 55, 4, 0, 0];
        byte[] error = [0x11, 1, 0xFF, 6, 0x1A, 5, 0, 0];
        byte[] otherSlot = [0x11, 2, 6, 0x1A, 55, 4, 0, 0];
        byte[] otherSoftware = [0x11, 1, 6, 0x13, 55, 4, 0, 0];
        Assert.Equal(Hidpp.Reply.Answer, Hidpp.Classify(answer, 1, 6, 1));
        Assert.Equal(Hidpp.Reply.Error, Hidpp.Classify(error, 1, 6, 1));
        Assert.Equal(Hidpp.Reply.Other, Hidpp.Classify(otherSlot, 1, 6, 1));
        Assert.Equal(Hidpp.Reply.Other, Hidpp.Classify(otherSoftware, 1, 6, 1));
    }

    [Fact]
    public void Unified_battery_reads_percent_or_falls_back_to_level_flags()
    {
        Assert.Equal((55, ChargeState.Discharging), Hidpp.ParseUnified([55, 4, 0, 0]));
        Assert.Equal((80, ChargeState.Charging), Hidpp.ParseUnified([80, 4, 1, 1]));
        Assert.Equal((100, ChargeState.Full), Hidpp.ParseUnified([0, 8, 3, 1]));
        Assert.Equal((20, ChargeState.Discharging), Hidpp.ParseUnified([0, 2, 0, 0]));
    }

    [Fact]
    public void Battery_status_and_voltage_formats()
    {
        Assert.Equal((40, ChargeState.Discharging), Hidpp.ParseStatus([40, 30, 0]));
        Assert.Equal((100, ChargeState.Full), Hidpp.ParseStatus([0, 0, 3]));
        var (level, state) = Hidpp.ParseVoltage([0x0F, 0x0F, 0x00]);
        Assert.InRange(level!.Value, 55, 62);
        Assert.Equal(ChargeState.Discharging, state);
        Assert.Equal(ChargeState.Charging, Hidpp.ParseVoltage([0x10, 0x00, 0x80]).State);
    }

    [Fact]
    public void Voltage_curve_is_clamped_and_monotonic()
    {
        Assert.Equal(100, Hidpp.VoltageToPercent(4300));
        Assert.Equal(0, Hidpp.VoltageToPercent(3300));
        var last = -1;
        for (var mv = 3400; mv <= 4250; mv += 10)
        {
            var p = Hidpp.VoltageToPercent(mv);
            Assert.True(p >= last);
            last = p;
        }
    }

    [Fact]
    public void Receivers_and_device_types()
    {
        Assert.True(Hidpp.IsReceiver(0xC54D));
        Assert.True(Hidpp.IsReceiver(0xC52B));
        Assert.False(Hidpp.IsReceiver(0xC09B));
        Assert.Equal(DeviceKind.Mouse, Hidpp.KindOf(3));
        Assert.Equal(DeviceKind.Keyboard, Hidpp.KindOf(0));
        Assert.Equal(DeviceKind.Headset, Hidpp.KindOf(8));
    }

    [Fact]
    public void Mice_come_first_unless_something_is_pinned()
    {
        var s = new BatteryHubSettings();
        BatteryDevice D(string id, DeviceKind k, int level) => new(id, id, k, level, ChargeState.Discharging, true, "x", DateTime.Now);
        var all = new[] { D("kb", DeviceKind.Keyboard, 10), D("mouse", DeviceKind.Mouse, 90) };
        Assert.Equal("mouse", s.ForPill(all)[0].Id);
        s.Pinned = ["kb"];
        Assert.Equal("kb", s.ForPill(all)[0].Id);
    }

    [Fact]
    public void Device_notifications_are_told_apart_from_replies()
    {
        var evt = new byte[20]; evt[0] = 0x11; evt[1] = 1; evt[2] = 6; evt[3] = 0x00;
        Assert.Equal(((byte)1, (byte)6), Hidpp.Event(evt));
        var reply = (byte[])evt.Clone(); reply[3] = 0x1A;
        Assert.Null(Hidpp.Event(reply));
        var root = (byte[])evt.Clone(); root[2] = 0;
        Assert.Null(Hidpp.Event(root));
        var error = (byte[])evt.Clone(); error[2] = 0xFF;
        Assert.Null(Hidpp.Event(error));
        var shortReport = (byte[])evt.Clone(); shortReport[0] = 0x10;
        Assert.Null(Hidpp.Event(shortReport));
    }
}
