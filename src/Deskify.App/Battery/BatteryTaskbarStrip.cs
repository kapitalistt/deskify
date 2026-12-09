using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Deskify.Core.Battery;
using Deskify.Core.Design;
using Deskify.Core.Logging;
using Microsoft.Win32;
using Windows.Graphics;

namespace Deskify.Battery;

internal sealed record StripContent(IReadOnlyList<BatteryDevice> Devices, BatteryHubSettings Settings, bool Open, IReadOnlyDictionary<string, TimeSpan> Left);

internal sealed class BatteryTaskbarStrip : IDisposable
{
    private const string Src = "Battery";
    private const string HostClass = "DeskifyBatteryHost", StripClass = "DeskifyBatteryStrip";
    private const uint WM_APP_RENDER = 0x8000 + 20, WM_APP_QUIT = 0x8000 + 21;
    private const int PlaceTimer = 1, GlideTimer = 2, AnimTimer = 3;
    private static readonly TimeSpan GlideTime = TimeSpan.FromMilliseconds(220);
    private const uint MENU_SETTINGS = 1, MENU_REFRESH = 2;

    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private readonly WndProc _hostProc, _stripProc;
    private IntPtr _host, _strip, _taskbar;
    private uint _taskbarCreated;
    private volatile StripContent _content = new([], new BatteryHubSettings(), false, new Dictionary<string, TimeSpan>());
    private bool _tracking, _hover, _dark = true;
    private int _width = 1, _height = 1;
    private string _drawn = "";
    private string _placedMode = "";
    private int _x = int.MinValue, _y, _fromX, _toX;
    private DateTime _glideStart;

    public event Action<PillZone>? Pointer;
    public event Action? Clicked;
    public event Action? SettingsRequested;
    public event Action? RefreshRequested;

    public BatteryTaskbarStrip()
    {
        _hostProc = HostProc;
        _stripProc = StripProc;
        _thread = new Thread(Run) { IsBackground = true, Name = "Deskify taskbar battery" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(5));
    }

    public RectInt32? Bounds
    {
        get
        {
            var s = _strip;
            if (s == IntPtr.Zero || !IsWindowVisible(s) || !GetWindowRect(s, out var r)) return null;
            return new RectInt32(r.L, r.T, r.R - r.L, r.B - r.T);
        }
    }

    public void Update(StripContent content)
    {
        _content = content;
        if (_host != IntPtr.Zero) PostMessage(_host, WM_APP_RENDER, IntPtr.Zero, IntPtr.Zero);
    }


    private void Run()
    {
        var hinst = GetModuleHandle(null);
        Register(HostClass, _hostProc, hinst, cursor: false);
        Register(StripClass, _stripProc, hinst, cursor: true);
        _host = CreateWindowEx(0x80  , HostClass, "Deskify battery host", 0x80000000  , 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, hinst, IntPtr.Zero);
        if (_host == IntPtr.Zero)
        {
            Log.Error(Src, $"Taskbar battery widget: could not create its window (error {Marshal.GetLastWin32Error()}).");
            _ready.Set();
            return;
        }
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        SetTimer(_host, PlaceTimer, 500, IntPtr.Zero);
        _ready.Set();
        PostMessage(_host, WM_APP_RENDER, IntPtr.Zero, IntPtr.Zero);

        _pacer.RunLoop(PacedFrame);
        _pacer.Stop();
        _pacer.Dispose();

        KillTimer(_host, PlaceTimer);
        KillTimer(_host, GlideTimer);
        KillTimer(_host, AnimTimer);
        if (_strip != IntPtr.Zero) DestroyWindow(_strip);
        DestroyWindow(_host);
    }

