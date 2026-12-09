using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using Deskify.Core.Nimbus;

namespace Deskify.Nimbus;

internal abstract class PanelItem(NimbusModule spec)
{
    public NimbusModule Spec { get; } = spec;
    public string Type => Spec.Type;
    public abstract string Name { get; }
    protected virtual string? DefaultIcon => null;
    protected virtual string? HistoryKey => null;
    protected virtual (double Lo, double? Hi) Range => (0, 100);

    public Spring Num { get; } = new(0, "smooth", 1.6);
    public Spring Hover { get; } = new(0, "smooth", 1.4);
    public Spring Width { get; } = new(0, "spring");
    public RectangleF Rect { get; set; }
    public List<(RectangleF Area, Action Do)> Hits { get; } = [];
    private bool _first = true;

    public string Caption => Spec.Text("caption");
    public bool OnTile => Spec.Bool("island_tile", true);

    public virtual double? Value(PanelContext c) => null;
    public virtual bool Visible(PanelContext c) => true;
    public virtual string Text(PanelContext c, double? v) => v is null ? "—" : v.Value.ToString("0", CultureInfo.InvariantCulture);
    public virtual string WidthText(PanelContext c) => Text(c, Value(c));
    public virtual string? Detail(PanelContext c) => null;
    public virtual string? Level(PanelContext c) => null;

    public virtual (string Name, double? Level)? Icon(PanelContext c)
    {
        var name = Spec.Text("icon", "auto");
        if (name == "none") return null;
        name = name == "auto" ? DefaultIcon : name;
        return name is null ? null : (name, null);
    }

    public virtual void Refresh(PanelContext c)
    {
        if (Value(c) is { } v)
        {
            var a = c.Layout.Animations;
            Num.Set(v, _first || !a.ValueTween || !a.Enabled);
            _first = false;
        }
    }

    public double? Shown(PanelContext c) => Value(c) is null ? null : Num.Value;

    public virtual bool Tick(double dt)
    {
        var a = Num.Step(dt);
        var b = Hover.Step(dt);
        var w = Width.Step(dt);
        return a | b | w;
    }

    public virtual bool NeedsFrames(PanelContext c) => false;

    public virtual Color ValueColor(PanelContext c)
    {
        var lv = Level(c);
        if (lv is not null && c.Layout.Theme.ColoredValues) return PanelContext.C(lv == "crit" ? c.Pal.Crit : c.Pal.Warn);
        return c.Fg;
    }

    public virtual Color IconColor(PanelContext c) => Spec.Text("icon_color", "auto") switch
    {
        "accent" => c.Accent,
        "fg" => c.Fg,
        "muted" => c.Muted,
        _ => Level(c) is not null && c.Layout.Theme.ColoredValues ? ValueColor(c) : c.Style == NimbusNames.Overlay ? c.Accent : c.Fg,
    };

    private float CaptionWidth(PanelContext c) => Caption.Length > 0 ? c.Measure(Caption, c.Font) + c.Gap : 0;

    public float CompactWidth(PanelContext c) => CaptionWidth(c) + ContentWidth(c);

    public virtual float ContentWidth(PanelContext c)
    {
        var w = c.Measure(WidthText(c), c.Font);
        if (Icon(c) is not null) w += c.IconSize + c.Gap;
        return w;
    }

    public virtual float DetailWidth(PanelContext c) => Detail(c) is { Length: > 0 } d ? c.Measure(d, c.Small) + c.Gap * 1.6f : 0;

    public void PaintCompact(Graphics g, RectangleF r, PanelContext c, float reveal = 0)
    {
        var offset = CaptionWidth(c);
        if (offset > 0)
        {
            using var b = new SolidBrush(c.Muted);
            g.DrawString(Caption, c.Font, b, r, PanelContext.Left);
        }
        Paint(g, new RectangleF(r.X + offset, r.Y, r.Width - offset, r.Height), c, reveal);
    }

    public virtual void Paint(Graphics g, RectangleF r, PanelContext c, float reveal)
    {
        Hits.Clear();
        var x = r.X;
        if (Icon(c) is { } ic)
        {
            PanelIcons.Draw(g, ic.Name, new RectangleF(x, r.Y + (r.Height - c.IconSize) / 2, c.IconSize, c.IconSize), IconColor(c), ic.Level);
            x += c.IconSize + c.Gap;
        }
        using (var b = new SolidBrush(ValueColor(c)))
            g.DrawString(Text(c, Shown(c)), c.Font, b, new RectangleF(x, r.Y, r.Right - x + 400, r.Height), PanelContext.Left);
        if (reveal > 0.01f && Detail(c) is { Length: > 0 } d)
        {
            var x2 = x + c.Measure(WidthText(c), c.Font) + c.Gap * 1.6f;
            var state = g.Save();
            g.SetClip(new RectangleF(x2 - 2, r.Y, Math.Max(0, r.Right - x2 + 2), r.Height), CombineMode.Intersect);
            using var b = new SolidBrush(Color.FromArgb((int)(255 * Math.Min(1, reveal * 1.4f)), c.Muted));
            g.DrawString(d, c.Small, b, new RectangleF(x2 + (1 - reveal) * 8, r.Y, 600, r.Height), PanelContext.Left);
            g.Restore(state);
        }
    }

