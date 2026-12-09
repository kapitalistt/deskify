using Deskify.Core.Design;

namespace Deskify.Core.Nimbus;

public sealed record NimbusPalette(Argb Bg, Argb Fg, Argb Muted, Argb Accent, Argb Good, Argb Warn, Argb Crit, bool Light)
{
    public static NimbusPalette Of(string bg, string fg, string muted, string accent, bool? light = null)
    {
        var b = ColorUtil.Parse(bg, new Argb(255, 18, 19, 22));
        var isLight = light ?? ColorUtil.ToHsl(b).L > 0.6;
        Argb good = new(255, 0x4A, 0xDE, 0x80), warn = new(255, 0xFB, 0xBF, 0x24), crit = new(255, 0xF8, 0x71, 0x71);
        if (isLight)
            (good, warn, crit) = (Darker(good, 1.35), Darker(warn, 1.5), Darker(crit, 1.25));
        return new(b, ColorUtil.Parse(fg, new Argb(255, 243, 244, 246)), ColorUtil.Parse(muted, new Argb(255, 156, 163, 175)),
            ColorUtil.Parse(accent, new Argb(255, 138, 180, 255)), good, warn, crit, isLight);
    }

    private static Argb Darker(Argb c, double f) => new(c.A, (byte)(c.R / f), (byte)(c.G / f), (byte)(c.B / f));

    public NimbusPalette Blend(NimbusPalette to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new(Mix(Bg, to.Bg, t), Mix(Fg, to.Fg, t), Mix(Muted, to.Muted, t), Mix(Accent, to.Accent, t),
            Mix(Good, to.Good, t), Mix(Warn, to.Warn, t), Mix(Crit, to.Crit, t), t < 0.5 ? Light : to.Light);
    }