    private static void Register(string name, WndProc proc, IntPtr hinst, bool cursor)
    {
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc),
            hInstance = hinst,
            lpszClassName = name,
            hCursor = cursor ? LoadCursor(IntPtr.Zero, 32512  ) : IntPtr.Zero,
        };
        if (RegisterClassEx(ref wc) == 0 && Marshal.GetLastWin32Error() != 1410  )
            Log.Warn(Src, $"Could not register {name} (error {Marshal.GetLastWin32Error()}).");
    }

    private IntPtr HostProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        try { return HostProcCore(h, msg, w, l); }
        catch (Exception ex) { Log.Error(Src, "Taskbar battery widget failed.", ex); return IntPtr.Zero; }
    }

    private IntPtr StripProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        try { return StripProcCore(h, msg, w, l); }
        catch (Exception ex) { Log.Error(Src, "Taskbar battery widget failed.", ex); return DefWindowProc(h, msg, w, l); }
    }

    private IntPtr HostProcCore(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case WM_APP_RENDER:
                Layout(force: true);
                return IntPtr.Zero;
            case WM_APP_QUIT:
                PostQuitMessage(0);
                return IntPtr.Zero;
            case 0x0113  when w == GlideTimer:
                Glide();
                return IntPtr.Zero;
            case 0x0113  when w == AnimTimer:
                KillTimer(_host, AnimTimer);
                Draw(force: true);
                return IntPtr.Zero;
            case 0x0113  :
                Layout(force: false);
                return IntPtr.Zero;
            case 0x001A  :
                _drawn = "";
                Layout(force: true);
                break;
        }
        if (_taskbarCreated != 0 && msg == _taskbarCreated)
        {
            Log.Info(Src, "Explorer restarted; putting the battery widget back in the taskbar.");
            _strip = IntPtr.Zero;
            _drawn = "";
            Layout(force: true);
            return IntPtr.Zero;
        }
        return DefWindowProc(h, msg, w, l);
    }

    private IntPtr StripProcCore(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case 0x0021  :
                return 3;
            case 0x0200  :
                if (!_tracking)
                {
                    var tme = new TRACKMOUSEEVENT { cbSize = (uint)Marshal.SizeOf<TRACKMOUSEEVENT>(), dwFlags = 2  , hwndTrack = h };
                    _tracking = TrackMouseEvent(ref tme);
                    _hover = true;
                    Draw(force: true);
                    Pointer?.Invoke(PillZone.Arrow);
                }
                return IntPtr.Zero;
            case 0x02A3  :
                _tracking = false;
                _hover = false;
                Draw(force: true);
                Pointer?.Invoke(PillZone.None);
                return IntPtr.Zero;
            case 0x0202  :
                Clicked?.Invoke();
                return IntPtr.Zero;
            case 0x0205  :
                ShowMenu();
                return IntPtr.Zero;
        }
        return DefWindowProc(h, msg, w, l);
    }

    private void ShowMenu()
    {
        var menu = CreatePopupMenu();
        AppendMenu(menu, 0, MENU_SETTINGS, "Battery Hub settings");
        AppendMenu(menu, 0, MENU_REFRESH, "Refresh now");
        GetCursorPos(out var pt);
        SetForegroundWindow(_host);
        var cmd = TrackPopupMenuEx(menu, 0x0100  | 0x0002  | 0x0020  , pt.X, pt.Y, _host, IntPtr.Zero);
        DestroyMenu(menu);
        if (cmd == MENU_SETTINGS) SettingsRequested?.Invoke();
        else if (cmd == MENU_REFRESH) RefreshRequested?.Invoke();
    }


    private void Layout(bool force)
    {
        var taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero || !GetWindowRect(taskbar, out var bar)) { Hide(); return; }
        if (taskbar != _taskbar || _strip == IntPtr.Zero || !IsWindow(_strip))
        {
            _taskbar = taskbar;
            _strip = CreateWindowEx(0x80000  | 0x08000000  , StripClass, "Deskify battery", 0x40000000  | 0x04000000  ,
                0, 0, 1, 1, taskbar, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
            if (_strip == IntPtr.Zero) { Log.Warn(Src, $"Could not create the taskbar battery widget (error {Marshal.GetLastWin32Error()})."); return; }
            _drawn = "";
            _x = int.MinValue;
            force = true;
        }

        var scale = GetDpiForWindow(taskbar) / 96.0;
        var horizontal = bar.R - bar.L >= bar.B - bar.T;
        var size = Measure(scale, Math.Min(bar.B - bar.T, (int)Math.Round(40 * scale)));
        if (size.Width != _width || size.Height != _height) { _width = size.Width; _height = size.Height; force = true; }

        GetClientRect(taskbar, out var client);
        var gap = (int)Math.Round(6 * scale);
        int x, y;
        if (horizontal)
        {
            var right = TrayStart(taskbar, bar, scale);
            var p = new POINT { X = right, Y = bar.T };
            ScreenToClient(taskbar, ref p);
            x = Math.Max(0, p.X - gap - _width);
            y = Math.Max(0, (client.B - _height) / 2);
        }
        else
        {
            var tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            var top = tray != IntPtr.Zero && GetWindowRect(tray, out var tr) && tr.B > tr.T ? tr.T : bar.B - (int)(130 * scale);
            var p = new POINT { X = bar.L, Y = top };
            ScreenToClient(taskbar, ref p);
            x = Math.Max(0, (client.R - _width) / 2);
            y = Math.Max(0, p.Y - gap - _height);
        }

        _dark = TaskbarIsDark();
        _osMotion = WindowsAnimations();
        var mode = horizontal ? "beside the notification area" : "above the notification area (vertical taskbar)";
        if (mode != _placedMode) { _placedMode = mode; Log.Info(Src, $"Taskbar battery widget placed {mode}."); }
        MoveTo(x, y, force);
        Draw(force);
    }

    private static int TrayStart(IntPtr taskbar, RECT bar, double scale)
    {
        var tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        var left = tray != IntPtr.Zero && IsWindowVisible(tray) && GetWindowRect(tray, out var tr) && tr.R > tr.L && tr.L > bar.L
            ? tr.L
            : bar.R - (int)(130 * scale);
        foreach (var cls in new[] { "ShellFeedsTaskbarViewWindow", "DynamicContent2" })
        {
            var w = FindWindowEx(taskbar, IntPtr.Zero, cls, null);
            if (w != IntPtr.Zero && IsWindowVisible(w) && GetWindowRect(w, out var r) && r.R > r.L && r.L < left && r.R >= left - 2)
                left = r.L;
        }
        return left;
    }

    private void MoveTo(int x, int y, bool force)
    {
        var visible = IsWindowVisible(_strip);
        if (_x == int.MinValue || !visible || y != _y || force && Math.Abs(x - _x) > _width * 3)
        {
            _gliding = false;
            _x = _toX = x;
            _y = y;
            SetWindowPos(_strip, IntPtr.Zero  , x, y, _width, _height, 0x0010  | 0x0040  );
            return;
        }
        if (force) SetWindowPos(_strip, IntPtr.Zero, _x, _y, _width, _height, 0x0010 | 0x0040);
        if (x == _toX) return;
        _fromX = _x;
        _toX = x;
        _glideStart = DateTime.Now;
        _gliding = true;
        Pace();
    }

    private readonly Deskify.Services.RenderPacer _pacer = new();
    private bool _gliding, _framePending;

    private void Pace()
    {
        if (_pacer.Running) return;
        _pacer.Start(Deskify.Services.RenderPacer.ScreenHz);
        _pacer.Next();
    }

    private void PacedFrame()
    {
        if (_gliding) Glide();
        if (_framePending)
        {
            _framePending = false;
            Draw(force: true);
        }
        if (_gliding || _framePending) _pacer.Next();
        else _pacer.Stop();
    }

    private void Glide()
    {
        var t = Math.Clamp((DateTime.Now - _glideStart) / GlideTime, 0, 1);
        var eased = 1 - Math.Pow(1 - t, 3);
        _x = (int)Math.Round(_fromX + (_toX - _fromX) * eased);
        SetWindowPos(_strip, IntPtr.Zero, _x, _y, _width, _height, 0x0010  | 0x0001  );
        if (t >= 1) _gliding = false;
    }

    private void Hide()
    {
        if (_strip != IntPtr.Zero && IsWindow(_strip)) ShowWindow(_strip, 0);
    }


    private static readonly string IconFont = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    private const string TextFont = "Segoe UI Variable Display Semibold";
    private const string Bolt = "\uE945";

    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    private const double TickerPeriod = 10, TickerShowLeft = 6.5;
    private const double Slide = 0.35, Roll = 0.7;
    private const double SweepPeriod = 3.6, SweepTime = 1.3, PulsePeriod = 4, PulseTime = 2;
    private const int FrameMs = 15;

    private sealed class Anim
    {
        public float From, To;
        public double LevelAt = double.MinValue;
        public string Text = "", Prev = "";
        public double TextAt = double.MinValue;
        public int Dir = 1;
    }

    private readonly Dictionary<string, Anim> _anims = [];
    private bool _animating, _osMotion = true, _paintFailed;
    private int _dumped;

    private readonly record struct M(float Glyph, float Text, float Pad, float Gap, float Between, float Ring, float Stroke, float RingGlyph, float CellW, float CellH, float Nub, float Unit);

    private static M Metrics(double scale)
    {
        float S(double v) => (float)(v * scale);
        return new M(S(18), S(13), S(8), S(5), S(12), S(26), S(2.6), S(13), S(21), S(10), S(2), S(1));
    }

    private static float IconWidth(TaskbarLook look, M m) => look switch
    {
        TaskbarLook.Ring => m.Ring,
        TaskbarLook.Capsule => m.Glyph + m.Gap * 0.7f + m.CellW + m.Unit * 0.8f + m.Nub,
        _ => m.Glyph,
    };

    private static Font TextFontOf(M m) => new(FontFamilyOr(TextFont, "Segoe UI Semibold"), m.Text, FontStyle.Regular, GraphicsUnit.Pixel);

    private static float SlotWidth(BatteryHubSettings s, Graphics? g, Font font)
    {
        if (!s.ShowPercent) return 0;
        var w = Measure(g, "100%", font);
        if (s.CycleInfo) w = Math.Max(w, Measure(g, "≈88m", font));
        return w + 1;
    }

    private static string FontFamilyOr(string preferred, string fallback)
    {
        using var probe = new Font(preferred, 10);
        return probe.Name.Equals(preferred, StringComparison.OrdinalIgnoreCase) ? preferred : fallback;
    }

    private static float Measure(Graphics? g, string text, Font font)
    {
        if (g is not null) return g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Width;
        using var bmp = new Bitmap(1, 1);
        using var gg = Graphics.FromImage(bmp);
        gg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        return gg.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Width;
    }

    private Size Measure(double scale, int height)
    {
        var c = _content;
        var m = Metrics(scale);
        using var font = TextFontOf(m);
        var slot = SlotWidth(c.Settings, null, font);
        var count = Math.Max(1, c.Devices.Count);
        var w = m.Pad * 2 + count * (IconWidth(c.Settings.Look, m) + (slot > 0 ? m.Gap + slot : 0)) + m.Between * (count - 1);
        return new Size((int)Math.Ceiling(w), Math.Max(1, height));
    }

    private static string TextFor(BatteryDevice d, StripContent c, double t)
    {
        if (!c.Settings.ShowPercent) return "";
        if (c.Settings.CycleInfo && d.Connected && c.Left.TryGetValue(d.Id, out var left) && t % TickerPeriod >= TickerShowLeft)
            return BatteryHistory.Compact(left);
        return BatteryVisuals.Percent(d);
    }

    private bool Advance(StripContent c, double t, bool motion)
    {
        var busy = false;
        var seen = new HashSet<string>();
        foreach (var d in c.Devices)
        {
            seen.Add(d.Id);
            var level = d.Level ?? 0;
            var text = TextFor(d, c, t);
            if (!_anims.TryGetValue(d.Id, out var a))
            {
                _anims[d.Id] = new Anim { From = level, To = level, Text = text };
                continue;
            }
            if (level != a.To)
            {
                a.From = Shown(a, t);
                a.To = level;
                a.LevelAt = motion ? t : double.MinValue;
            }
            if (text != a.Text)
            {
                a.Dir = int.TryParse(text.TrimEnd('%'), out var now) && int.TryParse(a.Text.TrimEnd('%'), out var was) && now < was ? -1 : 1;
                a.Prev = a.Text;
                a.Text = text;
                a.TextAt = motion ? t : double.MinValue;
            }
            busy |= t - a.LevelAt < Roll || t - a.TextAt < Slide;
            if (motion && d.Connected)
            {
                if (d.State == ChargeState.Charging) busy |= t % SweepPeriod < SweepTime;
                else if (d.IsLow(c.Settings.LowThreshold)) busy |= t % PulsePeriod < PulseTime;
            }
        }
        foreach (var id in _anims.Keys.Where(k => !seen.Contains(k)).ToList()) _anims.Remove(id);
        return busy;
    }

    private static float Shown(Anim a, double t) => (float)(a.From + (a.To - a.From) * Ease(Math.Clamp((t - a.LevelAt) / Roll, 0, 1)));
    private static double Ease(double u) => 1 - Math.Pow(1 - u, 3);

    private static int NextWakeMs(StripContent c, double t, bool busy, bool motion)
    {
        if (busy) return FrameMs;
        var next = double.MaxValue;
        foreach (var d in c.Devices.Where(d => d.Connected))
        {
            if (c.Settings.ShowPercent && c.Settings.CycleInfo && c.Left.ContainsKey(d.Id))
            {
                var p = t % TickerPeriod;
                next = Math.Min(next, p < TickerShowLeft ? TickerShowLeft - p : TickerPeriod - p);
            }
            if (!motion) continue;
            if (d.State == ChargeState.Charging) next = Math.Min(next, SweepPeriod - t % SweepPeriod);
            else if (d.IsLow(c.Settings.LowThreshold)) next = Math.Min(next, PulsePeriod - t % PulsePeriod);
        }
        return next == double.MaxValue ? -1 : Math.Max(16, (int)Math.Ceiling(next * 1000) + 5);
    }

    private void Draw(bool force)
    {
        if (_strip == IntPtr.Zero || _taskbar == IntPtr.Zero) return;
        var c = _content;
        var t = Clock.Elapsed.TotalSeconds;
        var motion = c.Settings.Animations && _osMotion;
        var busy = Advance(c, t, motion);
        var scale = GetDpiForWindow(_taskbar) / 96.0;
        var key = $"{_width}x{_height}|{scale}|{_dark}|{_hover}|{c.Open}|{string.Join(",", c.Devices.Select(d => $"{d.Id}:{d.Level}:{d.State}:{d.Connected}:{d.Kind}"))}|{string.Join(",", _anims.Values.Select(a => a.Text))}|{c.Settings.Look}|{c.Settings.ShowPercent}|{c.Settings.LowThreshold}|{c.Settings.LevelColor}|{c.Settings.LowColor}|{c.Settings.ChargingColor}";
        if (!force && !busy && !_animating && key == _drawn) return;
        _drawn = key;
        _animating = busy;

        int w = _width, h = _height;
        var bi = new BITMAPINFO { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        var screen = GetDC(IntPtr.Zero);
        var mem = CreateCompatibleDC(screen);
        var dib = CreateDIBSection(screen, ref bi, 0, out var bits, IntPtr.Zero, 0);
        var old = SelectObject(mem, dib);
        try
        {
            using (var bmp = new Bitmap(w, h, w * 4, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, bits))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.FromArgb(1, 0, 0, 0));
                try { Paint(g, c, w, h, scale, t, motion); }
                catch (Exception ex) when (ex is ExternalException or ArgumentException or OutOfMemoryException)
                {
                    if (!_paintFailed) { _paintFailed = true; Log.Warn(Src, "A taskbar battery frame couldn't be drawn; skipping it.", ex); }
                }
                if (_dumped < 600 && Environment.GetEnvironmentVariable("DESKIFY_DUMP_TRAY") is { Length: > 0 } dir)
                    try { Directory.CreateDirectory(dir); bmp.Save(Path.Combine(dir, $"strip-{c.Settings.Look}-{(_hover ? "hover" : c.Open ? "open" : "idle")}-{_dumped++:D3}.png")); } catch { }
            }
            var size = new SIZE { cx = w, cy = h };
            var src = new POINT();
            var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1  };
            if (!UpdateLayeredWindow(_strip, screen, IntPtr.Zero, ref size, mem, ref src, 0, ref blend, 2  ))
                Log.Debug(Src, $"UpdateLayeredWindow failed ({Marshal.GetLastWin32Error()}).");
        }
        finally
        {
            SelectObject(mem, old);
            DeleteObject(dib);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }

        var wake = NextWakeMs(c, t, busy, motion);
        if (wake == FrameMs)
        {
            KillTimer(_host, AnimTimer);
            _framePending = true;
            Pace();
        }
        else if (wake > 0) SetTimer(_host, AnimTimer, (uint)wake, IntPtr.Zero);
        else KillTimer(_host, AnimTimer);
    }

    private readonly record struct Fx(Color Fg, Color Accent, int Alpha, float? Level, bool Charging, double Sweep, double Pulse, Color Bg);

    private void Paint(Graphics g, StripContent c, int w, int h, double scale, double t, bool motion)
    {
        var fg = _dark ? Color.White : Color.FromArgb(0x1A, 0x1A, 0x1A);
        var m = Metrics(scale);
        var bg = _hover || c.Open ? Color.FromArgb(c.Open ? 0x30 : 0x1C, fg) : Color.FromArgb(1, 0, 0, 0);
        if (_hover || c.Open)
        {
            using var plate = new SolidBrush(bg);
            var inset = 2 * m.Unit;
            Rounded(g, plate, new RectangleF(inset, inset, w - inset * 2, h - inset * 2), 6 * m.Unit);
        }
        using var textFont = TextFontOf(m);
        var look = c.Settings.Look;
        var slot = SlotWidth(c.Settings, g, textFont);
        var icon = IconWidth(look, m);
        BatteryDevice?[] devices = c.Devices.Count > 0 ? [.. c.Devices] : [null];
        var x = m.Pad;
        foreach (var d in devices)
        {
            var a = d is null ? null : _anims.GetValueOrDefault(d.Id);
            var connected = d is { Connected: true };
            var charging = connected && d!.State == ChargeState.Charging;
            var low = connected && !charging && d!.IsLow(c.Settings.LowThreshold);
            var accent = d is null ? fg : Accent(d, c.Settings, fg);
            var level = d?.Level is null ? (float?)null : a is null ? d.Level : Shown(a, t);
            var sweep = charging && motion && t % SweepPeriod < SweepTime ? t % SweepPeriod / SweepTime : -1;
            var pulse = low && motion && t % PulsePeriod < PulseTime ? Math.Sin(Math.PI * (t % PulsePeriod) / PulseTime) : 0;
            var fx = new Fx(fg, accent, connected ? 255 : 120, level, charging, sweep, pulse, bg);
            var kind = d?.Kind ?? DeviceKind.Mouse;
            var box = new RectangleF(x, 0, icon, h);
            switch (look)
            {
                case TaskbarLook.Ring: PaintRing(g, box, m, kind, fx); break;
                case TaskbarLook.Capsule: PaintCapsule(g, box, m, kind, fx); break;
                default: PaintBar(g, box, m, kind, fx); break;
            }
            x += icon;

            if (slot > 0)
            {
                var color = charging || low ? accent : fg;
                PaintText(g, textFont, a?.Text ?? (d is null ? "–" : BatteryVisuals.Percent(d)), a, color, fx.Alpha, x + m.Gap, slot, h, t);
                x += m.Gap + slot;
            }
            x += m.Between;
        }
    }

    private static void PaintText(Graphics g, Font font, string text, Anim? a, Color color, int alpha, float x, float width, int h, double t)
    {
        var lineH = font.GetHeight(g);
        var y = (h - lineH) / 2f;
        var u = a is null ? 1 : Math.Clamp((t - a.TextAt) / Slide, 0, 1);
        var state = g.Save();
        g.SetClip(new RectangleF(x - 1, 0, width + 2, h));
        if (u >= 1 || a is null || a.Prev.Length == 0)
            Text(text, y, alpha);
        else
        {
            var e = (float)Ease(u);
            var shift = lineH * 0.75f * a.Dir;
            Text(a.Prev, y - shift * e, (int)(alpha * (1 - e)));
            Text(text, y + shift * (1 - e), (int)(alpha * e));
        }
        g.Restore(state);

        void Text(string s, float top, int alpha)
        {
            if (s.Length == 0 || alpha <= 0) return;
            using var brush = new SolidBrush(Color.FromArgb(Math.Clamp(alpha, 0, 255), color));
            g.DrawString(s, font, brush, new PointF(x, top), StringFormat.GenericTypographic);
        }
    }

    private static readonly StringFormat Center = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };

    private static void Glyph(Graphics g, string glyph, float size, Color color, RectangleF box)
    {
        using var font = new Font(IconFont, size, FontStyle.Regular, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(color);
        g.DrawString(glyph, font, ink, box, Center);
    }

    private static void PaintRing(Graphics g, RectangleF box, M m, DeviceKind kind, Fx fx)
    {
        var dia = Math.Min(m.Ring, box.Height - 4 * m.Unit);
        var r = new RectangleF(box.X + (box.Width - dia) / 2 + m.Stroke / 2, (box.Height - dia) / 2 + m.Stroke / 2, dia - m.Stroke, dia - m.Stroke);
        using (var track = new Pen(Color.FromArgb(fx.Alpha * 50 / 255, fx.Fg), m.Stroke)) g.DrawEllipse(track, r);
        if (fx.Level is { } lv && lv > 0)
        {
            var arc = Math.Max(3f, 360f * Math.Min(lv, 100) / 100f);
            if (fx.Pulse > 0)
                using (var glow = new Pen(Color.FromArgb((int)(110 * fx.Pulse * fx.Alpha / 255), fx.Accent), m.Stroke * 2.8f)) g.DrawArc(glow, r, -90, arc);
            using (var pen = new Pen(Color.FromArgb(fx.Alpha, fx.Accent), m.Stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(pen, r, -90, arc);
            if (fx.Sweep >= 0)
            {
                var head = (float)(arc * Ease(fx.Sweep));
                var fade = Math.Sin(Math.PI * fx.Sweep);
                const int parts = 10;
                const float trail = 70;
                for (var i = 0; i < parts; i++)
                {
                    var end = head - trail * i / parts;
                    var start = Math.Max(0, head - trail * (i + 1) / parts);
                    if (end - start < 0.5f) break;
                    using var shine = new Pen(Color.FromArgb((int)(230 * fade * (1 - i / (float)parts)), Color.White), m.Stroke * 0.8f);
                    g.DrawArc(shine, r, -90 + start, end - start);
                }
            }
        }
        Glyph(g, BatteryVisuals.GlyphOf(kind), m.RingGlyph, Color.FromArgb(fx.Alpha, fx.Fg), r);
        if (fx.Charging)
        {
            var br = 5f * m.Unit;
            var badge = new RectangleF(r.Right - m.Unit - br, r.Bottom - m.Unit - br, br * 2, br * 2);
            CutOut(g, RectangleF.Inflate(badge, 1.4f * m.Unit, 1.4f * m.Unit), fx.Bg);
            using (var fill = new SolidBrush(Color.FromArgb(fx.Alpha, fx.Accent))) g.FillEllipse(fill, badge);
            using var bolt = BoltPath(RectangleF.Inflate(badge, -br * 0.42f, -br * 0.3f));
            using var ink = new SolidBrush(Color.FromArgb(fx.Alpha, 0x12, 0x12, 0x12));
            g.FillPath(ink, bolt);
        }
    }

    private static void PaintCapsule(Graphics g, RectangleF box, M m, DeviceKind kind, Fx fx)
    {
        Glyph(g, BatteryVisuals.GlyphOf(kind), m.Glyph, Color.FromArgb(fx.Alpha, fx.Fg), new RectangleF(box.X, (box.Height - m.Glyph) / 2, m.Glyph, m.Glyph));
        var cell = new RectangleF(box.X + m.Glyph + m.Gap * 0.7f, (box.Height - m.CellH) / 2, m.CellW, m.CellH);
        var outline = Color.FromArgb(fx.Alpha * 150 / 255, fx.Fg);
        if (fx.Pulse > 0)
            using (var glow = new Pen(Color.FromArgb((int)(120 * fx.Pulse * fx.Alpha / 255), fx.Accent), 3.2f * m.Unit))
                RoundedOutline(g, glow, RectangleF.Inflate(cell, 0.6f * m.Unit, 0.6f * m.Unit), 3.5f * m.Unit);
        using (var pen = new Pen(outline, 1.2f * m.Unit)) RoundedOutline(g, pen, cell, 3 * m.Unit);
        using (var nub = new SolidBrush(outline)) Rounded(g, nub, new RectangleF(cell.Right + 0.8f * m.Unit, cell.Y + cell.Height * 0.3f, m.Nub, cell.Height * 0.4f), m.Unit);
        var inner = RectangleF.Inflate(cell, -2.2f * m.Unit, -2.2f * m.Unit);
        var fill = RectangleF.Empty;
        if (fx.Level is { } lv && lv > 0)
        {
            fill = new RectangleF(inner.X, inner.Y, Math.Max(1.5f * m.Unit, inner.Width * Math.Min(lv, 100) / 100f), inner.Height);
            using (var brush = new SolidBrush(Color.FromArgb(fx.Alpha, fx.Accent))) Rounded(g, brush, fill, 1.5f * m.Unit);
            Shine(g, fill, fx.Sweep, m);
        }
        if (fx.Charging)
        {
            var bh = cell.Height + 1.5f * m.Unit;
            using var bolt = BoltPath(new RectangleF(cell.X + (cell.Width - bh * 0.62f) / 2, cell.Y - 0.75f * m.Unit, bh * 0.62f, bh));
            var state = g.Save();
            using (var lit = new SolidBrush(Color.FromArgb(fx.Alpha, fx.Fg)))
            {
                g.SetClip(fill, CombineMode.Exclude);
                g.FillPath(lit, bolt);
            }
            g.Restore(state);
            if (!fill.IsEmpty)
            {
                state = g.Save();
                g.SetClip(fill);
                using var dark = new SolidBrush(Color.FromArgb(fx.Alpha, 0x12, 0x12, 0x12));
                g.FillPath(dark, bolt);
                g.Restore(state);
            }
        }
    }

    private static void PaintBar(Graphics g, RectangleF box, M m, DeviceKind kind, Fx fx)
    {
        var glyphBox = new RectangleF(box.X, (box.Height - m.Glyph) / 2f - 2 * m.Unit, m.Glyph, m.Glyph);
        Glyph(g, BatteryVisuals.GlyphOf(kind), m.Glyph, Color.FromArgb(fx.Alpha, fx.Fg), glyphBox);
        var barH = Math.Max(2f, 2.5f * m.Unit);
        var track = new RectangleF(box.X + 1, glyphBox.Bottom + 2 * m.Unit, m.Glyph - 2, barH);
        using (var brush = new SolidBrush(Color.FromArgb(fx.Alpha * 60 / 255, fx.Fg))) Rounded(g, brush, track, barH / 2);
        if (fx.Level is { } lv && lv > 0)
        {
            var fill = new RectangleF(track.X, track.Y, Math.Max(barH, track.Width * Math.Min(lv, 100) / 100f), barH);
            if (fx.Pulse > 0)
                using (var glow = new SolidBrush(Color.FromArgb((int)(100 * fx.Pulse * fx.Alpha / 255), fx.Accent)))
                    Rounded(g, glow, RectangleF.Inflate(fill, 1.5f * m.Unit, 1.5f * m.Unit), barH);
            using (var brush = new SolidBrush(Color.FromArgb(fx.Alpha, fx.Accent))) Rounded(g, brush, fill, barH / 2);
            Shine(g, fill, fx.Sweep, m);
        }
        if (fx.Charging) CornerBolt(g, glyphBox, m, fx);
    }

    private static void CornerBolt(Graphics g, RectangleF glyphBox, M m, Fx fx)
    {
        var h = m.Glyph * 0.62f;
        using var bolt = BoltPath(new RectangleF(glyphBox.Right - h * 0.55f, glyphBox.Y - h * 0.22f, h * 0.62f, h));
        using (var halo = new Pen(Color.Black, 2.6f * m.Unit) { LineJoin = LineJoin.Round })
        using (var cut = (GraphicsPath)bolt.Clone())
        {
            cut.Widen(halo);
            CutOut(g, cut, fx.Bg);
            CutOut(g, bolt, fx.Bg);
        }
        using var ink = new SolidBrush(Color.FromArgb(fx.Alpha, fx.Accent));
        g.FillPath(ink, bolt);
    }

    private static GraphicsPath BoltPath(RectangleF r)
    {
        PointF P(float x, float y) => new(r.X + r.Width * x, r.Y + r.Height * y);
        var path = new GraphicsPath();
        path.AddPolygon([P(0.66f, 0), P(0.04f, 0.58f), P(0.46f, 0.58f), P(0.32f, 1), P(0.96f, 0.4f), P(0.54f, 0.4f)]);
        return path;
    }

    private static void CutOut(Graphics g, RectangleF ellipse, Color bg)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(ellipse);
        CutOut(g, path, bg);
    }

    private static void CutOut(Graphics g, GraphicsPath path, Color bg)
    {
        var mode = g.CompositingMode;
        g.CompositingMode = CompositingMode.SourceCopy;
        using (var clear = new SolidBrush(bg)) g.FillPath(clear, path);
        g.CompositingMode = mode;
    }

    private static void Shine(Graphics g, RectangleF fill, double sweep, M m)
    {
        if (sweep < 0 || fill.Width < 1) return;
        var band = Math.Max(6 * m.Unit, fill.Width * 0.45f);
        var left = fill.X - band + (fill.Width + band) * (float)Ease(sweep);
        var fade = Math.Sin(Math.PI * sweep);
        var state = g.Save();
        g.SetClip(fill);
        var r = new RectangleF(left, fill.Y - 1, band, fill.Height + 2);
        using (var brush = new LinearGradientBrush(new PointF(r.Left - 0.5f, 0), new PointF(r.Right + 0.5f, 0), Color.Transparent, Color.Transparent))
        {
            var white = Color.FromArgb((int)(210 * fade), Color.White);
            brush.InterpolationColors = new ColorBlend { Colors = [Color.FromArgb(0, Color.White), white, Color.FromArgb(0, Color.White)], Positions = [0f, 0.5f, 1f] };
            g.FillRectangle(brush, r);
        }
        g.Restore(state);
    }

    private static Color Accent(BatteryDevice d, BatteryHubSettings s, Color fg)
    {
        string? hex = d.State == ChargeState.Charging ? s.ChargingColor : d.IsLow(s.LowThreshold) ? s.LowColor : s.LevelColor;
        return hex is not null && ColorUtil.TryParse(hex, out var a) ? Color.FromArgb(255, a.R, a.G, a.B) : fg;
    }

    private static void Rounded(Graphics g, Brush brush, RectangleF r, float radius)
    {
        var rad = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
        if (rad < 0.5f) { g.FillRectangle(brush, r); return; }
        using var path = new GraphicsPath();
        var dia = rad * 2;
        path.AddArc(r.X, r.Y, dia, dia, 180, 90);
        path.AddArc(r.Right - dia, r.Y, dia, dia, 270, 90);
        path.AddArc(r.Right - dia, r.Bottom - dia, dia, dia, 0, 90);
        path.AddArc(r.X, r.Bottom - dia, dia, dia, 90, 90);
        path.CloseFigure();
        g.FillPath(brush, path);
    }

    private static bool TaskbarIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is not int light || light == 0;
    }

    private static bool WindowsAnimations() => !SystemParametersInfo(0x1042  , 0, out var on, 0) || on;

    private static void RoundedOutline(Graphics g, Pen pen, RectangleF r, float radius)
    {
        var rad = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
        using var path = new GraphicsPath();
        var dia = rad * 2;
        path.AddArc(r.X, r.Y, dia, dia, 180, 90);
        path.AddArc(r.Right - dia, r.Y, dia, dia, 270, 90);
        path.AddArc(r.Right - dia, r.Bottom - dia, dia, dia, 0, 90);
        path.AddArc(r.X, r.Bottom - dia, dia, dia, 90, 90);
        path.CloseFigure();
        g.DrawPath(pen, path);
    }

    public void Dispose()
    {
        if (_host != IntPtr.Zero) PostMessage(_host, WM_APP_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(TimeSpan.FromSeconds(2));
    }


    private delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);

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

    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)] private struct TRACKMOUSEEVENT { public uint cbSize, dwFlags; public IntPtr hwndTrack; public uint dwHoverTime; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
        public uint bmiColors;
    }


    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG msg, IntPtr h, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr proc);
    private static IntPtr SetTimer(IntPtr h, int id, uint ms, IntPtr proc) => SetTimer(h, (IntPtr)id, ms, proc);
    [DllImport("user32.dll")] private static extern bool KillTimer(IntPtr h, IntPtr id);
    private static bool KillTimer(IntPtr h, int id) => KillTimer(h, (IntPtr)id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT e);
    [DllImport("user32.dll")] private static extern IntPtr LoadCursor(IntPtr inst, int id);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, IntPtr ptDst, ref SIZE size, IntPtr src, ref POINT ptSrc, uint key, ref BLENDFUNCTION blend, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, uint flags, uint id, string? text);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr h, IntPtr tpm);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint param, [MarshalAs(UnmanagedType.Bool)] out bool value, uint winIni);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
