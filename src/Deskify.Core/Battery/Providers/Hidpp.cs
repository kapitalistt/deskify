namespace Deskify.Core.Battery.Providers;

public static class Hidpp
{
    public const byte LongReport = 0x11;
    public const int LongLength = 20;
    public const byte SoftwareId = 0x0A;
    public const byte Direct = 0xFF;

    public const ushort Root = 0x0000, DeviceName = 0x0005, BatteryStatus = 0x1000, BatteryVoltage = 0x1001, UnifiedBattery = 0x1004, WirelessStatus = 0x1D4B;

    public static byte[] Request(byte device, byte featureIndex, byte function, params byte[] args)
    {
        var r = new byte[LongLength];
        r[0] = LongReport;
        r[1] = device;
        r[2] = featureIndex;
        r[3] = (byte)((function << 4) | SoftwareId);
        args.AsSpan(0, Math.Min(args.Length, LongLength - 4)).CopyTo(r.AsSpan(4));
        return r;
    }

    public static byte[] GetFeature(byte device, ushort feature) => Request(device, 0, 0, (byte)(feature >> 8), (byte)feature);

    public enum Reply { Other, Answer, Error }

    public static Reply Classify(ReadOnlySpan<byte> report, byte device, byte featureIndex, byte function)
    {
        if (report.Length < 7 || report[0] != LongReport || report[1] != device) return Reply.Other;
        var fn = (byte)((function << 4) | SoftwareId);
        if (report[2] == featureIndex && report[3] == fn) return Reply.Answer;
        if (report[2] == 0xFF && report[3] == featureIndex && report[4] == fn) return Reply.Error;
        return Reply.Other;
    }

    public static (int? Level, ChargeState State) ParseUnified(ReadOnlySpan<byte> p)
    {
        int soc = p[0], flags = p[1], charging = p[2];
        int? level = soc is > 0 and <= 100 ? soc
            : (flags & 8) != 0 ? 100 : (flags & 4) != 0 ? 60 : (flags & 2) != 0 ? 20 : (flags & 1) != 0 ? 5 : null;
        var state = charging switch
        {
            1 or 2 => ChargeState.Charging,
            3 => ChargeState.Full,
            0 => ChargeState.Discharging,
            _ => ChargeState.Unknown,
        };
        return (level, state);
    }

    public static (int? Level, ChargeState State) ParseStatus(ReadOnlySpan<byte> p)
    {
        int? level = p[0] is > 0 and <= 100 ? p[0] : null;
        var state = p[2] switch
        {
            0 => ChargeState.Discharging,
            1 or 2 or 4 => ChargeState.Charging,
            3 => ChargeState.Full,
            _ => ChargeState.Unknown,
        };
        if (state == ChargeState.Full) level ??= 100;
        return (level, state);
    }

    public static (int? Level, ChargeState State) ParseVoltage(ReadOnlySpan<byte> p)
    {
        var mv = (p[0] << 8) | p[1];
        var flags = p[2];
        var charging = (flags & 0x80) != 0;
        var full = charging && (flags & 0x07) == 3;
        return (mv > 0 ? VoltageToPercent(mv) : null, full ? ChargeState.Full : charging ? ChargeState.Charging : ChargeState.Discharging);
    }

    private static readonly (int Mv, int Pct)[] Curve =
    [
        (4186, 100), (4067, 90), (3989, 80), (3922, 70), (3859, 60), (3811, 50),
        (3778, 40), (3751, 30), (3717, 20), (3671, 10), (3586, 5), (3500, 0),
    ];

    public static int VoltageToPercent(int mv)
    {
        if (mv >= Curve[0].Mv) return 100;
        for (var i = 1; i < Curve.Length; i++)
        {
            var (hiMv, hiPct) = Curve[i - 1];
            var (loMv, loPct) = Curve[i];
            if (mv >= loMv) return (int)Math.Round(loPct + (hiPct - loPct) * (mv - loMv) / (double)(hiMv - loMv));
        }
        return 0;
    }

    public static DeviceKind KindOf(byte type) => type switch
    {
        0 or 2 => DeviceKind.Keyboard,
        3 or 4 or 5 => DeviceKind.Mouse,
        8 => DeviceKind.Headset,
        12 or 17 => DeviceKind.Controller,
        14 => DeviceKind.Speaker,
        _ => DeviceKind.Other,
    };

    public static (byte Device, byte FeatureIndex)? Event(ReadOnlySpan<byte> report)
    {
        if (report.Length < 4 || report[0] != LongReport || report[2] == 0 || report[2] == 0xFF || (report[3] & 0x0F) != 0) return null;
        return (report[1], report[2]);
    }

    public static bool IsReceiver(ushort productId) => (productId & 0xFF00) == 0xC500;
}