    public virtual SizeF TileSize(PanelContext c) => new(148 * c.Scale, 78 * c.Scale);

    public virtual void PaintTile(Graphics g, RectangleF r, PanelContext c)
    {
        Hits.Clear();
        var pad = 10 * c.Scale;
        if (HistoryKey is { } key) Spark(g, new RectangleF(r.X, r.Y + r.Height * 0.76f, r.Width, r.Height * 0.24f), c, key);
        var y = r.Y + pad;
        var ic = Icon(c);
        if (ic is { } i)
            PanelIcons.Draw(g, i.Name, new RectangleF(r.X + pad, y, c.IconSize * 0.9f, c.IconSize * 0.9f),
                Spec.Text("icon_color", "auto") == "auto" ? c.Muted : IconColor(c), i.Level);
        using (var muted = new SolidBrush(c.Muted))
            g.DrawString((Caption.Length > 0 ? Caption : Name).ToUpperInvariant(), c.Tiny, muted,
                new RectangleF(r.X + pad + (ic is null ? 0 : c.IconSize + 4 * c.Scale), y - 2, r.Width, c.IconSize), PanelContext.Left);
        var bigH = c.TextHeight(c.Big);
        using (var b = new SolidBrush(ValueColor(c)))
            g.DrawString(Text(c, Shown(c)), c.Big, b, new RectangleF(r.X + pad, y + c.IconSize, r.Width - 2 * pad, bigH), PanelContext.Left);
        if (Detail(c) is { Length: > 0 } d)
        {
            using var muted = new SolidBrush(c.Muted);
            g.DrawString(d, c.Tiny, muted, new RectangleF(r.X + pad, y + c.IconSize + bigH, r.Width - 2 * pad, c.TextHeight(c.Tiny)), PanelContext.Left);
        }
    }

    private void Spark(Graphics g, RectangleF r, PanelContext c, string key)
    {
        var hist = c.Hub.History(key);
        if (hist.Count < 2) return;
        var (lo, hiOrNull) = Range;
        var hi = hiOrNull ?? Math.Max(hist.Max(), 1);
        var pts = new PointF[hist.Count];
        for (int i = 0; i < hist.Count; i++)
            pts[i] = new PointF(r.X + r.Width * i / (hist.Count - 1),
                r.Bottom - r.Height * (float)Math.Clamp((hist[i] - lo) / Math.Max(1e-6, hi - lo), 0, 1));
        var col = Level(c) is not null ? ValueColor(c) : c.Accent;
        using (var fill = new GraphicsPath())
        {
            fill.AddLines(pts);
            fill.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            fill.CloseFigure();
            using var brush = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Bottom + 1),
                Color.FromArgb(54, col), Color.FromArgb(0, col));
            g.FillPath(brush, fill);
        }
        using var pen = new Pen(Color.FromArgb(150, col), 1.6f * c.Scale) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(pen, pts);
    }

    public virtual float ActivityWidth(PanelContext c) => ContentWidth(c);
    public virtual void PaintActivity(Graphics g, RectangleF r, PanelContext c) => Paint(g, r, c, 0);

    public bool Click(PointF p)
    {
        foreach (var (area, act) in Hits)
            if (area.Contains(p)) { act(); return true; }
        return false;
    }

    protected static string? Lvl(double? v, double warn, double crit) => v is null ? null : v >= crit ? "crit" : v >= warn ? "warn" : null;

    public static string Bytes(double b, bool perSecond = false)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        int i = 0;
        while (b >= 1024 && i < units.Length - 1) { b /= 1024; i++; }
        var s = b >= 100 || i == 0 ? b.ToString("0", CultureInfo.CurrentCulture) : b.ToString("0.0", CultureInfo.CurrentCulture);
        return s + " " + units[i] + (perSecond ? "/s" : "");
    }

    protected static string Pct(double v, int decimals = 0) => v.ToString(decimals > 0 ? "0." + new string('0', decimals) : "0", CultureInfo.CurrentCulture) + "%";

    public static PanelItem? Create(NimbusModule m) => m.Type switch
    {
        "cpu" => new CpuItem(m),
        "cpu_temp" => new TempItem(m, "cpu_temp", "CPU temp"),
        "gpu_temp" => new TempItem(m, "gpu_temp", "GPU temp"),
        "gpu" => new GpuItem(m),
        "ram" => new RamItem(m),
        "disk" => new DiskItem(m),
        "net" => new NetItem(m),
        "ping" => new PingItem(m),
        "fps" => new FpsItem(m),
        "volume" => new VolumeItem(m),
        "clock" => new ClockItem(m),
        "date" => new DateItem(m),
        "battery" => new BatteryItem(m),
        "weather" => new WeatherItem(m),
        "media" => new MediaItem(m),
        "lang" => new LangItem(m),
        "label" => new LabelItem(m),
        "launcher" => new LauncherItem(m),
        _ => null,
    };

    public static IEnumerable<string> Needs(NimbusModule m) => m.Type switch
    {
        "cpu" => m.Bool("temp") ? ["cpu", "cpu_temp"] : ["cpu"],
        "gpu" => ["gpu"],
        "gpu_temp" => ["gpu_temp"],
        "clock" or "date" or "label" or "launcher" or "media" or "volume" or "weather" => [],
        _ => [m.Type],
    };
}

