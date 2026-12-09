using Deskify.Core.Design;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Deskify.Design.Surfaces;

public sealed class SurfaceBrushes
{
    public required Brush Background { get; init; }
    public required Brush Border { get; init; }
    public required SolidColorBrush Primary { get; init; }
    public required SolidColorBrush Secondary { get; init; }
    public required SolidColorBrush Subtle { get; init; }
    public required SolidColorBrush Highlight { get; init; }

    public static Color ToColor(Argb c) => Color.FromArgb(c.A, c.R, c.G, c.B);
    public static Color ToColor(string hex, double opacity = 1) =>
        ToColor(ColorUtil.Parse(hex, new Argb(255, 128, 128, 128)).WithAlpha(opacity));

    public static Color CurrentAccent() =>
        Application.Current.Resources.TryGetValue("SystemAccentColor", out var v) && v is Color c ? c : Color.FromArgb(255, 0x7C, 0xA0, 0xFF);

    public static SurfaceBrushes From(SurfaceStyle s)
    {
        Brush background = s.Material switch
        {
            SurfaceMaterial.Blurred => new AcrylicBrush
            {
                TintColor = ToColor(s.Background),
                TintOpacity = s.BackgroundOpacity,
                TintLuminosityOpacity = Math.Max(0.1, s.BackgroundOpacity * 0.8),
                FallbackColor = ToColor(s.Background, Math.Max(0.6, s.BackgroundOpacity)),
            },
            _ => new SolidColorBrush(ToColor(s.Background, s.BackgroundOpacity)),
        };
        var fg = ToColor(s.Foreground);
        return new SurfaceBrushes
        {
            Background = background,
            Border = LitEdge(s),
            Primary = new SolidColorBrush(fg),
            Secondary = new SolidColorBrush(ToColor(s.Foreground, s.SecondaryOpacity)),
            Subtle = new SolidColorBrush(ToColor(s.Foreground, 0.16)),
            Highlight = new SolidColorBrush(s.UseAccent ? CurrentAccent() : ToColor(s.Highlight)),
        };
    }

    private static Brush LitEdge(SurfaceStyle s)
    {
        if (s.BorderOpacity <= 0) return new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var b = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(0, 1) };
        b.GradientStops.Add(new GradientStop { Offset = 0, Color = ToColor(s.Border, Math.Min(1, s.BorderOpacity * 2.4)) });
        b.GradientStops.Add(new GradientStop { Offset = 0.3, Color = ToColor(s.Border, s.BorderOpacity) });
        b.GradientStops.Add(new GradientStop { Offset = 1, Color = ToColor(s.Border, s.BorderOpacity * 0.5) });
        return b;
    }
}
