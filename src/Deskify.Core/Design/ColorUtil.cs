using System.Globalization;

namespace Deskify.Core.Design;

public readonly record struct Argb(byte A, byte R, byte G, byte B)
{
    public Argb WithAlpha(double opacity) => this with { A = (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255) };
    public override string ToString() => ColorUtil.ToHex(this);
}

public static class ColorUtil
{
    public static bool TryParse(string? text, out Argb color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim().TrimStart('#');
        if (s.Length == 3) s = string.Concat(s.Select(c => new string(c, 2)));
        if (s.Length == 6) s = "FF" + s;
        if (s.Length != 8 || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return false;
        color = new Argb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    public static Argb Parse(string? text, Argb fallback) => TryParse(text, out var c) ? c : fallback;

    public static string ToHex(Argb c) =>
        c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    public static (double H, double S, double L) ToHsl(Argb c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2, h = 0, s = 0;
        if (max != min)
        {
            var d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
            h /= 6;
        }
        return (h, s, l);
    }

    public static Argb FromHsl(double h, double s, double l, byte a = 255)
    {
        double r, g, b;
        if (s == 0) r = g = b = l;
        else
        {
            var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
            var p = 2 * l - q;
            r = Hue(p, q, h + 1.0 / 3); g = Hue(p, q, h); b = Hue(p, q, h - 1.0 / 3);
        }
        return new Argb(a, To255(r), To255(g), To255(b));

        static double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 1.0 / 2) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }
        static byte To255(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
    }

    public static Argb ShiftLightness(Argb c, double amount)
    {
        var (h, s, l) = ToHsl(c);
        return FromHsl(h, s, Math.Clamp(l + amount, 0, 1), c.A);
    }

    public static IReadOnlyDictionary<string, Argb> AccentShades(Argb accent) => new Dictionary<string, Argb>
    {
        ["SystemAccentColorDark3"] = ShiftLightness(accent, -0.30),
        ["SystemAccentColorDark2"] = ShiftLightness(accent, -0.20),
        ["SystemAccentColorDark1"] = ShiftLightness(accent, -0.10),
        ["SystemAccentColor"] = accent,
        ["SystemAccentColorLight1"] = ShiftLightness(accent, 0.10),
        ["SystemAccentColorLight2"] = ShiftLightness(accent, 0.20),
        ["SystemAccentColorLight3"] = ShiftLightness(accent, 0.30),
    };

    public static double RelativeLuminance(Argb c)
    {
        static double Ch(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
    }

    public static double Contrast(Argb a, Argb b)
    {
        double la = RelativeLuminance(a), lb = RelativeLuminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}
