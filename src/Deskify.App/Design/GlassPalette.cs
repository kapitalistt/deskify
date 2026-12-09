using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Deskify.Design;

public static class GlassPalette
{
    public static void Apply(bool dark, double panelOpacity)
    {
        var o = Math.Clamp(panelOpacity, 0, 1);
        var res = Application.Current.Resources;

        Color top = dark ? Rgb(0x34, 0x35, 0x3C) : Rgb(0xFF, 0xFF, 0xFF);
        Color bottom = dark ? Rgb(0x22, 0x23, 0x28) : Rgb(0xF4, 0xF5, 0xF8);
        Color hoverTop = dark ? Rgb(0x40, 0x41, 0x48) : Rgb(0xFF, 0xFF, 0xFF);
        Color hoverBottom = dark ? Rgb(0x2C, 0x2D, 0x33) : Rgb(0xEE, 0xEF, 0xF3);
        Color rim = dark ? Rgb(0xFF, 0xFF, 0xFF) : Rgb(0x00, 0x00, 0x00);

        Set(res, "DkPanelBrush", top, Alpha(o), bottom, Alpha(o));
        Set(res, "DkPanelHoverBrush", hoverTop, Alpha(Math.Min(1, o + 0.15)), hoverBottom, Alpha(Math.Min(1, o + 0.15)));
        Set(res, "DkPanelPressedBrush", top, Alpha(Math.Max(0, o - 0.1)), bottom, Alpha(Math.Max(0, o - 0.1)));
        Set(res, "DkSidebarBrush", top, Alpha(o * 0.75), bottom, Alpha(o * 0.75));
        Set(res, "DkPanelBorderBrush", rim, dark ? (byte)0x2E : (byte)0x14, rim, dark ? (byte)0x0C : (byte)0x08);
        if (res["DkSelectedBrush"] is SolidColorBrush sel)
            sel.Color = dark ? Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x12, 0, 0, 0);
    }

    private static byte Alpha(double opacity) => (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255);
    private static Color Rgb(byte r, byte g, byte b) => Color.FromArgb(255, r, g, b);

    private static void Set(ResourceDictionary res, string key, Color top, byte topAlpha, Color bottom, byte bottomAlpha)
    {
        if (res[key] is not LinearGradientBrush b || b.GradientStops.Count < 2) return;
        b.GradientStops[0].Color = Color.FromArgb(topAlpha, top.R, top.G, top.B);
        b.GradientStops[1].Color = Color.FromArgb(bottomAlpha, bottom.R, bottom.G, bottom.B);
    }
}