internal sealed class CpuItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Processor";
    protected override string DefaultIcon => "cpu";
    protected override string HistoryKey => "cpu";
    private int Decimals => (int)Math.Clamp(Spec.Number("decimals", 1), 0, 1);

    public override double? Value(PanelContext c) => c.Hub.Get("cpu");

    public override string Text(PanelContext c, double? v)
    {
        if (v is null) return "—";
        var s = Pct(v.Value, Decimals);
        if (Spec.Bool("temp") && c.Hub.Get("cpu_temp") is { } t) s += $" · {t:0}°";
        return s;
    }

    public override string WidthText(PanelContext c) => Value(c) is null ? "—" : Text(c, 100);
    public override string? Detail(PanelContext c) => c.Hub.Get("cpu_freq") is { } f ? $"{f:0.0} GHz" : null;

    public override string? Level(PanelContext c)
    {
        var g = c.Layout.General;
        var load = Lvl(Value(c), g.LoadWarn, g.LoadCrit);
        if (!Spec.Bool("temp")) return load;
        var heat = Lvl(c.Hub.Get("cpu_temp"), g.TempWarn, g.TempCrit);
        return heat == "crit" || load is null ? heat ?? load : load;
    }
}

internal sealed class TempItem(NimbusModule m, string source, string name) : PanelItem(m)
{
    public override string Name => name;
    protected override string DefaultIcon => "temp";
    protected override string HistoryKey => source;
    protected override (double Lo, double? Hi) Range => (25, 100);
    private string Unit => Spec.Text("unit", "°C") == "°" ? "°" : "°C";

    public override double? Value(PanelContext c) => c.Hub.Get(source);
    public override string Text(PanelContext c, double? v) => v is null ? "—" : $"{v:0}{Unit}";
    public override string WidthText(PanelContext c) => Text(c, 88);

    public override (string Name, double? Level)? Icon(PanelContext c)
    {
        var ic = base.Icon(c);
        return ic is { Name: "temp" } && Value(c) is { } v ? ("temp", (v - 25) / 75) : ic;
    }

    public override string? Level(PanelContext c) => Lvl(Value(c), c.Layout.General.TempWarn, c.Layout.General.TempCrit);
    public override string? Detail(PanelContext c) => source == "cpu_temp" ? c.Hub.CpuTempSource : null;
}

internal sealed class GpuItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Graphics";
    protected override string DefaultIcon => "gpu";
    protected override string HistoryKey => "gpu";

    public override double? Value(PanelContext c) => c.Hub.Get("gpu");

    public override string Text(PanelContext c, double? v)
    {
        if (v is null) return "—";
        var s = Pct(v.Value);
        if (Spec.Bool("temp") && c.Hub.Get("gpu_temp") is { } t) s += $" · {t:0}°";
        return s;
    }

    public override string WidthText(PanelContext c) => Value(c) is null ? "—" : Text(c, 100);

    public override string? Detail(PanelContext c) =>
        c.Hub.Get("gpu_mem") is { } p ? $"VRAM {p:0}%" : c.Hub.Get("gpu_mem_used") is { } used ? "VRAM " + Bytes(used) : null;

    public override string? Level(PanelContext c)
    {
        var g = c.Layout.General;
        var load = Lvl(Value(c), g.LoadWarn, g.LoadCrit);
        var heat = Spec.Bool("temp") ? Lvl(c.Hub.Get("gpu_temp"), g.TempWarn, g.TempCrit) : null;
        return load == "crit" || heat == "crit" ? "crit" : load ?? heat;
    }
}

internal sealed class RamItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Memory";
    protected override string DefaultIcon => "ram";
    protected override string HistoryKey => "ram";
    private bool Gb => Spec.Text("mode", "percent") == "gb";

    public override double? Value(PanelContext c) => c.Hub.Get("ram");

    public override string Text(PanelContext c, double? v)
    {
        if (v is null) return "—";
        if (!Gb) return Pct(v.Value);
        var total = (c.Hub.Get("ram_total") ?? 0) / Math.Pow(1024, 3);
        return $"{total * v / 100:0.0}/{total:0} GB";
    }

    public override string WidthText(PanelContext c) => Value(c) is null ? "—" : Text(c, 88);
    public override string? Detail(PanelContext c) => !Gb && c.Hub.Get("ram_used") is { } u ? $"{u / Math.Pow(1024, 3):0.0} GB used" : null;
    public override string? Level(PanelContext c) => Lvl(Value(c), c.Layout.General.LoadWarn, c.Layout.General.LoadCrit);
}

