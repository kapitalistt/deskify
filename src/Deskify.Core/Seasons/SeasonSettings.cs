namespace Deskify.Core.Seasons;

public enum EffectKind { Snow, Rain, Leaves, Blossom }

public sealed class SeasonSettings
{
    public const string ModuleId = "seasons";

    public bool Enabled { get; set; }
    public string Effect { get; set; } = "auto";
    public string Hemisphere { get; set; } = "north";
    public double Intensity { get; set; } = 0.5;
    public double Size { get; set; } = 1;
    public double Speed { get; set; } = 1;
    public double Wind { get; set; }
    public bool Gusts { get; set; } = true;
    public double Opacity { get; set; } = 0.9;
    public string Color { get; set; } = "";
    public string Layer { get; set; } = "over";
    public bool CollideWidgets { get; set; } = true;
    public bool LandOnWindows { get; set; } = true;
    public bool LandOnGround { get; set; } = true;
    public bool Settle { get; set; } = true;
    public bool Melt { get; set; } = true;
    public bool CursorPlay { get; set; } = true;
    public bool Variable { get; set; }
    public bool WiltPetals { get; set; } = true;
    public bool BehindTaskbar { get; set; }
    public bool ShowInScreenshots { get; set; }
    public string FrameRate { get; set; } = "screen";
    public bool SaveOnBattery { get; set; } = true;
    public bool PauseFullscreen { get; set; } = true;
    public bool PauseBatterySaver { get; set; } = true;

    public SeasonSettings Normalize()
    {
        Effect = Effect is "snow" or "rain" or "leaves" or "blossom" ? Effect : "auto";
        Hemisphere = Hemisphere == "south" ? "south" : "north";
        Layer = Layer == "desktop" ? "desktop" : "over";
        FrameRate = FrameRate is "60" or "30" ? FrameRate : "screen";
        Intensity = Math.Clamp(double.IsFinite(Intensity) ? Intensity : 0.5, 0, 1);
        Size = Math.Clamp(double.IsFinite(Size) ? Size : 1, 0.5, 2);
        Speed = Math.Clamp(double.IsFinite(Speed) ? Speed : 1, 0.3, 2.5);
        Wind = Math.Clamp(double.IsFinite(Wind) ? Wind : 0, -1, 1);
        Opacity = Math.Clamp(double.IsFinite(Opacity) ? Opacity : 0.9, 0.2, 1);
        Color ??= "";
        if (Color.Length > 0 && !TryParseColor(Color, out _)) Color = "";
        return this;
    }

    public static bool TryParseColor(string hex, out (byte R, byte G, byte B) rgb)
    {
        rgb = default;
        var h = hex.TrimStart('#');
        if (h.Length != 6 || !uint.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out var v)) return false;
        rgb = ((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }
}

public static class SeasonCalendar
{
    public static EffectKind ForDate(DateTime date, bool southern = false)
    {
        var m = date.Month;
        if (southern) m = (m + 5) % 12 + 1;
        return m switch
        {
            12 or 1 or 2 => EffectKind.Snow,
            3 or 4 or 5 => EffectKind.Blossom,
            6 or 7 or 8 => EffectKind.Rain,
            _ => EffectKind.Leaves,
        };
    }

    public static EffectKind Resolve(SeasonSettings s, DateTime now) => s.Effect switch
    {
        "snow" => EffectKind.Snow,
        "rain" => EffectKind.Rain,
        "leaves" => EffectKind.Leaves,
        "blossom" => EffectKind.Blossom,
        _ => ForDate(now, s.Hemisphere == "south"),
    };

    public static string Name(EffectKind k) => k switch
    {
        EffectKind.Snow => "Snow",
        EffectKind.Rain => "Rain",
        EffectKind.Leaves => "Falling leaves",
        _ => "Blossom",
    };
}
