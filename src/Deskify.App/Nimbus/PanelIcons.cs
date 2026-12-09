using System.Drawing;
using System.Drawing.Drawing2D;

namespace Deskify.Nimbus;

internal static class PanelIcons
{
    public static readonly string[] Names =
    [
        "cpu", "gpu", "ram", "temp", "disk", "net", "bars", "speaker", "clock", "calendar", "battery", "bolt", "monitor",
        "keyboard", "gauge", "note", "sun", "moon", "cloud", "rain", "snow", "storm", "fog", "logo", "play", "pause", "next", "prev",
    ];

    public static void Draw(Graphics g, string name, RectangleF r, Color color, double? level = null, float stroke = 1.9f)
    {
        var s = r.Width / 16f;
        using var pen = new Pen(color, Math.Max(1f, stroke * s * 0.95f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);
        var state = g.Save();
        g.TranslateTransform(r.X, r.Y);
        g.ScaleTransform(s, s);
        pen.Width /= s;
        try { Paint(g, name, pen, fill, color, level); }
        finally { g.Restore(state); }
    }

    private static Color Dim(Color c) => Color.FromArgb(c.A * 32 / 100, c);

    private static void Paint(Graphics g, string name, Pen pen, Brush fill, Color color, double? level)
    {
        switch (name)
        {
            case "cpu":
                Round(g, pen, 3.5f, 3.5f, 9, 9, 2);
                g.FillRectangle(fill, 6.2f, 6.2f, 3.6f, 3.6f);
                foreach (var p in new[] { 6f, 10f })
                {
                    g.DrawLine(pen, p, 1, p, 3.5f); g.DrawLine(pen, p, 12.5f, p, 15);
                    g.DrawLine(pen, 1, p, 3.5f, p); g.DrawLine(pen, 12.5f, p, 15, p);
                }
                break;
            case "gpu":
                Round(g, pen, 1.5f, 4, 13, 8, 1.8f);
                g.DrawEllipse(pen, 7.5f, 5.6f, 4.8f, 4.8f);
                g.DrawLine(pen, 4, 6.5f, 4, 9.5f);
                g.DrawLine(pen, 3, 12, 3, 14);
                break;
            case "ram":
                Round(g, pen, 1.5f, 4.5f, 13, 6, 1.2f);
                for (int i = 0; i < 4; i++) g.DrawLine(pen, 4 + i * 2.7f, 10.5f, 4 + i * 2.7f, 12.8f);
                g.FillRectangle(fill, 4, 6.5f, 2.2f, 2);
                g.FillRectangle(fill, 9.8f, 6.5f, 2.2f, 2);
                break;
            case "temp":
            {
                using var path = new GraphicsPath();
                path.AddArc(6, 1.2f, 4, 4, 180, 180);
                path.AddLine(10, 3.2f, 10, 9.6f);
                path.AddArc(4.5f, 8.6f, 7, 7, -55, 290);
                path.CloseFigure();
                g.DrawPath(pen, path);
                var lv = Math.Clamp(level ?? 0.5, 0, 1);
                g.FillEllipse(fill, 6.3f, 10.4f, 3.4f, 3.4f);
                var top = 10.6f - (float)(lv * 7);
                g.DrawLine(pen, 8, 11, 8, Math.Min(11, top));
                break;
            }
            case "disk":
                Round(g, pen, 2, 3, 12, 10, 2);
                g.DrawLine(pen, 2, 9.3f, 14, 9.3f);
                g.FillEllipse(fill, 10.4f, 10.4f, 1.8f, 1.8f);
                break;
            case "net":
                g.DrawLine(pen, 5, 2, 5, 13); g.DrawLine(pen, 2.2f, 10.2f, 5, 13); g.DrawLine(pen, 7.8f, 10.2f, 5, 13);
                g.DrawLine(pen, 11, 14, 11, 3); g.DrawLine(pen, 8.2f, 5.8f, 11, 3); g.DrawLine(pen, 13.8f, 5.8f, 11, 3);
                break;
            case "bars":
            {
                var lv = level ?? 1;
                using var dim = new SolidBrush(Dim(color));
                for (int i = 0; i < 4; i++)
                {
                    var h = 3.5f + i * 3.2f;
                    var on = lv > i / 4.0 + 0.01;
                    g.FillRectangle(on ? fill : dim, 1.6f + i * 3.6f, 14 - h, 2.4f, h);
                }
                break;
            }
            case "speaker":
            {
                using var body = new GraphicsPath();
                body.AddPolygon([new PointF(2, 6), new PointF(5, 6), new PointF(8.5f, 2.8f), new PointF(8.5f, 13.2f), new PointF(5, 10), new PointF(2, 10)]);
                g.DrawPath(pen, body);
                var lv = level ?? 0.7;
                if (lv <= 0.001)
                {
                    g.DrawLine(pen, 11, 6, 14.5f, 9.5f); g.DrawLine(pen, 14.5f, 6, 11, 9.5f);
                }
                else
                {
                    using var dimPen = new Pen(Dim(color), pen.Width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    g.DrawArc(pen, 7.5f, 5, 6, 6, -50, 100);
                    g.DrawArc(lv > 0.5 ? pen : dimPen, 6.2f, 2.5f, 9, 11, -50, 100);
                }
                break;
            }
            case "clock":
                g.DrawEllipse(pen, 1.8f, 1.8f, 12.4f, 12.4f);
                g.DrawLine(pen, 8, 4.6f, 8, 8); g.DrawLine(pen, 8, 8, 10.6f, 9.6f);
                break;
            case "calendar":
                Round(g, pen, 2, 3, 12, 11, 2);
                g.DrawLine(pen, 2, 6.6f, 14, 6.6f);
                g.DrawLine(pen, 5.5f, 1.5f, 5.5f, 4); g.DrawLine(pen, 10.5f, 1.5f, 10.5f, 4);
                g.FillRectangle(fill, 5, 8.8f, 2, 2);
                break;
            case "battery":
            {
                Round(g, pen, 1.5f, 4.5f, 11.5f, 7, 1.6f);
                g.FillRectangle(fill, 13.6f, 6.5f, 1.4f, 3);
                var lv = Math.Clamp(level ?? 1, 0, 1);
                if (lv > 0.02) g.FillRectangle(fill, 3.2f, 6.2f, (float)(8.1 * lv), 3.6f);
                break;
            }
            case "bolt":
                g.FillPolygon(fill, [new PointF(9.5f, 1), new PointF(3.2f, 9), new PointF(7.4f, 9), new PointF(6.3f, 15), new PointF(12.8f, 6.8f), new PointF(8.6f, 6.8f)]);
                break;
            case "monitor":
                Round(g, pen, 1.5f, 2.5f, 13, 9, 1.6f);
                g.DrawLine(pen, 8, 11.5f, 8, 14); g.DrawLine(pen, 5, 14, 11, 14);
                break;
            case "keyboard":
                Round(g, pen, 1, 4, 14, 8.5f, 1.6f);
                for (int i = 0; i < 4; i++) g.FillRectangle(fill, 3.2f + i * 2.6f, 6.3f, 1.4f, 1.4f);
                g.DrawLine(pen, 5, 10, 11, 10);
                break;
            case "gauge":
                g.DrawArc(pen, 1.8f, 3, 12.4f, 12.4f, 160, 220);
                g.DrawLine(pen, 8, 9.2f, 8 + (float)(4.5 * Math.Cos(Math.PI * (1.15 - 1.3 * (level ?? 0.6)))), 9.2f - (float)(4.5 * Math.Sin(Math.PI * (1.15 - 1.3 * (level ?? 0.6)))));
                break;
            case "note":
                g.FillEllipse(fill, 2.5f, 10, 4.6f, 3.8f);
                g.FillEllipse(fill, 9, 8.6f, 4.6f, 3.8f);
                g.DrawLine(pen, 6.6f, 12, 6.6f, 3.4f); g.DrawLine(pen, 13.1f, 10.5f, 13.1f, 2);
                g.DrawLine(pen, 6.6f, 3.4f, 13.1f, 2);
                break;
            case "sun":
                g.DrawEllipse(pen, 4.8f, 4.8f, 6.4f, 6.4f);
                for (int i = 0; i < 8; i++)
                {
                    var a = i * Math.PI / 4;
                    g.DrawLine(pen, 8 + (float)(5.4 * Math.Cos(a)), 8 + (float)(5.4 * Math.Sin(a)), 8 + (float)(7 * Math.Cos(a)), 8 + (float)(7 * Math.Sin(a)));
                }
                break;
            case "moon":
            {
                using var path = new GraphicsPath();
                path.AddArc(2, 2, 12, 12, 70, 250);
                path.AddArc(6.5f, 1, 8.5f, 8.5f, 180, -200);
                g.DrawPath(pen, path);
                break;
            }
            case "cloud":
                Cloud(g, pen, 0);
                break;
            case "rain":
                Cloud(g, pen, -2.5f);
                for (int i = 0; i < 3; i++) g.DrawLine(pen, 5 + i * 3, 11.5f, 4 + i * 3, 14.5f);
                break;
            case "snow":
                Cloud(g, pen, -2.5f);
                for (int i = 0; i < 3; i++) g.FillEllipse(fill, 4.2f + i * 3, 12 + (i % 2) * 1.6f, 1.8f, 1.8f);
                break;
            case "storm":
                Cloud(g, pen, -2.5f);
                g.FillPolygon(fill, [new PointF(8.6f, 9.5f), new PointF(6, 13), new PointF(7.8f, 13), new PointF(7, 16), new PointF(10.4f, 11.8f), new PointF(8.6f, 11.8f)]);
                break;
            case "fog":
                for (int i = 0; i < 3; i++) g.DrawLine(pen, 2 + (i % 2) * 2, 5 + i * 3.4f, 14 - ((i + 1) % 2) * 2, 5 + i * 3.4f);
                break;
            case "logo":
                Cloud(g, pen, 0);
                g.DrawLine(pen, 5, 12.8f, 11, 12.8f);
                break;
            case "play":
                g.FillPolygon(fill, [new PointF(4.5f, 2.5f), new PointF(13, 8), new PointF(4.5f, 13.5f)]);
                break;
            case "pause":
                g.FillRectangle(fill, 4, 3, 2.8f, 10); g.FillRectangle(fill, 9.2f, 3, 2.8f, 10);
                break;
            case "next":
                g.FillPolygon(fill, [new PointF(2.5f, 3), new PointF(9.5f, 8), new PointF(2.5f, 13)]);
                g.FillRectangle(fill, 10.5f, 3, 2.4f, 10);
                break;
            case "prev":
                g.FillPolygon(fill, [new PointF(13.5f, 3), new PointF(6.5f, 8), new PointF(13.5f, 13)]);
                g.FillRectangle(fill, 3.1f, 3, 2.4f, 10);
                break;
        }
    }

    private static void Cloud(Graphics g, Pen pen, float dy)
    {
        using var path = new GraphicsPath();
        path.AddArc(1.5f, 6.5f + dy, 6, 6, 90, 180);
        path.AddArc(4, 3 + dy, 7, 7, 200, 130);
        path.AddArc(8.6f, 5.8f + dy, 6.4f, 6.4f, 260, 190);
        path.CloseFigure();
        g.DrawPath(pen, path);
    }

    private static void Round(Graphics g, Pen pen, float x, float y, float w, float h, float r)
    {
        using var path = RoundRect(new RectangleF(x, y, w, h), r);
        g.DrawPath(pen, path);
    }

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        radius = Math.Max(0, Math.Min(radius, Math.Min(r.Width, r.Height) / 2));
        if (radius < 0.01f) { path.AddRectangle(r); return path; }
        var d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static string ForWeather(Deskify.Core.Weather.Sky sky, bool day) => sky switch
    {
        Deskify.Core.Weather.Sky.Clear => day ? "sun" : "moon",
        Deskify.Core.Weather.Sky.Rain or Deskify.Core.Weather.Sky.Drizzle => "rain",
        Deskify.Core.Weather.Sky.Snow => "snow",
        Deskify.Core.Weather.Sky.Thunder => "storm",
        Deskify.Core.Weather.Sky.Fog => "fog",
        _ => "cloud",
    };
}