internal sealed class DiskItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Disk";
    protected override string DefaultIcon => "disk";
    public override double? Value(PanelContext c) => c.Hub.Get("disk");

    public override string Text(PanelContext c, double? v) =>
        Spec.Bool("free") ? c.Hub.Get("disk_free") is { } f ? Bytes(f) : "—" : v is null ? "—" : Pct(v.Value);

    public override string? Detail(PanelContext c) => c.Hub.Get("disk_free") is { } f ? Bytes(f) + " free" : null;
    public override string? Level(PanelContext c) => Lvl(Value(c), 85, 95);
}

internal sealed class NetItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Network";
    protected override string DefaultIcon => "net";
    protected override string HistoryKey => "net_down";
    protected override (double Lo, double? Hi) Range => (0, null);

    public override double? Value(PanelContext c) => c.Hub.Get("net_down");

    public override string Text(PanelContext c, double? v)
    {
        if (v is null) return "—";
        var s = "↓ " + Bytes(v.Value, true);
        if (Spec.Bool("upload")) s += "  ↑ " + Bytes(c.Hub.Get("net_up") ?? 0, true);
        return s;
    }

    public override string WidthText(PanelContext c) => Value(c) is null ? "—" : Text(c, 888 * 1024);
    public override string? Detail(PanelContext c) => Spec.Bool("upload") || Value(c) is null ? null : "↑ " + Bytes(c.Hub.Get("net_up") ?? 0, true);
}

internal sealed class PingItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Ping";
    protected override string DefaultIcon => "bars";
    protected override string HistoryKey => "ping";
    protected override (double Lo, double? Hi) Range => (0, null);
    private string Unit => Spec.Text("unit", "ms") is "MS" ? "MS" : "ms";

    public override double? Value(PanelContext c) => c.Hub.Get("ping");
    public override string Text(PanelContext c, double? v) => v is null ? "—" : $"{v:0} {Unit}";
    public override string WidthText(PanelContext c) => Value(c) is null ? "—" : Text(c, 888);

    public override (string Name, double? Level)? Icon(PanelContext c)
    {
        var ic = base.Icon(c);
        if (ic is not { Name: "bars" }) return ic;
        var v = Value(c);
        return ("bars", v is null ? 0 : v < 40 ? 1 : v < 80 ? 0.75 : v < 150 ? 0.5 : 0.25);
    }

    public override string? Level(PanelContext c) => Value(c) is not { } v ? null : v > 150 ? "crit" : v > 80 ? "warn" : null;
    public override string? Detail(PanelContext c) => string.IsNullOrWhiteSpace(c.Layout.General.PingHost) ? "1.1.1.1" : c.Layout.General.PingHost;
}

internal sealed class FpsItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "FPS";
    protected override string DefaultIcon => "bars";
    protected override string HistoryKey => "fps";
    protected override (double Lo, double? Hi) Range => (0, null);

    public override double? Value(PanelContext c) => c.Hub.Get("fps");
    public override string Text(PanelContext c, double? v) => (v is null ? "—" : $"{v:0}") + (Spec.Bool("unit", true) ? " FPS" : "");
    public override string WidthText(PanelContext c) => Text(c, 888);
    public override string? Detail(PanelContext c) => c.Hub.FpsStatus;
    public override string? Level(PanelContext c) => Value(c) is not { } v ? null : v < 30 ? "crit" : v < 50 ? "warn" : null;
}

internal sealed class VolumeItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Volume";
    protected override string DefaultIcon => "speaker";

    public override double? Value(PanelContext c) => c.Live.Volume is { } v ? v.Muted ? 0 : v.Level * 100 : null;
    public override string Text(PanelContext c, double? v) => v is null ? "—" : Pct(v.Value);
    public override string WidthText(PanelContext c) => "100%";

    public override (string Name, double? Level)? Icon(PanelContext c)
    {
        var ic = base.Icon(c);
        return ic is { Name: "speaker" } ? ("speaker", Value(c) is { } v ? v / 100 : null) : ic;
    }

    public override void Paint(Graphics g, RectangleF r, PanelContext c, float reveal)
    {
        base.Paint(g, r, c, reveal);
        if (Spec.Bool("mute_click", true)) Hits.Add((r, c.Commands.ToggleMute));
    }

    public override float ActivityWidth(PanelContext c) => 230 * c.Scale;

    public override void PaintActivity(Graphics g, RectangleF r, PanelContext c)
    {
        var v = Num.Value;
        PanelIcons.Draw(g, "speaker", new RectangleF(r.X, r.Y + (r.Height - c.IconSize) / 2, c.IconSize, c.IconSize), c.Fg, v / 100);
        var bar = new RectangleF(r.X + c.IconSize + c.Gap * 1.5f, r.Y + r.Height / 2 - 2.5f * c.Scale,
            r.Width - c.IconSize - c.Gap * 3 - c.Measure("100%", c.Font), 5 * c.Scale);
        using (var track = PanelIcons.RoundRect(bar, bar.Height / 2))
        using (var b = new SolidBrush(Color.FromArgb(46, c.Fg)))
            g.FillPath(b, track);
        if (v > 0.5)
        {
            using var filled = PanelIcons.RoundRect(new RectangleF(bar.X, bar.Y, (float)(bar.Width * v / 100), bar.Height), bar.Height / 2);
            using var a = new SolidBrush(c.Accent);
            g.FillPath(a, filled);
        }
        using var fg = new SolidBrush(c.Fg);
        g.DrawString(Pct(v), c.Font, fg, r, PanelContext.Right);
    }
}

