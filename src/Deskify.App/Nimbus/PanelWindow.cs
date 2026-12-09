using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Deskify.Core.Logging;
using Deskify.Core.Nimbus;

namespace Deskify.Nimbus;

internal sealed class PanelWindow : IDisposable
{
    private const string Src = "Nimbus";
    private const string ClassName = "DeskifyNimbusPanel";
    private static readonly uint AppBarMessage = RegisterWindowMessage("Deskify.Nimbus.AppBar");
    private static readonly uint TaskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private static WndProc? _proc;
    private static readonly Dictionary<IntPtr, PanelWindow> ByHandle = [];

    private readonly NimbusHost _host;
    public IntPtr Handle { get; private set; }
    public NimbusPanel Cfg { get; private set; } = new();
    public PanelContext Ctx { get; }
    public List<PanelItem> Items { get; private set; } = [];

    private readonly Spring _intro = new(0, "spring");
    private readonly Spring _vis = new(0, "smooth", 1.5);
    private readonly Spring _islW = new(0, "spring"), _islH = new(0, "spring");
    private readonly Spring _expand = new(0, "spring");
    private readonly Spring _edit = new(0, "smooth", 1.6);
    private double _introAt, _alertPhase;
    private PanelItem? _activity;
    private double _activityUntil;
    private PanelItem? _hoverItem;
    private bool _islandHovered, _tracking, _editMode;
    private Point? _dragFrom;
    private Point _dragOrigin;
    private int _x, _y, _w, _h;
    private float _m = 16;
    private float _dpi = 1;
    private bool _shown, _docked;
    private string _itemsKey = "";
    private bool _paintFailed;

    public bool Visible => _shown;
    public bool WantsShown { get; private set; }

