using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Deskify.Nimbus;

internal static class Shadows
{
    private const int Rings = 6;
    private readonly record struct Key(int Radius10, int Scale100, int Alpha);
    private static readonly Dictionary<Key, (Bitmap Tile, int Edge)> Cache = [];

    public static float Spread(float scale) => Rings * 1.6f * scale;

    public static void Draw(Graphics g, RectangleF rect, float radius, float scale, int alpha)
    {
        if (alpha <= 0) return;
        var spread = Spread(scale);
        var box = new RectangleF(rect.X - spread, rect.Y - spread + 2.5f * scale, rect.Width + spread * 2, rect.Height + spread * 2);
        radius = Math.Max(0, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2));
        var (tile, e) = Tile(radius, scale, alpha);
        if (box.Width < 2 * e + 1 || box.Height < 2 * e + 1)
        {
            Direct(g, rect with { Y = rect.Y + 2.5f * scale }, radius, scale, alpha);
            return;
        }
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.CompositingQuality = CompositingQuality.HighSpeed;
        float x0 = box.X, x1 = box.X + e, x2 = box.Right - e, y0 = box.Y, y1 = box.Y + e, y2 = box.Bottom - e;
        int t = tile.Width;
        Part(g, tile, new RectangleF(x0, y0, e, e), new Rectangle(0, 0, e, e));
        Part(g, tile, new RectangleF(x2, y0, e, e), new Rectangle(t - e, 0, e, e));
        Part(g, tile, new RectangleF(x0, y2, e, e), new Rectangle(0, t - e, e, e));
        Part(g, tile, new RectangleF(x2, y2, e, e), new Rectangle(t - e, t - e, e, e));
        Part(g, tile, new RectangleF(x1, y0, x2 - x1, e), new Rectangle(e, 0, 1, e));
        Part(g, tile, new RectangleF(x1, y2, x2 - x1, e), new Rectangle(e, t - e, 1, e));
        Part(g, tile, new RectangleF(x0, y1, e, y2 - y1), new Rectangle(0, e, e, 1));
        Part(g, tile, new RectangleF(x2, y1, e, y2 - y1), new Rectangle(t - e, e, e, 1));
        Part(g, tile, new RectangleF(x1, y1, x2 - x1, y2 - y1), new Rectangle(e, e, 1, 1));
        g.Restore(state);
    }

    private static void Part(Graphics g, Bitmap tile, RectangleF dst, Rectangle src)
    {
        if (dst.Width <= 0 || dst.Height <= 0) return;
        g.DrawImage(tile, dst, src, GraphicsUnit.Pixel);
    }

    private static (Bitmap, int) Tile(float radius, float scale, int alpha)
    {
        var key = new Key((int)Math.Round(radius * 10), (int)Math.Round(scale * 100), alpha);
        if (Cache.TryGetValue(key, out var hit)) return hit;
        if (Cache.Count > 96)
        {
            foreach (var v in Cache.Values) v.Tile.Dispose();
            Cache.Clear();
        }
        var spread = Spread(scale);
        var e = (int)Math.Ceiling(radius + spread) + 2;
        var size = 2 * e + 1;
        var tile = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(tile))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var inner = new RectangleF(spread, spread, size - 2 * spread, size - 2 * spread);
            Direct(g, inner, radius, scale, alpha);
        }
        Cache[key] = (tile, e);
        return (tile, e);
    }

    private static void Direct(Graphics g, RectangleF rect, float radius, float scale, int alpha)
    {
        using var b = new SolidBrush(Color.FromArgb(Math.Min(255, alpha), 0, 0, 0));
        for (int i = Rings; i > 0; i--)
        {
            var sp = i * 1.6f * scale;
            var r = new RectangleF(rect.X - sp, rect.Y - sp, rect.Width + sp * 2, rect.Height + sp * 2);
            using var path = PanelIcons.RoundRect(r, radius + sp);
            g.FillPath(b, path);
        }
    }
}