internal class ClockItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Clock";
    protected override string? DefaultIcon => Spec.Options.ContainsKey("icon") ? "clock" : null;

    public override string Text(PanelContext c, double? v)
    {
        var now = DateTime.Now;
        var culture = CultureInfo.CurrentCulture;
        string s = Spec.Bool("h24", true)
            ? now.ToString(Spec.Bool("seconds") ? "HH:mm:ss" : "HH:mm", culture)
            : now.ToString(Spec.Bool("seconds") ? "h:mm:ss tt" : "h:mm tt", CultureInfo.InvariantCulture);
        if (Spec.Bool("date")) s = now.ToString("d MMM", culture) + "  " + s;
        return s;
    }

    public override string WidthText(PanelContext c) => Text(c, null).Replace('1', '0');
    public override string? Detail(PanelContext c) => DateTime.Now.ToString("dddd, d MMMM", CultureInfo.CurrentCulture);
}

internal sealed class DateItem(NimbusModule m) : ClockItem(m)
{
    public override string Name => "Date";
    protected override string? DefaultIcon => "calendar";

    public override string Text(PanelContext c, double? v)
    {
        var now = DateTime.Now;
        var culture = CultureInfo.CurrentCulture;
        return Spec.Text("format", "short") switch
        {
            "numeric" => now.ToString("d", culture),
            "long" => now.ToString("d MMMM yyyy", culture),
            _ => now.ToString("ddd, d MMM", culture),
        };
    }

    public override string WidthText(PanelContext c) => Text(c, null);
    public override string? Detail(PanelContext c) => DateTime.Now.Year.ToString(CultureInfo.InvariantCulture);
}

internal sealed class BatteryItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Battery";
    protected override string DefaultIcon => "battery";

    public override double? Value(PanelContext c) => c.Hub.Battery?.Percent;
    public override bool Visible(PanelContext c) => c.Hub.Battery is not null;
    public override string Text(PanelContext c, double? v) => v is null ? "—" : Pct(v.Value);
    public override string WidthText(PanelContext c) => "100%";

    public override (string Name, double? Level)? Icon(PanelContext c)
    {
        var ic = base.Icon(c);
        if (ic is not { Name: "battery" }) return ic;
        if (c.Hub.Battery is { Plugged: true } && Spec.Bool("charge_icon", true)) return ("bolt", null);
        return ("battery", Value(c) / 100);
    }

    public override string? Detail(PanelContext c) => c.Hub.Battery switch
    {
        { Plugged: true, Percent: < 100 } => "charging",
        { Plugged: true } => "plugged in",
        { Left: { } left } => $"{(int)left.TotalHours} h {left.Minutes} min",
        _ => null,
    };

    public override string? Level(PanelContext c) => c.Hub.Battery is { Plugged: false } b ? b.Percent <= 10 ? "crit" : b.Percent <= 20 ? "warn" : null : null;
}

internal sealed class WeatherItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Weather";
    protected override string DefaultIcon => "sun";

    public override double? Value(PanelContext c) => c.Live.Weather?.Temperature;

    public override string Text(PanelContext c, double? v)
    {
        if (v is null) return c.Layout.General.Latitude is null ? "Set place" : "—";
        var w = c.Live.Weather!;
        var unit = w.Fahrenheit ? "°F" : "°";
        var n = Math.Round(v.Value);
        if (n == 0) n = 0;
        return (n < 0 ? "−" + (-n).ToString(CultureInfo.InvariantCulture) : n.ToString(CultureInfo.InvariantCulture)) + unit;
    }

    public override string WidthText(PanelContext c) => Value(c) is null ? Text(c, null) : Text(c, -88);

    public override (string Name, double? Level)? Icon(PanelContext c)
    {
        if (Spec.Text("icon", "auto") != "auto") return base.Icon(c);
        var w = c.Live.Weather;
        return (w is null ? "cloud" : PanelIcons.ForWeather(Core.Weather.OpenMeteo.SkyOf(w.Code), w.IsDay), null);
    }

    public override string? Detail(PanelContext c) => c.Live.Weather?.Description.ToLowerInvariant();
}