    public PanelWindow(NimbusHost host)
    {
        _host = host;
        Ctx = new PanelContext { Hub = host.Hub, Commands = host.Commands };
        var hinst = GetModuleHandle(null);
        if (_proc is null)
        {
            _proc = StaticProc;
            var wc = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc),
                hInstance = hinst,
                hCursor = LoadCursor(IntPtr.Zero, 32512  ),
                lpszClassName = ClassName,
            };
            if (RegisterClassEx(ref wc) == 0 && Marshal.GetLastWin32Error() != 1410)
                Log.Warn(Src, $"Panel window class could not be registered ({Marshal.GetLastWin32Error()}).");
        }
        Handle = CreateWindowEx(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST, ClassName, "Deskify panel",
            WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, hinst, IntPtr.Zero);
        ByHandle[Handle] = this;
    }

    private NimbusLayout Layout => _host.Layout;
    private NimbusAnimations Anim => Layout.Animations;
    private bool Motion => Anim.Enabled && _host.SystemAnimations;
    private bool IsIsland => Cfg.Style == NimbusNames.Island;
    private double Now => _host.Time;
    private static readonly double CloseAt = double.TryParse(Environment.GetEnvironmentVariable("DESKIFY_ISLAND_CLOSE_AT"), System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;


    public void Apply(NimbusPanel cfg, bool restartIntro)
    {
        var styleChanged = Cfg.Style != cfg.Style;
        Cfg = cfg;
        var key = System.Text.Json.JsonSerializer.Serialize(cfg.Widgets, Core.Settings.SettingsService.JsonOptions);
        if (key != _itemsKey)
        {
            _itemsKey = key;
            Items = cfg.Widgets.Select(PanelItem.Create).OfType<PanelItem>().ToList();
            _hoverItem = null;
            _activity = null;
        }
        var (phys, speed) = Anim.Enabled ? (Anim.Physics, Anim.Speed) : ("snappy", 3.0);
        foreach (var s in new[] { _intro, _islW, _islH, _expand }) s.Configure(phys, speed);
        foreach (var it in Items)
        {
            it.Width.Configure(phys, speed);
            it.Hover.Configure("smooth", 1.4 * speed);
        }
        Configure();
        SetClickThrough();
        SyncExpansion();
        Relayout(force: true);
        if (restartIntro || styleChanged) RestartIntro();
    }

    private void Configure()
    {
        var mon = Monitor();
        _dpi = mon.Dpi / 96f;
        var scale = (float)Cfg.Scale * _dpi;
        Ctx.Layout = Layout;
        Ctx.Configure(Layout, Cfg.Style, scale);
        _m = Math.Max(6, (Layout.Theme.Shadow ? 18 : 4) * scale);
    }

    public void RestartIntro()
    {
        if (Motion && Anim.Intro != "none") { _intro.Set(0, true); _intro.Set(1); }
        else _intro.Set(1, true);
        _introAt = Now;
        _host.Wake();
    }

    public void SetEdit(bool on)
    {
        _editMode = on;
        _edit.Set(on ? 1 : 0);
        SetClickThrough();
        SyncExpansion();
        _host.Wake();
    }

    private void SetClickThrough()
    {
        var ex = GetWindowLongPtr(Handle, GWL_EXSTYLE);
        var want = Cfg.ClickThrough && !_editMode ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT;
        if (want != ex) SetWindowLongPtr(Handle, GWL_EXSTYLE, want);
    }


    public void FadeTo(bool visible)
    {
        WantsShown = visible;
        if (visible)
        {
            if (!_shown)
            {
                _vis.Set(Motion ? 0 : 1, true);
                _vis.Set(1);
                _shown = true;
                Relayout(force: true);
                ShowWindow(Handle, 8  );
                Log.Info(Src, $"Panel '{Cfg.Name}' ({Cfg.Style}) shown at {_x},{_y} size {_w}x{_h}.");
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                RestartIntro();
            }
            _vis.Set(1);
        }
        else _vis.Set(0, !Motion);
        _host.Wake();
    }

    private void HideNow()
    {
        _shown = false;
        _islandHovered = false;
        _hoverItem = null;
        SyncExpansion();
        ShowWindow(Handle, 0);
        RemoveAppBar();
    }


    public IEnumerable<PanelItem> VisibleItems => Items.Where(i => i.Visible(Ctx));

    public void OnData()
    {
        Ctx.Live = _host.Live;
        Ctx.Pal = _host.Palette;
        foreach (var it in Items) it.Refresh(Ctx);
        SyncExpansion();
        if (_shown) Relayout();
    }

    public void ShowActivity(string kind)
    {
        if (!IsIsland || !Cfg.IslandActivity || !_shown) return;
        var it = Items.FirstOrDefault(i => i.Type == kind);
        if (it is null || _expand.Target > 0.5) return;
        _activity = it;
        _activityUntil = Now + (kind == "volume" ? 2.0 : 3.2);
        _host.Wake();
    }

    private void SyncExpansion()
    {
        if (!IsIsland)
        {
            _islandHovered = false;
            _expand.Set(0);
            _activity = null;
            return;
        }
        var opened = Cfg.IslandPinned
            || (Cfg.ExpandOnHover && _islandHovered)
            || (Cfg.ExpandOnPlayback && Items.OfType<MediaItem>().Any(m => m.Playing(Ctx)));
        var expanded = opened && !_editMode && Items.Any(i => i.OnTile && i.Visible(Ctx));
        _expand.Set(expanded ? 1 : 0);
        if (expanded || !Cfg.IslandActivity) _activity = null;
    }


    public bool Tick(double dt)
    {
        if (!_shown) return false;
        Ctx.Time = Now;
        var moving = false;
        foreach (var s in new[] { _intro, _vis, _expand, _edit }) moving |= s.Step(dt);
        if (IsIsland && CloseAt > 0 && Now > CloseAt && Cfg.IslandPinned)
        {
            Cfg.IslandPinned = false;
            SyncExpansion();
        }
        if (IsIsland)
        {
            var (tw, th) = IslandTarget();
            if (_islW.Value == 0) { _islW.Set(tw, true); _islH.Set(th, true); }
            _islW.Set(tw);
            _islH.Set(th);
            moving |= _islW.Step(dt) | _islH.Step(dt);
            if (_activity is not null) moving = true;
            if (_expand.Value > 0.05) moving |= Items.OfType<MediaItem>().Any(m => m.TileNeedsFrames(Ctx));
        }
        foreach (var it in Items) moving |= it.Tick(dt) | (it.Visible(Ctx) && it.NeedsFrames(Ctx));
        if (Anim.Alerts && Motion && Items.Any(i => i.Level(Ctx) == "crit"))
        {
            _alertPhase += dt;
            moving = true;
        }
        if (Now - _introAt < 1.5 && Motion) moving = true;
        if (_vis.Target == 0 && _vis.Value < 0.01)
        {
            HideNow();
            return false;
        }
        Render();
        return moving || _edit.Value > 0.01;
    }


    private float GapPx => (float)Cfg.Gap * Ctx.Scale;
    private float Sep => (Cfg.Style == NimbusNames.Overlay ? 18 : 22) * Ctx.Scale;
    private float ChipWidth(PanelItem it) => it.CompactWidth(Ctx) + Ctx.Pad * 2;

    private (float W, float H) Envelope()
    {
        var items = VisibleItems.ToList();
        var c = Ctx;
        if (IsIsland)
        {
            var (cw, ch) = IslandCollapsed();
            var (ew, eh) = IslandExpanded();
            var aw = items.Select(i => i.ActivityWidth(c) + c.Pad * 2 + c.H).DefaultIfEmpty(0).Max();
            return (Math.Max(cw, Math.Max(ew, aw)), Math.Max(ch, Math.Max(eh, c.H * 1.18f)));
        }
        var reveal = Anim.HoverReveal ? items.Select(i => i.DetailWidth(c)).DefaultIfEmpty(0).Max() : 0;
        float w = Cfg.Style == NimbusNames.Segments
            ? items.Sum(ChipWidth) + GapPx * Math.Max(0, items.Count - 1) + reveal
            : items.Sum(i => i.CompactWidth(c)) + c.Pad * 2 + Sep * Math.Max(0, items.Count - 1) + reveal;
        return (Math.Max(w, c.H), c.H);
    }

    public void Relayout(bool force = false)
    {
        if (Handle == IntPtr.Zero) return;
        var (ew, eh) = Envelope();
        int w = (int)Math.Ceiling(ew + _m * 2), h = (int)Math.Ceiling(eh + _m * 2);
        if (IsIsland)
        {
            w += (int)(40 * Ctx.Scale);
            h += (int)(14 * Ctx.Scale);
        }
        var mon = Monitor();
        if (Cfg.Placement is "top" or "bottom" && _shown && Dock(mon, h)) return;
        RemoveAppBar();
        if (!force && Math.Abs(w - _w) < 2 && Math.Abs(h - _h) < 2) { w = _w; h = _h; }
        Place(mon, w, h);
    }

    private void Place(MonitorInfo mon, int w, int h)
    {
        var r = mon.Work;
        var parts = Cfg.Anchor.Split('-');
        var (v, hz) = (parts[0], parts.Length > 1 ? parts[1] : "center");
        var m = (int)_m;
        int ox = (int)Math.Round(Cfg.X * mon.Dpi / 96.0), oy = (int)Math.Round(Cfg.Y * mon.Dpi / 96.0);
        var x = hz switch { "left" => r.L + ox - m, "right" => r.R - w + m + ox, _ => r.L + (r.R - r.L - w) / 2 + ox };
        var y = v switch { "top" => r.T + oy - m, "bottom" => r.B - h + m + oy, _ => r.T + (r.B - r.T - h) / 2 + oy };
        _x = x; _y = y; _w = w; _h = h;
        _docked = false;
    }

    private string HAlign => Cfg.Anchor.Split('-') is { Length: > 1 } p ? p[1] : "center";
    private string VAlign => _docked ? Cfg.Placement : Cfg.Anchor.Split('-')[0];

    private float StartX(float total) => HAlign switch { "left" => _m, "right" => _w - _m - total, _ => (_w - total) / 2 };
    private float TopY(float h) => VAlign switch { "top" => _m, "bottom" => _h - _m - h, _ => (_h - h) / 2 };

    private bool _appBar;

    private bool Dock(MonitorInfo mon, int height)
    {
        var band = (int)Math.Ceiling(Ctx.H + 8 * Ctx.Scale);
        var data = new APPBARDATA { cbSize = (uint)Marshal.SizeOf<APPBARDATA>(), hWnd = Handle, uCallbackMessage = AppBarMessage };
        if (!_appBar)
        {
            if (SHAppBarMessage(0  , ref data) == UIntPtr.Zero) return false;
            _appBar = true;
        }
        data.uEdge = Cfg.Placement == "top" ? 1u : 3u;
        data.rc = mon.Bounds;
        SHAppBarMessage(2  , ref data);
        if (Cfg.Placement == "top") data.rc.B = data.rc.T + band;
        else data.rc.T = data.rc.B - band;
        SHAppBarMessage(3  , ref data);
        _x = data.rc.L; _y = data.rc.T; _w = data.rc.R - data.rc.L; _h = data.rc.B - data.rc.T;
        _docked = true;
        return true;
    }

    private void RemoveAppBar()
    {
        if (!_appBar) return;
        var data = new APPBARDATA { cbSize = (uint)Marshal.SizeOf<APPBARDATA>(), hWnd = Handle };
        SHAppBarMessage(1  , ref data);
        _appBar = false;
        _docked = false;
    }


    private (string Kind, PanelItem? Left, PanelItem? Right) IslandSlots()
    {
        var byType = new Dictionary<string, PanelItem>();
        foreach (var it in VisibleItems) byType.TryAdd(it.Type, it);
        byType.TryGetValue("media", out var media);
        if (Cfg.IslandFace == "auto" && media is MediaItem mi && mi.Playing(Ctx)) return ("media", media, null);
        byType.TryGetValue(Cfg.IslandLeft, out var l);
        byType.TryGetValue(Cfg.IslandRight, out var r);
        return ("items", l, r);
    }

    private List<(string Kind, object? Value, float Width)> FaceParts()
    {
        var c = Ctx;
        var parts = new List<(string, object?, float)>();
        if (PanelIcons.Names.Contains(Cfg.IslandBadge)) parts.Add(("badge", Cfg.IslandBadge, c.IconSize));
        if (Cfg.IslandCaption.Length > 0) parts.Add(("caption", Cfg.IslandCaption, c.Measure(Cfg.IslandCaption, c.Font)));
        var (kind, left, right) = IslandSlots();
        if (kind == "media") { parts.Add(("cover", left, c.H * 0.62f)); parts.Add(("eq", left, c.IconSize * 0.95f)); }
        else
        {
            if (left is not null) parts.Add(("module", left, left.CompactWidth(c)));
            if (right is not null && right != left) parts.Add(("module", right, right.CompactWidth(c)));
        }
        return parts;
    }

    private (float W, float H) IslandCollapsed()
    {
        var parts = FaceParts();
        var width = parts.Sum(p => p.Width) + Math.Max(0, parts.Count - 1) * Ctx.Gap;
        return (Math.Max(Ctx.H, width + Ctx.Pad * 2), Ctx.H);
    }

    private (List<(PanelItem Item, RectangleF Rect)> Tiles, float W, float H) TilesLayout()
    {
        var c = Ctx;
        var gap = 8 * c.Scale;
        var items = VisibleItems.Where(i => i.OnTile).ToList();
        var cols = items.Any(i => i is MediaItem) ? 3 : Math.Clamp(items.Count, 1, 3);
        float tw = 148 * c.Scale, th = 78 * c.Scale;
        var full = tw * cols + gap * (cols - 1);
        var outList = new List<(PanelItem, RectangleF)>();
        float y = 0;
        var col = 0;
        foreach (var it in items)
        {
            var size = it.TileSize(c);
            if (size.Width > tw * 1.5f)
            {
                if (col > 0) { y += th + gap; col = 0; }
                outList.Add((it, new RectangleF(0, y, full, size.Height)));
                y += size.Height + gap;
                continue;
            }
            outList.Add((it, new RectangleF(col * (tw + gap), y, tw, th)));
            if (++col == cols) { col = 0; y += th + gap; }
        }
        if (col > 0) y += th + gap;
        return (outList, full, Math.Max(0, y - gap));
    }

    private (float W, float H) IslandExpanded()
    {
        var (_, w, h) = TilesLayout();
        var pad = 12 * Ctx.Scale;
        return (w + pad * 2, h + pad * 2 + Ctx.H * 0.2f);
    }

    private (float W, float H) IslandTarget()
    {
        if (_editMode) return IslandCollapsed();
        if (_expand.Target > 0.5) return IslandExpanded();
        if (_activity is not null && Now < _activityUntil)
            return (_activity.ActivityWidth(Ctx) + Ctx.Pad * 2 + Ctx.H * 0.6f, Ctx.H * 1.18f);
        _activity = null;
        return IslandCollapsed();
    }


    private IntPtr _memDc, _dib, _oldBmp, _bits;
    private int _bufW, _bufH;
    private Bitmap? _bufBmp;
    private static readonly string? DumpDir = Environment.GetEnvironmentVariable("DESKIFY_DUMP_NIMBUS") is { Length: > 0 } d ? d : null;

    private bool EnsureBuffer(int w, int h)
    {
        if (_memDc != IntPtr.Zero && w == _bufW && h == _bufH) return true;
        FreeBuffer();
        var bi = new BITMAPINFO { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        var screen = GetDC(IntPtr.Zero);
        _memDc = CreateCompatibleDC(screen);
        _dib = CreateDIBSection(screen, ref bi, 0, out _bits, IntPtr.Zero, 0);
        ReleaseDC(IntPtr.Zero, screen);
        if (_dib == IntPtr.Zero) { FreeBuffer(); return false; }
        _oldBmp = SelectObject(_memDc, _dib);
        _bufBmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, _bits);
        (_bufW, _bufH) = (w, h);
        return true;
    }

    private void FreeBuffer()
    {
        _bufBmp?.Dispose();
        _bufBmp = null;
        if (_memDc != IntPtr.Zero)
        {
            if (_oldBmp != IntPtr.Zero) SelectObject(_memDc, _oldBmp);
            DeleteDC(_memDc);
        }
        if (_dib != IntPtr.Zero) DeleteObject(_dib);
        _memDc = _dib = _oldBmp = _bits = IntPtr.Zero;
        _bufW = _bufH = 0;
    }

    private void Render()
    {
        if (_w <= 0 || _h <= 0) return;
        int w = _w, h = _h;
        if (!EnsureBuffer(w, h)) return;
        using (var g = Graphics.FromImage(_bufBmp!))
        {
            Prepare(g);
            g.Clear(Color.Transparent);
            try { Paint(g); }
            catch (Exception ex) when (ex is ExternalException or ArgumentException or OutOfMemoryException or InvalidOperationException)
            {
                if (!_paintFailed) { _paintFailed = true; Log.Warn(Src, "A panel frame couldn't be drawn; skipping it.", ex); }
            }
            if (DumpDir is { } dir && _host.DumpFrame(Cfg.Id) is var n and >= 0)
                try
                {
                    Directory.CreateDirectory(dir);
                    using var copy = new Bitmap(_bufBmp!);
                    copy.Save(Path.Combine(dir, $"panel-{Cfg.Style}-{Cfg.Id}-{n:D4}.png"));
                }
                catch (Exception ex) { Log.Debug(Src, "Frame dump failed: " + ex.Message); }
        }
        var size = new SIZE { cx = w, cy = h };
        var src = new POINT();
        var dst = new POINT { X = _x, Y = _y };
        var alpha = (byte)Math.Round(255 * Math.Clamp(_vis.Value, 0, 1));
        var blend = new BLENDFUNCTION { SourceConstantAlpha = alpha, AlphaFormat = 1 };
        var screenDc = GetDC(IntPtr.Zero);
        UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, _memDc, ref src, 0, ref blend, 2);
        ReleaseDC(IntPtr.Zero, screenDc);
    }

    private static void Prepare(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.CompositingQuality = CompositingQuality.HighQuality;
    }

    private void Paint(Graphics g)
    {
        if (_edit.Value > 0.01) PaintEdit(g);
        switch (Cfg.Style)
        {
            case NimbusNames.Island: PaintIsland(g); break;
            case NimbusNames.Segments: PaintSegments(g); break;
            default: PaintBar(g, Cfg.Style == NimbusNames.Overlay); break;
        }
    }

    [ThreadStatic] private static List<Bitmap>? _scratch;
    [ThreadStatic] private static int _depth;

    private static unsafe void Layer(Graphics g, RectangleF bounds, float alpha, Action<Graphics> draw)
    {
        if (alpha >= 0.995f) { draw(g); return; }
        if (alpha <= 0.005f) return;
        var b = RectangleF.Inflate(bounds, 2, 2);
        PointF[] corners = [new(b.Left, b.Top), new(b.Right, b.Top), new(b.Left, b.Bottom), new(b.Right, b.Bottom)];
        using (var m = g.Transform) m.TransformPoints(corners);
        var r = Rectangle.Round(RectangleF.FromLTRB(corners.Min(p => p.X), corners.Min(p => p.Y), corners.Max(p => p.X), corners.Max(p => p.Y)));
        if (r.Width <= 0 || r.Height <= 0) return;
        var pool = _scratch ??= [];
        if (pool.Count <= _depth) pool.Add(new Bitmap(r.Width + 32, r.Height + 32, PixelFormat.Format32bppPArgb));
        var bmp = pool[_depth];
        if (bmp.Width < r.Width || bmp.Height < r.Height)
        {
            int nw = Math.Max(r.Width, bmp.Width) + 32, nh = Math.Max(r.Height, bmp.Height) + 32;
            bmp.Dispose();
            pool[_depth] = bmp = new Bitmap(nw, nh, PixelFormat.Format32bppPArgb);
        }
        var area = new Rectangle(0, 0, r.Width, r.Height);
        using (var lg = Graphics.FromImage(bmp))
        {
            lg.SetClip(area);
            lg.Clear(Color.Transparent);
            Prepare(lg);
            lg.Transform = g.Transform;
            lg.TranslateTransform(-r.X, -r.Y, MatrixOrder.Append);
            _depth++;
            try { draw(lg); }
            finally { _depth--; }
        }
        var data = bmp.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            var k = (uint)Math.Round(alpha * 256);
            for (int y = 0; y < r.Height; y++)
            {
                var row = (uint*)((byte*)data.Scan0 + y * data.Stride);
                for (int x = 0; x < r.Width; x++)
                {
                    var px = row[x];
                    if (px == 0) continue;
                    var rb = ((px & 0x00FF00FFu) * k >> 8) & 0x00FF00FFu;
                    var ag = (((px >> 8) & 0x00FF00FFu) * k) & 0xFF00FF00u;
                    row[x] = rb | ag;
                }
            }
        }
        finally { bmp.UnlockBits(data); }
        var state = g.Save();
        g.ResetTransform();
        g.CompositingQuality = CompositingQuality.HighSpeed;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.None;
        g.DrawImage(bmp, r, area, GraphicsUnit.Pixel);
        g.Restore(state);
    }

    private float IntroTransform(Graphics g, RectangleF rect, double k)
    {
        if (!Motion || Anim.Intro == "none") return 1;
        k = Math.Max(0, k);
        if (Anim.Intro is "drop" or "cascade")
            g.TranslateTransform(0, (float)((VAlign != "bottom" ? -1 : 1) * (1 - k) * rect.Height * 1.3));
        else if (Anim.Intro == "scale")
        {
            var s = (float)(0.6 + 0.4 * k);
            var cx = rect.X + rect.Width / 2;
            var cy = rect.Y + rect.Height / 2;
            g.TranslateTransform(cx, cy);
            g.ScaleTransform(s, s);
            g.TranslateTransform(-cx, -cy);
        }
        return (float)Math.Min(1, k);
    }

    private double IntroK(int index, double elapsed)
    {
        if (Anim.Intro == "cascade" && Motion)
        {
            var delay = index * 0.06 / Math.Max(0.3, Anim.Speed);
            var local = (elapsed - delay) * 3.2 * Anim.Speed;
            if (local <= 0) return 0;
            var t = Math.Min(1, local);
            return t < 1 ? 1 - Math.Pow(1 - t, 3) * Math.Cos(t * 4) : 1;
        }
        return _intro.Value;
    }

    private Color BgColor(bool overlay)
    {
        var op = Layout.Theme.Opacity;
        if (overlay) op = Cfg.OverlayBg switch { "none" => 0, "faint" => op * 0.55, _ => op };
        return PanelContext.C(Ctx.Pal.Bg, op);
    }

    private float Radius(float h) => Math.Min((float)Layout.Theme.Radius * Ctx.Scale, h / 2);

    private float AlertValue(PanelItem it) =>
        it.Level(Ctx) == "crit" && Anim.Alerts ? (float)(0.35 + 0.45 * (0.5 + 0.5 * Math.Sin(_alertPhase * 5))) : 0;

    private void Surface(Graphics g, RectangleF rect, float radius, float hover = 0, float alert = 0, bool overlay = false)
    {
        var th = Layout.Theme;
        var c = Ctx;
        var bg = BgColor(overlay);
        var surface = Cfg.Surface;
        if (surface == "square") radius = 0;
        else if (surface == "pill") radius = rect.Height / 2;
        else if (surface == "outline") bg = Color.FromArgb((int)(bg.A * 0.24), bg);
        var bgA = bg.A / 255f;
        if (th.Shadow && bgA > 0.05f) Shadows.Draw(g, rect, radius, c.Scale, (int)Math.Min(255, 11 * bgA * (1 + hover * 0.6f)));
        using var body = PanelIcons.RoundRect(rect, radius);
        if (bg.A > 0)
        {
            if (hover > 0.01f && Anim.Hover != "none")
                bg = Color.FromArgb(bg.A, Mix(bg.R, c.Fg.R, 0.07f * hover), Mix(bg.G, c.Fg.G, 0.07f * hover), Mix(bg.B, c.Fg.B, 0.07f * hover));
            if (surface == "gradient")
            {
                using var brush = new LinearGradientBrush(new PointF(rect.Left - 1, rect.Top - 1), new PointF(rect.Right + 1, rect.Bottom + 1),
                    bg, Color.FromArgb((int)(bg.A * 0.78), c.Accent));
                g.FillPath(brush, body);
            }
            else
            {
                using var b = new SolidBrush(bg);
                g.FillPath(b, body);
            }
        }
        if (surface == "underline")
        {
            using var pen = new Pen(c.Accent, 2 * c.Scale);
            g.DrawLine(pen, rect.Left + radius, rect.Bottom - 1, rect.Right - radius, rect.Bottom - 1);
        }
        if (surface == "outline")
        {
            using var pen = new Pen(c.Accent, 1.5f * c.Scale);
            using var p = PanelIcons.RoundRect(RectangleF.Inflate(rect, -1, -1), radius);
            g.DrawPath(pen, p);
        }
        else if (th.Border && bgA > 0.05f)
        {
            using var pen = new Pen(Color.FromArgb((int)(255 * (0.10 + 0.08 * hover)), c.Fg), 1);
            using var p = PanelIcons.RoundRect(RectangleF.Inflate(rect, -0.5f, -0.5f), radius);
            g.DrawPath(pen, p);
        }
        if (hover > 0.01f && th.Glow && Anim.Hover == "glow")
            for (int i = 1; i < 4; i++)
            {
                using var pen = new Pen(Color.FromArgb((int)(255 * 0.22 * hover / i), c.Accent), 1.6f * i);
                using var p = PanelIcons.RoundRect(RectangleF.Inflate(rect, i, i), radius + i);
                g.DrawPath(pen, p);
            }
        if (alert > 0.01f)
        {
            using var pen = new Pen(PanelContext.C(c.Pal.Crit, alert), 1.6f * c.Scale);
            using var p = PanelIcons.RoundRect(RectangleF.Inflate(rect, 1, 1), radius + 1);
            g.DrawPath(pen, p);
        }
    }

    private static int Mix(int a, int b, float t) => (int)Math.Clamp(a + (b - a) * t, 0, 255);

    private void PaintSegments(Graphics g)
    {
        var c = Ctx;
        var items = VisibleItems.ToList();
        var reveal = Anim.HoverReveal;
        var widths = new List<float>();
        foreach (var it in items)
        {
            var w = ChipWidth(it) + (reveal ? (float)it.Hover.Value * it.DetailWidth(c) : 0);
            if (it.Width.Value == 0 || !Anim.Enabled) it.Width.Set(w, true);
            it.Width.Set(w);
            widths.Add((float)it.Width.Value);
        }
        var total = widths.Sum() + GapPx * Math.Max(0, widths.Count - 1);
        var x = StartX(total);
        var y = TopY(c.H);
        var elapsed = Now - _introAt;
        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            var r = new RectangleF(x, y, widths[i], c.H);
            it.Rect = r;
            var state = g.Save();
            var a = IntroTransform(g, r, IntroK(i, elapsed));
            if (Anim.Hover == "lift" && Anim.Enabled) g.TranslateTransform(0, (float)(-1.5 * c.Scale * it.Hover.Value));
            var hover = (float)it.Hover.Value;
            Layer(g, RectangleF.Inflate(r, _m, _m), a, lg =>
            {
                Surface(lg, r, Radius(c.H), hover, AlertValue(it));
                var inner = lg.Save();
                lg.SetClip(new RectangleF(r.X + 1, r.Y, r.Width - 2, r.Height), CombineMode.Intersect);
                it.PaintCompact(lg, new RectangleF(r.X + c.Pad, r.Y, r.Width - c.Pad * 2, r.Height), c, reveal ? hover : 0);
                lg.Restore(inner);
            });
            g.Restore(state);
            x += widths[i] + GapPx;
        }
    }

    private void PaintBar(Graphics g, bool overlay)
    {
        var c = Ctx;
        var items = VisibleItems.ToList();
        var reveal = Anim.HoverReveal;
        var sep = Sep;
        var widths = new List<float>();
        foreach (var it in items)
        {
            var w = it.CompactWidth(c) + (reveal ? (float)it.Hover.Value * it.DetailWidth(c) : 0);
            if (it.Width.Value == 0 || !Anim.Enabled) it.Width.Set(w, true);
            it.Width.Set(w);
            widths.Add((float)it.Width.Value);
        }
        var total = widths.Sum() + sep * Math.Max(0, widths.Count - 1) + c.Pad * 2;
        var x = StartX(total);
        var y = TopY(c.H);
        var bar = new RectangleF(x, y, total, c.H);
        var state = g.Save();
        var a = IntroTransform(g, bar, _intro.Value);
        var anyHover = items.Select(i => (float)i.Hover.Value).DefaultIfEmpty(0).Max();
        var alert = items.Select(AlertValue).DefaultIfEmpty(0).Max();
        Layer(g, RectangleF.Inflate(bar, _m, _m), a, lg =>
        {
            Surface(lg, bar, Radius(c.H), anyHover * 0.5f, alert, overlay);
            var cx = x + c.Pad;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var r = new RectangleF(cx, y, widths[i], c.H);
                it.Rect = RectangleF.Inflate(r, sep / 2, 0);
                if (overlay && Cfg.OverlayBg == "none")
                {
                    var pal = c.Pal;
                    c.Pal = pal with { Fg = new(150, 0, 0, 0), Muted = new(150, 0, 0, 0), Accent = new(150, 0, 0, 0), Warn = new(150, 0, 0, 0), Crit = new(150, 0, 0, 0) };
                    var s2 = lg.Save();
                    lg.TranslateTransform(1, 1);
                    it.PaintCompact(lg, r, c);
                    lg.Restore(s2);
                    c.Pal = pal;
                }
                var s = lg.Save();
                lg.SetClip(RectangleF.Inflate(r, 2, 0), CombineMode.Intersect);
                it.PaintCompact(lg, r, c, reveal ? (float)it.Hover.Value : 0);
                lg.Restore(s);
                cx += widths[i];
                if (i < items.Count - 1)
                {
                    if (!overlay)
                    {
                        using var pen = new Pen(Color.FromArgb(36, c.Fg), 1);
                        lg.DrawLine(pen, cx + sep / 2, y + c.H * 0.3f, cx + sep / 2, y + c.H * 0.7f);
                    }
                    cx += sep;
                }
            }
        });
        g.Restore(state);
    }

    private void PaintIsland(Graphics g)
    {
        var c = Ctx;
        float w = (float)Math.Max(c.H, _islW.Value), h = (float)Math.Max(c.H * 0.8, _islH.Value);
        var rect = new RectangleF(StartX(w), TopY(h), w, h);
        var ex = (float)Math.Clamp(_expand.Value, 0, 1);
        var radius = Math.Min(c.H / 2 * (1 - ex) + 22 * c.Scale * ex, h / 2);
        var state = g.Save();
        var a = IntroTransform(g, rect, _intro.Value);
        var alert = Items.Select(AlertValue).DefaultIfEmpty(0).Max();
        foreach (var it in Items) { it.Rect = RectangleF.Empty; it.Hits.Clear(); }
        Layer(g, RectangleF.Inflate(rect, _m, _m), a, lg =>
        {
            Surface(lg, rect, radius, 0, alert);
            using var clip = PanelIcons.RoundRect(rect, radius);
            var s = lg.Save();
            lg.SetClip(clip, CombineMode.Intersect);
            if (ex > 0.02f)
            {
                var pad = 12 * c.Scale;
                var (tiles, tw, _) = TilesLayout();
                var ox = rect.X + (rect.Width - tw) / 2;
                var oy = VAlign != "bottom" ? rect.Y + pad + c.H * 0.1f : rect.Y + pad;
                Layer(lg, rect, Math.Min(1, ex * 1.4f), tg =>
                {
                    for (int i = 0; i < tiles.Count; i++)
                    {
                        var (it, tr) = tiles[i];
                        var r = new RectangleF(tr.X + ox, tr.Y + oy + (1 - ex) * 10 * c.Scale * (1 + i * 0.25f), tr.Width, tr.Height);
                        it.Rect = r;
                        using (var tile = PanelIcons.RoundRect(r, 12 * c.Scale))
                        using (var tb = new SolidBrush(Color.FromArgb(14, c.Fg)))
                            tg.FillPath(tb, tile);
                        var ts = tg.Save();
                        tg.SetClip(r, CombineMode.Intersect);
                        it.PaintTile(tg, r, c);
                        tg.Restore(ts);
                    }
                });
            }
            if (ex < 0.98f)
                Layer(lg, rect, (1 - ex) * (1 - ex), fg => PaintIslandFace(fg, rect, h));
            lg.Restore(s);
        });
        g.Restore(state);
    }

    private void PaintIslandFace(Graphics g, RectangleF rect, float h)
    {
        var c = Ctx;
        var act = _activity is not null && Now < _activityUntil ? _activity : null;
        var inset = act is not null ? c.Pad + c.H * 0.25f : c.Pad;
        var inner = new RectangleF(rect.X + inset, rect.Y, rect.Width - inset * 2, rect.Height);
        if (act is not null)
        {
            act.PaintActivity(g, new RectangleF(inner.X, rect.Y, inner.Width, Math.Min(h, c.H * 1.18f)), c);
            act.Rect = rect;
            return;
        }
        var x = inner.X;
        foreach (var (kind, value, width) in FaceParts())
        {
            var part = new RectangleF(x, rect.Y, width, Math.Min(h, c.H));
            var box = new RectangleF(part.X + (part.Width - width) / 2, part.Y + (part.Height - width) / 2, width, width);
            switch (kind)
            {
                case "module" when value is PanelItem it:
                    it.Rect = part;
                    it.PaintCompact(g, part, c);
                    break;
                case "caption":
                    using (var b = new SolidBrush(c.Fg)) g.DrawString((string)value!, c.Font, b, part, PanelContext.Left);
                    break;
                case "badge":
                    PanelIcons.Draw(g, (string)value!, box, c.Accent);
                    break;
                case "cover" when value is MediaItem m:
                    m.PaintCover(g, box, c);
                    break;
                case "eq" when value is MediaItem m:
                    m.PaintEq(g, box, c);
                    break;
            }
            x += width + c.Gap;
        }
    }

    private void PaintEdit(Graphics g)
    {
        var c = Ctx;
        var k = (float)_edit.Value;
        var r = new RectangleF(_m * 0.4f, _m * 0.4f, _w - _m * 0.8f, _h - _m * 0.8f);
        using var path = PanelIcons.RoundRect(r, 10);
        using (var b = new SolidBrush(Color.FromArgb((int)(255 * 0.10 * k), c.Accent))) g.FillPath(b, path);
        using (var pen = new Pen(Color.FromArgb((int)(255 * 0.9 * k), c.Accent), 1.5f) { DashStyle = DashStyle.Dash, DashOffset = (float)(-Now * 8) })
            g.DrawPath(pen, path);
        var label = $"{Cfg.Name} · {Cfg.Anchor}";
        var th = c.TextHeight(c.Tiny);
        var tr = new RectangleF(r.X + 8, VAlign == "top" ? r.Bottom - th - 2 : r.Y - 1, r.Width, th + 2);
        using var tb = new SolidBrush(Color.FromArgb((int)(255 * k), c.Accent));
        g.DrawString(label, c.Tiny, tb, tr, PanelContext.Left);
    }


    private PanelItem? ItemAt(PointF p) => VisibleItems.FirstOrDefault(i => i.Rect.Contains(p));

    private static IntPtr StaticProc(IntPtr h, uint msg, IntPtr w, IntPtr l) =>
        ByHandle.TryGetValue(h, out var panel) ? panel.Proc(h, msg, w, l) : DefWindowProc(h, msg, w, l);

    private IntPtr Proc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        try
        {
            switch (msg)
            {
                case 0x0021:
                    return 3;
                case 0x0200:
                    OnMove(Lp(l));
                    return IntPtr.Zero;
                case 0x02A3:
                    _tracking = false;
                    if (_dragFrom is null) OnLeave();
                    return IntPtr.Zero;
                case 0x0201:
                    if (_editMode && !_docked)
                    {
                        GetCursorPos(out var p);
                        _dragFrom = new Point(p.X, p.Y);
                        _dragOrigin = new Point(_x, _y);
                        SetCapture(Handle);
                        return IntPtr.Zero;
                    }
                    var pt = Lp(l);
                    if (ItemAt(pt) is { } it && it.Click(pt)) { _host.Wake(); }
                    return IntPtr.Zero;
                case 0x0202:
                    if (_dragFrom is not null)
                    {
                        _dragFrom = null;
                        ReleaseCapture();
                        CommitPosition();
                    }
                    return IntPtr.Zero;
                case 0x0205:
                    GetCursorPos(out var cp);
                    _host.ShowMenu(this, new Point(cp.X, cp.Y));
                    return IntPtr.Zero;
                case 0x007E:
                case 0x02E0:
                    Configure();
                    Relayout(force: true);
                    _host.Wake();
                    return IntPtr.Zero;
            }
            if (msg == AppBarMessage && w == 1  && _appBar) { Relayout(force: true); _host.Wake(); return IntPtr.Zero; }
            if (msg == TaskbarCreated && _appBar) { RemoveAppBar(); Relayout(force: true); _host.Wake(); return IntPtr.Zero; }
        }
        catch (Exception ex) { Log.Error(Src, "Panel input failed.", ex); }
        return DefWindowProc(h, msg, w, l);
    }

    private static PointF Lp(IntPtr l) => new((short)((long)l & 0xFFFF), (short)(((long)l >> 16) & 0xFFFF));

    private void OnMove(PointF p)
    {
        if (!_tracking)
        {
            var t = new TRACKMOUSEEVENT { cbSize = (uint)Marshal.SizeOf<TRACKMOUSEEVENT>(), dwFlags = 2  , hwndTrack = Handle };
            _tracking = TrackMouseEvent(ref t);
        }
        if (_dragFrom is { } from)
        {
            GetCursorPos(out var now);
            _x = _dragOrigin.X + now.X - from.X;
            _y = _dragOrigin.Y + now.Y - from.Y;
            Render();
            return;
        }
        var it = ItemAt(p);
        if (it != _hoverItem)
        {
            _hoverItem?.Hover.Set(0);
            it?.Hover.Set(1);
            _hoverItem = it;
            _host.Wake();
        }
        if (IsIsland && !_islandHovered)
        {
            _islandHovered = true;
            SyncExpansion();
            _host.Wake();
        }
    }

    private void OnLeave()
    {
        _hoverItem?.Hover.Set(0);
        _hoverItem = null;
        _islandHovered = false;
        SyncExpansion();
        _host.Wake();
    }

    private void CommitPosition()
    {
        var center = new POINT { X = _x + _w / 2, Y = _y + _h / 2 };
        var monitors = Monitors();
        var hmon = MonitorFromPoint(center, 2);
        var index = monitors.FindIndex(m => m.Handle == hmon);
        var mon = index >= 0 ? monitors[index] : Monitor();
        Cfg.Monitor = mon.Primary ? 0 : index + 1;
        var r = mon.Work;
        var m = (int)_m;
        float cx = center.X, cy = center.Y;
        float rw = r.R - r.L, rh = r.B - r.T;
        var hz = cx < r.L + rw / 3 ? "left" : cx > r.L + rw * 2 / 3 ? "right" : "center";
        var v = cy < r.T + rh / 3 ? "top" : cy > r.T + rh * 2 / 3 ? "bottom" : "middle";
        var x = hz switch { "left" => _x + m - r.L, "right" => _x - (r.R - _w + m), _ => _x - (r.L + (r.R - r.L - _w) / 2) };
        var y = v switch { "top" => _y + m - r.T, "bottom" => _y - (r.B - _h + m), _ => _y - (r.T + (r.B - r.T - _h) / 2) };
        var scale = mon.Dpi / 96.0;
        int lx = (int)Math.Round(x / scale), ly = (int)Math.Round(y / scale);
        if (Math.Abs(lx) < 10) lx = 0;
        if (Math.Abs(ly) < 10) ly = 0;
        Cfg.Anchor = $"{v}-{hz}";
        Cfg.X = lx;
        Cfg.Y = ly;
        Configure();
        Relayout(force: true);
        Render();
        _host.PanelMoved(Cfg);
    }


    internal readonly record struct MonitorInfo(IntPtr Handle, RECT Bounds, RECT Work, bool Primary, uint Dpi);

    private MonitorInfo Monitor()
    {
        var list = Monitors();
        if (Cfg.Monitor >= 1 && Cfg.Monitor <= list.Count) return list[Cfg.Monitor - 1];
        return list.FirstOrDefault(m => m.Primary) is { Handle: not 0 } p ? p : list.FirstOrDefault();
    }

    internal static List<MonitorInfo> Monitors()
    {
        var list = new List<MonitorInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
        {
            var mi = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(h, ref mi))
            {
                GetDpiForMonitor(h, 0, out var dx, out _);
                list.Add(new MonitorInfo(h, mi.rcMonitor, mi.rcWork, (mi.dwFlags & 1) != 0, dx == 0 ? 96 : dx));
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public RectangleF ScreenBounds => new(_x, _y, _w, _h);

    public void Dispose()
    {
        RemoveAppBar();
        ByHandle.Remove(Handle);
        if (Handle != IntPtr.Zero) DestroyWindow(Handle);
        Handle = IntPtr.Zero;
        Ctx.Dispose();
        FreeBuffer();
    }


    private const uint WS_POPUP = 0x80000000;
    private const long WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20;
    private const int GWL_EXSTYLE = -20;
    private const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;
    private static readonly IntPtr HWND_TOPMOST = -1;

    private delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    private delegate bool MonitorEnum(IntPtr h, IntPtr dc, IntPtr rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public uint cbSize, style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] internal struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)] private struct TRACKMOUSEEVENT { public uint cbSize, dwFlags; public IntPtr hwndTrack; public uint dwHoverTime; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public uint cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] private struct APPBARDATA { public uint cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
        public uint bmiColors;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(long exStyle, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern long GetWindowLongPtr(IntPtr h, int index);
    [DllImport("user32.dll")] private static extern long SetWindowLongPtr(IntPtr h, int index, long value);
    [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT e);
    [DllImport("user32.dll")] private static extern IntPtr LoadCursor(IntPtr inst, int id);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr h);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT ptDst, ref SIZE size, IntPtr src, ref POINT ptSrc, uint key, ref BLENDFUNCTION blend, uint flags);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnum proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFO mi);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr h, int type, out uint x, out uint y);
    [DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