    public static Argb Mix(Argb a, Argb b, double t) => new(
        (byte)Math.Round(a.A + (b.A - a.A) * t), (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
}

public static class NimbusPalettes
{
    public static readonly IReadOnlyList<(string Key, string Name, string Bg, string Fg, string Muted, string Accent)> Presets =
    [
        ("obsidian", "Obsidian", "#121316", "#F3F4F6", "#9CA3AF", "#8AB4FF"),
        ("graphite", "Graphite", "#1E1F22", "#ECEDEF", "#A1A1AA", "#E4E4E7"),
        ("nord", "Nord", "#2E3440", "#ECEFF4", "#A3ABB9", "#88C0D0"),
        ("mocha", "Mocha", "#1E1E2E", "#CDD6F4", "#9399B2", "#CBA6F7"),
        ("sakura", "Sakura", "#2A1E27", "#FCEAF1", "#C9A4B5", "#FF8FB8"),
        ("mint", "Mint", "#12201C", "#E8FFF6", "#98B8AD", "#5EEAD4"),
        ("ocean", "Ocean", "#0E1A2B", "#E6F1FF", "#93A9C4", "#4FC3F7"),
        ("sunset", "Sunset", "#24140F", "#FFF1E8", "#C8A493", "#FF9F5A"),
        ("neon", "Neon", "#0B0B12", "#F5F5FF", "#8E8EA8", "#39FF88"),
        ("sand", "Dunes", "#F5EAD6", "#382F22", "#716351", "#92551D"),
        ("lavender", "Lavender", "#EFEAF8", "#332748", "#6C607D", "#7643AE"),
        ("forest", "Pine", "#12291F", "#EEF7DE", "#B0C5AB", "#CAEC78"),
        ("amber", "Amber", "#20190F", "#FFF1D0", "#CEB98D", "#FFC04C"),
        ("ice", "Ice", "#E2F2F7", "#182F39", "#486873", "#00748C"),
        ("berry", "Berry", "#28182B", "#FDECF7", "#CAA7BD", "#EB81C4"),
        ("paper", "Paper", "#F9F5ED", "#282722", "#66635D", "#A14032"),
        ("cobalt", "Cobalt", "#102043", "#F2F6FF", "#A9BDE5", "#7CADFF"),
        ("porcelain", "Porcelain", "#F4F5F7", "#15171A", "#5F6670", "#2563EB"),
    ];

    public static NimbusPalette Preset(string? key)
    {
        var p = Presets.FirstOrDefault(x => x.Key == key);
        if (p.Key is null) p = Presets[0];
        return NimbusPalette.Of(p.Bg, p.Fg, p.Muted, p.Accent);
    }

    public static NimbusPalette Resolve(NimbusTheme theme, IReadOnlyList<(Argb Color, double Share)>? wallpaper) => theme.Mode switch
    {
        NimbusNames.ThemeWallpaper when wallpaper is { Count: > 0 } => FromWallpaper(wallpaper, theme.WallTone, theme.WallStrength),
        NimbusNames.ThemeCustom => NimbusPalette.Of(theme.Bg, theme.Fg, theme.Muted, theme.Accent),
        _ => Preset(theme.Preset),
    };

    public static List<(Argb Color, double Share)> Clusters(IReadOnlyList<Argb> pixels, int k = 6, int rounds = 10)
    {
        if (pixels.Count == 0) return [];
        var sorted = pixels.OrderBy(Luma).ToArray();
        k = Math.Min(k, sorted.Length);
        var centers = new (double R, double G, double B)[k];
        for (int i = 0; i < k; i++)
        {
            var c = sorted[Math.Min(sorted.Length - 1, i * sorted.Length / k + sorted.Length / (2 * k))];
            centers[i] = (c.R, c.G, c.B);
        }
        var owner = new int[sorted.Length];
        for (int round = 0; round < rounds; round++)
        {
            var sums = new (double R, double G, double B, int N)[k];
            for (int p = 0; p < sorted.Length; p++)
            {
                var px = sorted[p];
                int best = 0;
                double bestD = double.MaxValue;
                for (int i = 0; i < k; i++)
                {
                    double dr = px.R - centers[i].R, dg = px.G - centers[i].G, db = px.B - centers[i].B;
                    var d = dr * dr + dg * dg + db * db;
                    if (d < bestD) { bestD = d; best = i; }
                }
                owner[p] = best;
                sums[best] = (sums[best].R + px.R, sums[best].G + px.G, sums[best].B + px.B, sums[best].N + 1);
            }
            for (int i = 0; i < k; i++)
                if (sums[i].N > 0) centers[i] = (sums[i].R / sums[i].N, sums[i].G / sums[i].N, sums[i].B / sums[i].N);
        }
        var counts = new int[k];
        foreach (var o in owner) counts[o]++;
        return Enumerable.Range(0, k).Where(i => counts[i] > 0)
            .Select(i => (new Argb(255, (byte)Math.Round(centers[i].R), (byte)Math.Round(centers[i].G), (byte)Math.Round(centers[i].B)), counts[i] / (double)sorted.Length))
            .OrderByDescending(x => x.Item2).ToList();
    }

    private static double Luma(Argb c) => c.R * 0.3 + c.G * 0.59 + c.B * 0.11;

    public static NimbusPalette FromWallpaper(IReadOnlyList<(Argb Color, double Share)> groups, string tone = "auto", double strength = 0.6)
    {
        var hsl = groups.Select(g => (Hsl: ColorUtil.ToHsl(g.Color), g.Share)).ToList();
        var avgL = hsl.Sum(g => g.Hsl.L * g.Share);
        var baseHue = hsl.MaxBy(g => g.Share * (0.25 + g.Hsl.S));
        var accentSrc = hsl.MaxBy(g => g.Hsl.S * Math.Pow(g.Share, 0.35) * (1 - Math.Abs(g.Hsl.L - 0.5)));
        if (tone is not ("dark" or "light")) tone = avgL > 0.32 ? "dark" : "light";
        double bh = baseHue.Hsl.H, bs = baseHue.Hsl.S, ah = accentSrc.Hsl.H, asat = accentSrc.Hsl.S;
        if (asat < 0.12) (ah, asat) = (0.6, 0.5);
        var st = Math.Clamp(strength, 0, 1);
        return tone == "dark"
            ? Build(ColorUtil.FromHsl(bh, bs * 0.85 * st, 0.085 + 0.105 * bs * st),
                    ColorUtil.FromHsl(bh, 0.12 * st, 0.965), ColorUtil.FromHsl(bh, 0.14 * st, 0.70),
                    ColorUtil.FromHsl(ah, Math.Max(0.6, asat), 0.70), false)
            : Build(ColorUtil.FromHsl(bh, bs * 0.85 * st, 0.935 - 0.11 * bs * st),
                    ColorUtil.FromHsl(bh, 0.25 * st, 0.11), ColorUtil.FromHsl(bh, 0.12 * st, 0.40),
                    ColorUtil.FromHsl(ah, Math.Max(0.6, asat), 0.42), true);

        static NimbusPalette Build(Argb bg, Argb fg, Argb muted, Argb accent, bool light) =>
            NimbusPalette.Of(ColorUtil.ToHex(bg), ColorUtil.ToHex(fg), ColorUtil.ToHex(muted), ColorUtil.ToHex(accent), light);
    }
}