internal sealed class LangItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Keyboard";
    protected override string? DefaultIcon => Spec.Options.ContainsKey("icon") ? "keyboard" : null;
    private static string Lang(PanelContext c) => c.Hub.Lang ?? "—";

    public override string Text(PanelContext c, double? v) => Spec.Bool("lower") ? Lang(c).ToLowerInvariant() : Lang(c);
    public override string WidthText(PanelContext c) => "WW";
    public override Color IconColor(PanelContext c) => Spec.Text("icon_color", "auto") == "auto" ? c.Accent : base.IconColor(c);
    public override Color ValueColor(PanelContext c) => Icon(c) is null ? c.Accent : c.Fg;
}

internal sealed class LabelItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Label";

    public override string Text(PanelContext c, double? v)
    {
        var text = Spec.Text("text", "DESKIFY");
        if (Spec.Bool("template"))
        {
            var now = DateTime.Now;
            var culture = CultureInfo.CurrentCulture;
            text = text.Replace("{time}", now.ToString("HH:mm", culture)).Replace("{время}", now.ToString("HH:mm", culture))
                .Replace("{date}", now.ToString("d", culture)).Replace("{дата}", now.ToString("d", culture))
                .Replace("{day}", now.ToString("dddd", culture)).Replace("{день}", now.ToString("dddd", culture));
        }
        return Spec.Text("case", "keep") switch
        {
            "upper" => text.ToUpper(CultureInfo.CurrentCulture),
            "lower" => text.ToLower(CultureInfo.CurrentCulture),
            _ => text,
        };
    }

    public override Color ValueColor(PanelContext c) => Spec.Text("color", "fg") switch
    {
        "accent" => c.Accent,
        "muted" => c.Muted,
        _ => c.Fg,
    };
}

internal sealed class LauncherItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Shortcut";
    protected override string DefaultIcon => "monitor";

    public override string Text(PanelContext c, double? v) => Spec.Text("text");

    public override float ContentWidth(PanelContext c)
    {
        var text = Spec.Text("text");
        var w = text.Length > 0 ? c.Measure(text, c.Font) : 0;
        if (Icon(c) is not null) w += c.IconSize + (text.Length > 0 ? c.Gap : 0);
        return Math.Max(w, c.IconSize);
    }

    public override void Paint(Graphics g, RectangleF r, PanelContext c, float reveal)
    {
        base.Paint(g, r, c, reveal);
        var cmd = Spec.Text("command", "desktop").Trim();
        Hits.Add((r, () => c.Commands.Launch(cmd)));
    }
}

internal sealed class MediaItem(NimbusModule m) : PanelItem(m)
{
    public override string Name => "Music";
    private readonly Spring _swap = new(1, "spring", 1.2);
    private string? _lastTitle;
    private double _phase;
    private bool _overflow;
    private int _thumbVersion = -1;
    private Bitmap? _thumb;

    private float MaxWidth(PanelContext c) => (float)Math.Clamp(Spec.Number("max_width", 150), 60, 400) * c.Scale;
    public bool Playing(PanelContext c) => c.Live.Media is { Playing: true };
    private bool Empty(PanelContext c) => c.Live.Media is null || (c.Live.Media.Title.Length == 0 && !c.Live.Media.Playing);

    public override bool Visible(PanelContext c) => !(Spec.Bool("hide_idle") && Empty(c));

    public string Title(PanelContext c)
    {
        var media = c.Live.Media;
        if (media is null || Empty(c)) return "Nothing playing";
        var t = media.Title.Length > 0 ? media.Title : "Music";
        if (Spec.Bool("artist") && media.Artist.Length > 0) t += " — " + media.Artist;
        return t;
    }

    public override void Refresh(PanelContext c)
    {
        var t = c.Live.Media?.Title;
        if (t != _lastTitle)
        {
            if (_lastTitle is not null && c.Layout.Animations.Enabled) { _swap.Set(0, true); _swap.Set(1); }
            _lastTitle = t;
        }
    }

    public override bool Tick(double dt)
    {
        _phase += dt;
        return _swap.Step(dt) | base.Tick(dt);
    }

    public override bool NeedsFrames(PanelContext c) => Playing(c) && (Spec.Bool("eq", true) || _overflow);

    private float Btn(PanelContext c) => c.IconSize * 0.95f;
    private bool CustomIcon => Spec.Text("icon", "auto") is not ("auto" or "none");

    public override float ContentWidth(PanelContext c)
    {
        var w = CustomIcon ? c.IconSize + c.Gap : 0f;
        if (Spec.Bool("cover")) w += c.H * 0.66f + c.Gap;
        if (Spec.Bool("buttons", true)) w += Btn(c) * 3 + c.Gap * 3.6f;
        var tw = c.Measure(Title(c), c.Font);
        _overflow = tw > MaxWidth(c);
        w += Math.Min(tw, MaxWidth(c));
        if (Spec.Bool("eq", true)) w += c.Gap + c.IconSize * 0.9f;
        return w;
    }

