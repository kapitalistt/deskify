using System.Text.Json.Serialization;

namespace Deskify.Core.Design;

public enum SurfacePreset { Standard, Transparent, Acrylic, Outline, Solid }

public enum SurfaceMaterial { Tinted, Blurred, None }

public sealed class SurfaceStyle
{
    [JsonConverter(typeof(JsonStringEnumConverter<SurfacePreset>))]
    public SurfacePreset Preset { get; set; } = SurfacePreset.Standard;

    [JsonConverter(typeof(JsonStringEnumConverter<SurfaceMaterial>))]
    public SurfaceMaterial Material { get; set; } = SurfaceMaterial.Tinted;

    public string Background { get; set; } = "#26272C";
    public double BackgroundOpacity { get; set; } = 0.4;
    public string Border { get; set; } = "#FFFFFF";
    public double BorderOpacity { get; set; } = 0.12;
    public double BorderWidth { get; set; } = 1;
    public double CornerRadius { get; set; } = 18;
    public string Foreground { get; set; } = "#F3F4F7";
    public double SecondaryOpacity { get; set; } = 0.62;
    public bool UseAccent { get; set; }
    public string Highlight { get; set; } = "#FFFFFF";
    public string? FontFamily { get; set; }
    public double Scale { get; set; } = 1.0;
    public double Spacing { get; set; } = 1.0;
    public bool Shadow { get; set; } = true;

    public const double MinScale = 0.75, MaxScale = 1.5, MinSpacing = 0.5, MaxSpacing = 2.0;

    public SurfaceStyle Clone() => (SurfaceStyle)MemberwiseClone();

    public SurfaceStyle Normalize()
    {
        BackgroundOpacity = Math.Round(Math.Clamp(BackgroundOpacity, 0, 1), 3);
        BorderOpacity = Math.Round(Math.Clamp(BorderOpacity, 0, 1), 3);
        BorderWidth = Math.Round(Math.Clamp(BorderWidth, 0, 4), 2);
        CornerRadius = Math.Round(Math.Clamp(CornerRadius, 0, 40), 1);
        SecondaryOpacity = Math.Round(Math.Clamp(SecondaryOpacity, 0.2, 1), 3);
        Scale = Math.Round(Math.Clamp(Scale, MinScale, MaxScale), 3);
        Spacing = Math.Round(Math.Clamp(Spacing, MinSpacing, MaxSpacing), 3);
        if (!ColorUtil.TryParse(Background, out _)) Background = "#26272C";
        if (!ColorUtil.TryParse(Border, out _)) Border = "#FFFFFF";
        if (!ColorUtil.TryParse(Foreground, out _)) Foreground = "#F3F4F7";
        if (!ColorUtil.TryParse(Highlight, out _)) Highlight = "#FFFFFF";
        return this;
    }

    public static SurfaceStyle FromPreset(SurfacePreset preset, bool dark = true, SurfaceStyle? keep = null)
    {
        var fg = dark ? "#F3F4F7" : "#16171B";
        var s = preset switch
        {
            SurfacePreset.Standard => new SurfaceStyle
            {
                Material = SurfaceMaterial.Tinted,
                Background = dark ? "#26272C" : "#F6F7FA", BackgroundOpacity = 0.4,
                Border = dark ? "#FFFFFF" : "#000000", BorderOpacity = 0.12, BorderWidth = 1,
                CornerRadius = 18, Shadow = true,
            },
            SurfacePreset.Transparent => new SurfaceStyle
            {
                Material = SurfaceMaterial.None,
                Background = dark ? "#000000" : "#FFFFFF", BackgroundOpacity = 0,
                Border = dark ? "#FFFFFF" : "#000000", BorderOpacity = 0, BorderWidth = 0,
                CornerRadius = 18, Shadow = false,
            },
            SurfacePreset.Acrylic => new SurfaceStyle
            {
                Material = SurfaceMaterial.Blurred,
                Background = dark ? "#202127" : "#F3F4F8", BackgroundOpacity = 0.45,
                Border = dark ? "#FFFFFF" : "#FFFFFF", BorderOpacity = dark ? 0.10 : 0.6, BorderWidth = 1,
                CornerRadius = 18, Shadow = true,
            },
            SurfacePreset.Outline => new SurfaceStyle
            {
                Material = SurfaceMaterial.None,
                Background = dark ? "#000000" : "#FFFFFF", BackgroundOpacity = 0.08,
                Border = dark ? "#FFFFFF" : "#000000", BorderOpacity = 0.55, BorderWidth = 1.5,
                CornerRadius = 18, Shadow = false,
            },
            _ => new SurfaceStyle
            {
                Material = SurfaceMaterial.Tinted,
                Background = dark ? "#1A1B20" : "#FFFFFF", BackgroundOpacity = 1,
                Border = dark ? "#FFFFFF" : "#000000", BorderOpacity = 0.06, BorderWidth = 1,
                CornerRadius = 16, Shadow = true,
            },
        };
        s.Preset = preset;
        s.Foreground = fg;
        s.Highlight = fg;
        if (keep is not null)
        {
            s.FontFamily = keep.FontFamily;
            s.Scale = keep.Scale;
            s.Spacing = keep.Spacing;
            s.UseAccent = keep.UseAccent;
        }
        return s;
    }
}
