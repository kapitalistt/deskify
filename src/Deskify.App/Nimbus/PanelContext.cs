using System.Drawing;
using System.Drawing.Text;
using Deskify.Core.Nimbus;
using Deskify.Core.Nimbus.Sensors;

namespace Deskify.Nimbus;

internal sealed record LiveData(MediaNow? Media, VolumeNow? Volume, WeatherNowInfo? Weather)
{
    public static readonly LiveData Empty = new(null, null, null);
}

internal sealed record MediaNow(string Title, string Artist, bool Playing, TimeSpan Position, TimeSpan Duration, long StampMs, byte[]? Thumb, int Version)
{
    public double Progress
    {
        get
        {
            if (Duration <= TimeSpan.Zero) return 0;
            var pos = Position + (Playing ? TimeSpan.FromMilliseconds(Environment.TickCount64 - StampMs) : TimeSpan.Zero);
            return Math.Clamp(pos / Duration, 0, 1);
        }
    }
}

internal sealed record VolumeNow(double Level, bool Muted);

internal sealed record WeatherNowInfo(double Temperature, int Code, bool IsDay, string Description, bool Fahrenheit);

internal interface IPanelCommands
{
    void Media(string action);
    void ToggleMute();
    void Launch(string command);
}

internal sealed class PanelContext : IDisposable
{
    public required SensorHub Hub { get; init; }
    public required IPanelCommands Commands { get; init; }
    public LiveData Live { get; set; } = LiveData.Empty;
    public NimbusLayout Layout { get; set; } = new();
    public NimbusPalette Pal { get; set; } = NimbusPalettes.Preset("obsidian");
    public string Style { get; private set; } = NimbusNames.Segments;
    public float Scale { get; private set; } = 1;
    public double Time { get; set; }

    public Font Font { get; private set; } = null!;
    public Font Small { get; private set; } = null!;
    public Font Big { get; private set; } = null!;
    public Font Tiny { get; private set; } = null!;
    public float H { get; private set; }
    public float Pad { get; private set; }
    public float IconSize { get; private set; }
    public float Gap { get; private set; }

    private readonly Bitmap _probe = new(1, 1);
    private readonly Graphics _measure;
    private readonly Dictionary<(string, Font), float> _widths = [];
    private string _fontKey = "";

    public static readonly StringFormat Left = Make(StringAlignment.Near);
    public static readonly StringFormat Right = Make(StringAlignment.Far);
    public static readonly StringFormat Center = Make(StringAlignment.Center);

    private static StringFormat Make(StringAlignment a)
    {
        var f = (StringFormat)StringFormat.GenericTypographic.Clone();
        f.Alignment = a;
        f.LineAlignment = StringAlignment.Center;
        f.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
        f.Trimming = StringTrimming.None;
        return f;
    }

    public PanelContext()
    {
        _measure = Graphics.FromImage(_probe);
        _measure.TextRenderingHint = TextRenderingHint.AntiAlias;
    }

    public void Configure(NimbusLayout layout, string style, float scale)
    {
        Layout = layout;
        Style = style;
        Scale = scale;
        var t = layout.Theme;
        var key = $"{t.Font}|{t.FontSize}|{t.Bold}|{scale}";
        if (key != _fontKey)
        {
            _fontKey = key;
            DisposeFonts();
            var family = FontFamilyOr(t.Font);
            var fs = (float)Math.Max(6, t.FontSize) * scale;
            Font = new Font(family, Math.Max(8, fs), t.Bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            Small = new Font(family, Math.Max(7, fs * 0.86f), FontStyle.Regular, GraphicsUnit.Pixel);
            Big = new Font(family, Math.Max(10, fs * 1.7f), FontStyle.Bold, GraphicsUnit.Pixel);
            Tiny = new Font(family, Math.Max(7, fs * 0.76f), FontStyle.Bold, GraphicsUnit.Pixel);
            _widths.Clear();
        }
        var k = style == NimbusNames.Overlay ? 0.82f : 1f;
        H = MathF.Round((style == NimbusNames.Island ? 34 : 30) * scale * k);
        Pad = 10 * scale * k;
        IconSize = 15 * scale * k;
        Gap = 6 * scale;
    }

    private static string FontFamilyOr(string name)
    {
        try
        {
            using var f = new FontFamily(string.IsNullOrWhiteSpace(name) ? "Segoe UI" : name);
            return f.Name;
        }
        catch (ArgumentException) { return "Segoe UI"; }
    }

    public float Measure(string text, Font font)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        if (_widths.TryGetValue((text, font), out var w)) return w;
        w = _measure.MeasureString(text, font, PointF.Empty, Left).Width;
        if (_widths.Count > 2000) _widths.Clear();
        return _widths[(text, font)] = w;
    }

    public float TextHeight(Font font) => font.GetHeight(_measure);

    public static Color C(Core.Design.Argb c, double alpha = 1) => Color.FromArgb((int)Math.Round(c.A * Math.Clamp(alpha, 0, 1)), c.R, c.G, c.B);

    public Color Fg => C(Pal.Fg);
    public Color Muted => C(Pal.Muted);
    public Color Accent => C(Pal.Accent);

    private void DisposeFonts()
    {
        Font?.Dispose(); Small?.Dispose(); Big?.Dispose(); Tiny?.Dispose();
    }

    public void Dispose()
    {
        DisposeFonts();
        _measure.Dispose();
        _probe.Dispose();
    }
}