    public override float DetailWidth(PanelContext c) => 0;

    private Bitmap? Thumb(PanelContext c)
    {
        var media = c.Live.Media;
        if (media?.Version != _thumbVersion)
        {
            _thumbVersion = media?.Version ?? -1;
            _thumb?.Dispose();
            _thumb = null;
            if (media?.Thumb is { Length: > 0 } bytes)
                try { using var ms = new MemoryStream(bytes); _thumb = new Bitmap(ms); }
                catch (ArgumentException) { _thumb = null; }
        }
        return _thumb;
    }

    public void PaintCover(Graphics g, RectangleF r, PanelContext c, float? radius = null)
    {
        using var path = PanelIcons.RoundRect(r, radius ?? r.Width * 0.22f);
        if (Thumb(c) is { } img)
        {
            var state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            var side = Math.Min(img.Width, img.Height);
            g.DrawImage(img, r, new RectangleF((img.Width - side) / 2f, (img.Height - side) / 2f, side, side), GraphicsUnit.Pixel);
            g.Restore(state);
        }
        else
        {
            using var b = new SolidBrush(Color.FromArgb(64, c.Accent));
            g.FillPath(b, path);
            PanelIcons.Draw(g, "note", RectangleF.Inflate(r, -r.Width * 0.2f, -r.Height * 0.2f), c.Accent);
        }
    }

    public void PaintEq(Graphics g, RectangleF r, PanelContext c)
    {
        using var b = new SolidBrush(c.Accent);
        const int n = 4;
        var bw = r.Width / (n * 1.7f);
        var playing = Playing(c);
        for (int i = 0; i < n; i++)
        {
            var h = playing ? 0.25 + 0.75 * Math.Abs(Math.Sin(_phase * (3.1 + i * 1.3) + i * 1.7)) : 0.2;
            var bh = (float)(r.Height * h);
            using var bar = PanelIcons.RoundRect(new RectangleF(r.X + i * bw * 1.7f, r.Y + (r.Height - bh) / 2, bw, bh), bw / 2);
            g.FillPath(b, bar);
        }
    }

    private void Buttons(Graphics g, PanelContext c, float x, float cy, float size, float spacing, float stroke, float hitPad)
    {
        var acts = new[] { ("prev", "prev"), (Playing(c) ? "pause" : "play", "toggle"), ("next", "next") };
        foreach (var (icon, act) in acts)
        {
            var br = new RectangleF(x, cy - size / 2, size, size);
            PanelIcons.Draw(g, icon, br, c.Fg, null, stroke);
            var a = act;
            Hits.Add((RectangleF.Inflate(br, hitPad, Math.Max(hitPad, c.H / 2)), () => c.Commands.Media(a)));
            x += size + spacing;
        }
    }

    public override void Paint(Graphics g, RectangleF r, PanelContext c, float reveal)
    {
        Hits.Clear();
        var x = r.X;
        var cy = r.Y + r.Height / 2;
        if (CustomIcon)
        {
            PanelIcons.Draw(g, Spec.Text("icon"), new RectangleF(x, cy - c.IconSize / 2, c.IconSize, c.IconSize), IconColor(c));
            x += c.IconSize + c.Gap;
        }
        if (Spec.Bool("cover"))
        {
            var s = c.H * 0.66f;
            PaintCover(g, new RectangleF(x, cy - s / 2, s, s), c);
            x += s + c.Gap;
        }
        if (Spec.Bool("buttons", true))
        {
            var b = Btn(c);
            Buttons(g, c, x, cy, b, c.Gap * 1.2f, 1.8f, c.Gap * 0.6f);
            x += b * 3 + c.Gap * 3.6f;
        }
        var title = Title(c);
        var tw = c.Measure(title, c.Font);
        var w = Math.Min(tw, MaxWidth(c));
        DrawTitle(g, new RectangleF(x, r.Y, w, r.Height), c, title, tw);
        x += w;
        if (Spec.Bool("eq", true))
        {
            var s = c.IconSize * 0.9f;
            PaintEq(g, new RectangleF(x + c.Gap, cy - s / 2, s, s), c);
        }
    }

    private void DrawTitle(Graphics g, RectangleF tr, PanelContext c, string title, float tw)
    {
        var col = Empty(c) ? c.Muted : c.Fg;
        var sw = (float)Math.Clamp(_swap.Value, 0, 1);
        var offY = (1 - sw) * tr.Height * 0.6f;
        var state = g.Save();
        g.SetClip(tr, CombineMode.Intersect);
        using var b = new SolidBrush(Color.FromArgb((int)(col.A * sw), col));
        if (tw <= tr.Width + 0.5f)
            g.DrawString(title, c.Font, b, new RectangleF(tr.X, tr.Y + offY, tr.Width + 2, tr.Height), PanelContext.Left);
        else
        {
            var gap = 40 * c.Scale;
            var cycle = tw + gap;
            var speed = 28 * c.Scale;
            var pause = 1.2 * speed;
            var t = Playing(c) ? (_phase * speed) % cycle : 0;
            t = Playing(c) ? Math.Max(0, t - pause) * cycle / Math.Max(1, cycle - pause) : 0;
            for (int k = 0; k < 2; k++)
                g.DrawString(title, c.Font, b, new RectangleF(tr.X - (float)t + k * cycle, tr.Y + offY, tw + 2, tr.Height), PanelContext.Left);
        }
        g.Restore(state);
    }

    public override SizeF TileSize(PanelContext c) => new(312 * c.Scale, 96 * c.Scale);

    public override void PaintTile(Graphics g, RectangleF r, PanelContext c)
    {
        Hits.Clear();
        var pad = 10 * c.Scale;
        var cs = r.Height - 2 * pad;
        var x = r.X + pad;
        if (Spec.Bool("cover"))
        {
            PaintCover(g, new RectangleF(x, r.Y + pad, cs, cs), c, 10 * c.Scale);
            x += cs + pad * 1.2f;
        }
        var w = r.Right - pad - x;
        var media = c.Live.Media;
        var sw = (float)Math.Clamp(_swap.Value, 0, 1);
        var fontH = c.TextHeight(c.Font);
        var smallH = c.TextHeight(c.Small);
        var state = g.Save();
        g.SetClip(new RectangleF(x, r.Y, w, r.Height), CombineMode.Intersect);
        g.TranslateTransform(0, (1 - sw) * 10 * c.Scale);
        using (var fg = new SolidBrush(Color.FromArgb((int)(255 * sw), c.Fg)))
        using (var ell = (StringFormat)PanelContext.Left.Clone())
        {
            ell.Trimming = StringTrimming.EllipsisCharacter;
            g.DrawString(Empty(c) ? "Nothing playing" : media!.Title, c.Font, fg, new RectangleF(x, r.Y + pad, w - c.IconSize * 1.3f, fontH), ell);
            var sub = Caption.Length > 0 ? Caption : Empty(c) ? "Play something in any player" : media!.Artist;
            using var muted = new SolidBrush(c.Muted);
            g.DrawString(sub, c.Small, muted, new RectangleF(x, r.Y + pad + fontH, w, smallH), ell);
        }
        g.Restore(state);
        var s = c.IconSize * 0.9f;
        if (Spec.Bool("eq", true)) PaintEq(g, new RectangleF(r.Right - pad - s, r.Y + pad + 2 * c.Scale, s, s), c);

        var bar = new RectangleF(x, r.Y + pad + fontH + smallH + 6 * c.Scale, w, 4 * c.Scale);
        using (var track = PanelIcons.RoundRect(bar, bar.Height / 2))
        using (var tb = new SolidBrush(Color.FromArgb(41, c.Fg)))
            g.FillPath(tb, track);
        if (media is { Duration.Ticks: > 0 } && media.Progress > 0.005)
        {
            using var done = PanelIcons.RoundRect(new RectangleF(bar.X, bar.Y, (float)(bar.Width * media.Progress), bar.Height), bar.Height / 2);
            using var ab = new SolidBrush(c.Accent);
            g.FillPath(ab, done);
        }
        if (!Spec.Bool("buttons", true)) return;
        var size = c.IconSize * 1.15f;
        var cy = r.Bottom - pad - size / 2;
        Buttons(g, c, x + w / 2 - size * 2.7f, cy, size, size * 1.2f, 2f, size * 0.5f);
    }

    public override float ActivityWidth(PanelContext c) => Math.Min(360 * c.Scale, c.H + c.Gap * 2 + c.Measure(Title(c), c.Font) + c.IconSize * 2);

    public override void PaintActivity(Graphics g, RectangleF r, PanelContext c)
    {
        var s = c.H * 0.72f;
        PaintCover(g, new RectangleF(r.X - c.Gap * 0.4f, r.Y + (r.Height - s) / 2, s, s), c);
        var x = r.X + s + c.Gap;
        var e = c.IconSize * 0.9f;
        using (var fg = new SolidBrush(c.Fg))
        using (var ell = (StringFormat)PanelContext.Left.Clone())
        {
            ell.Trimming = StringTrimming.EllipsisCharacter;
            g.DrawString(Title(c), c.Font, fg, new RectangleF(x, r.Y, Math.Max(0, r.Right - x - e - c.Gap), r.Height), ell);
        }
        PaintEq(g, new RectangleF(r.Right - e, r.Y + (r.Height - e) / 2, e, e), c);
    }

    public bool TileNeedsFrames(PanelContext c) => Playing(c);
}

internal static class Keys
{
    public static void ShowDesktop()
    {
        keybd_event(0x5B, 0, 0, 0);
        keybd_event(0x44, 0, 0, 0);
        keybd_event(0x44, 0, 2, 0);
        keybd_event(0x5B, 0, 2, 0);
    }

    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, nuint extra);
}
