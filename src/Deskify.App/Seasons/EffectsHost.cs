using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Deskify.Core.Logging;
using Deskify.Core.Seasons;
using Deskify.Core.Settings;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace Deskify.Seasons;

public sealed unsafe class EffectsHost : IDisposable
{
    private const string Src = "Seasons";
    private const string ClassName = "DeskifyEffects";

    private readonly SettingsService _settings;
    private readonly Func<IReadOnlyList<(IntPtr Hwnd, double RadiusDip)>> _shapes;
    private Runner? _runner;
    private volatile SeasonSettings _cfg = new();
    private string _applied = "";

    public EffectsHost(SettingsService settings, Func<IReadOnlyList<(IntPtr Hwnd, double RadiusDip)>> shapes)
    {
        _settings = settings;
        _shapes = shapes;
    }

    public string Status { get; private set; } = "Off";
    public event EventHandler? StatusChanged;

    public void Start()
    {
        _settings.Settled += (_, _) => Apply();
        Apply();
    }

    public SeasonSettings Read() => _settings.GetModule<SeasonSettings>(SeasonSettings.ModuleId).Normalize();

    public void Apply()
    {
        var s = Read();
        var json = System.Text.Json.JsonSerializer.Serialize(s);
        if (json == _applied) return;
        _applied = json;
        _cfg = s;
        if (s.Enabled && _runner is null)
        {
            _runner = new Runner(this);
            _runner.Start();
        }
        else if (!s.Enabled && _runner is not null)
        {
            _runner.Stopping = true;
            _runner = null;
            SetStatus("Off");
        }
    }

    private void SetStatus(string s)
    {
        if (s == Status) return;
        Status = s;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ClearDrifts()
    {
        if (_runner is { } r) r.ClearRequested = true;
    }

    public void Dispose()
    {
        var r = _runner;
        _runner = null;
        r?.Quit();
    }


    private sealed class Runner(EffectsHost host)
    {
    public volatile bool Stopping, ClearRequested;
    private Thread? _thread;
    private uint _threadId;
    private SeasonSettings _cfg => host._cfg;
    private bool _stopping => Stopping;
    private IReadOnlyList<(IntPtr Hwnd, double RadiusDip)> _shapes() => host._shapes();
    private void SetStatus(string s) { if (!Stopping) host.SetStatus(s); }

    public void Start()
    {
        _thread = new Thread(ThreadMain) { IsBackground = true, Name = "Deskify seasonal effects" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public void Quit()
    {
        Stopping = true;
        if (_threadId != 0) PostThreadMessage(_threadId, 0x0012  , IntPtr.Zero, IntPtr.Zero);
        _thread?.Join(1000);
    }

    private sealed class Screen
    {
        public IntPtr Hwnd;
        public DesktopWindowTarget? Target;
        public ContainerVisual Root = null!;
        public ContainerVisual DriftLayer = null!, ParticleLayer = null!;
        public readonly Dictionary<long, DriftSprites> Drifts = [];
        public ParticleField Field = null!;
        public SpriteVisual[] Sprites = [];
        public int[] Versions = [];
        public float[] Shown = [];
        public float[] Turned = [];
        public int Visible;
        public RECT Monitor;
        public float Scale = 1;
    }

    private sealed class DriftSprites
    {
        public ContainerVisual Box = null!;
        public SpriteVisual[] Cols = [];
        public float[] Shown = [];
        public bool[] Off = [];
        public int Layout = -1;
    }

    private Compositor _compositor = null!;
    private CompositionBrush? _dotBrush, _lumpBrush, _wiltBrush, _driftBrush;
    private int _fps = -1;
    private readonly List<Screen> _screens = [];
    private readonly Services.RenderPacer _pacer = new();
    private CompositionBrush[] _brushes = [];
    private EffectKind _kind;
    private SeasonSettings _running = new();
    private WndProc? _proc;
    private double _fade, _lastObstacles, _lastChecks, _lastZ;
    private bool _paused;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastFrame;
    private bool _rebuild;
    private const int WakeTimer = 1;

    private void ThreadMain()
    {
        _threadId = GetCurrentThreadId();
        try
        {
            EnsureDispatcherQueue();
            _compositor = new Compositor();
            _proc = HostProc;
            var wc = new WNDCLASSEX { cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), hInstance = GetModuleHandle(null), lpszClassName = ClassName };
            RegisterClassEx(ref wc);
            _running = _cfg;
            _kind = SeasonCalendar.Resolve(_running, DateTime.Now);
            BuildScreens();
            Log.Info(Src, $"{SeasonCalendar.Name(_kind)} on {_screens.Count} screen(s).");
            SetStatus(SeasonCalendar.Name(_kind));
            _lastFrame = _clock.Elapsed.TotalSeconds;
            Checks();
            _pacer.Start(Math.Max(0, _fps));
            _pacer.Next();
            _pacer.RunLoop(SafeFrame);
        }
        catch (Exception ex) { Log.Error(Src, "Seasonal effects stopped.", ex); SetStatus("Couldn't start"); }
        finally
        {
            _pacer.Stop();
            DestroyScreens();
            _threadId = 0;
            _pacer.Dispose();
        }
    }

    private void SafeFrame()
    {
        try { Frame(); }
        catch (Exception ex)
        {
            Log.Error(Src, "Effects frame failed; stopping.", ex);
            PostQuitMessage(0);
        }
    }

    private void Frame()
    {
        var now = _clock.Elapsed.TotalSeconds;
        var dt = (float)Math.Clamp(now - _lastFrame, 0, 0.1);
        _lastFrame = now;

        if (_rebuild) { _rebuild = false; DestroyScreens(); BuildScreens(); }
        var cfg = _cfg;
        if (!ReferenceEquals(cfg, _running)) Reconfigure(cfg);
        if (now - _lastChecks > 1) { _lastChecks = now; Checks(); }
        if (now - _lastObstacles > 0.1) { _lastObstacles = now; UpdateObstacles(); }
        if (now - _lastZ > 0.75)
        {
            _lastZ = now;
            if (_running.Layer == "desktop") KeepAboveWidgets();
            else if (_running.BehindTaskbar) KeepUnderTaskbar();
        }
        if (ClearRequested)
        {
            ClearRequested = false;
            foreach (var s in _screens) s.Field.Clear();
        }
        GetCursorPos(out var cursor);

        var target = _stopping || _paused ? 0 : 1;
        _fade = target > _fade ? Math.Min(1, _fade + dt / 0.9) : Math.Max(0, _fade - dt / 0.5);
        foreach (var s in _screens)
        {
            s.Root.Opacity = (float)_fade;
            var m = s.Monitor;
            var inside = cursor.X >= m.L && cursor.X < m.R && cursor.Y >= m.T && cursor.Y < m.B;
            s.Field.SetCursor(inside ? cursor.X - m.L : float.NaN, cursor.Y - m.T, dt);
            s.Field.Step(dt);
            Draw(s);
            DrawDrifts(s);
        }
        Stats(now);

        if (_fade <= 0 && _stopping) { PostQuitMessage(0); return; }
        if (_fade <= 0 && _paused)
        {
            foreach (var s in _screens) ShowWindow(s.Hwnd, 0);
            _pacer.Stop();
            if (_screens.Count > 0) SetTimer(_screens[0].Hwnd, WakeTimer, 1000, IntPtr.Zero);
            return;
        }
        _pacer.Next();
    }

    private static readonly bool StatsOn = Environment.GetEnvironmentVariable("DESKIFY_EFFECTS_STATS") == "1";
    private double _statsAt = -1, _busy;
    private int _frames, _dumps;

    private void Stats(double now)
    {
        if (!StatsOn) return;
        _frames++;
        _busy += _clock.Elapsed.TotalSeconds - now;
        if (_statsAt < 0) { _statsAt = now; _frames = 0; _busy = 0; return; }
        if (now - _statsAt < 5) return;
        var n = _screens.Sum(x => x.Field.Count);
        var resting = _screens.Sum(x => x.Field.RestCount) + (int)_screens.Sum(x => x.Field.Drifts.Sum(d => d.Material) / 20);
        Log.Info(Src, $"Stats: {_kind}, {n} particles ({resting} resting), {_frames / (now - _statsAt):0} fps, {_busy * 1000 / Math.Max(1, _frames):0.00} ms a frame, obstacles {_screens.Sum(x => x.Field.Obstacles.Count)}, fade {_fade:0.00}, paused {_paused}.");
        if (_screens.Count > 0 && _dumps++ < 3) DumpField(_screens[0]);
        _statsAt = now; _frames = 0; _busy = 0;
    }

    private void DumpField(Screen s)
    {
        try
        {
            var f = s.Field;
            int w = (int)f.Width / 2, h = (int)f.Height / 2;
            using var bmp = new System.Drawing.Bitmap(w, h);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.FromArgb(32, 40, 52));
                g.ScaleTransform(0.5f, 0.5f);
                using var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(120, 160, 220), 2);
                foreach (var o in f.Obstacles)
                {
                    using var path = Nimbus.PanelIcons.RoundRect(new System.Drawing.RectangleF(o.X, o.Y, o.W, o.H), o.Radius);
                    g.DrawPath(pen, path);
                }
                g.DrawLine(pen, 0, f.Ground, f.Width, f.Ground);
                using (var snow = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(230, 235, 245, 255)))
                using (var hidden = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(90, 255, 120, 120)))
                    foreach (var d in f.Drifts)
                        for (int i = 0; i < d.Columns; i++)
                            if (d.Depth[i] > 0.2f)
                                g.FillRectangle(d.Hidden[i] ? hidden : snow, d.X + i * d.Cw, d.Y + d.Base[i] - d.Depth[i], d.Cw, d.Depth[i]);
                for (int i = 0; i < f.Total; i++)
                {
                    var p = f.At(i);
                    var c = p.State switch
                    {
                        ParticleState.Resting => System.Drawing.Color.FromArgb((int)(255 * Math.Clamp(p.Alpha, 0, 1)), 255, 230, 120),
                        ParticleState.Sliding => System.Drawing.Color.FromArgb(255, 255, 120, 120),
                        _ => System.Drawing.Color.FromArgb((int)(255 * Math.Clamp(p.Alpha, 0, 1)), 240, 245, 255),
                    };
                    using var b = new System.Drawing.SolidBrush(c);
                    var r = Math.Max(1.5f, _kind == EffectKind.Rain ? 1.5f : p.Size / 2);
                    g.FillEllipse(b, p.X - r, p.Y - r, r * 2, r * 2);
                }
            }
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Deskify", "logs");
            bmp.Save(Path.Combine(dir, $"effects-{_kind}-{_dumps}.png"));
        }
        catch (Exception ex) { Log.Debug(Src, "Field dump failed: " + ex.Message); }
    }

    private void Reconfigure(SeasonSettings cfg, bool force = false)
    {
        var kind = SeasonCalendar.Resolve(cfg, DateTime.Now);
        var layerChanged = cfg.Layer != _running.Layer || cfg.BehindTaskbar != _running.BehindTaskbar || cfg.ShowInScreenshots != _running.ShowInScreenshots;
        _running = cfg;
        _fps = -1;
        if (force || kind != _kind || cfg.Color != _brushColor || layerChanged)
        {
            _kind = kind;
            DestroyScreens();
            BuildScreens();
            SetStatus(SeasonCalendar.Name(kind));
            return;
        }
        foreach (var s in _screens) s.Field.Configure(cfg, s.Scale);
    }

    private void Checks()
    {
        var paused = (_running.PauseFullscreen && Nimbus.NimbusHost.ForegroundIsFullscreen()) || (_running.PauseBatterySaver && BatterySaverOn()) || Locked();
        var fps = _running.FrameRate switch { "60" => 60, "30" => 30, _ => 0 };
        if (_running.SaveOnBattery && OnBattery()) fps = fps == 0 ? 60 : Math.Min(fps, 60);
        if (fps != _fps)
        {
            _fps = fps;
            if (_pacer.Running) _pacer.Start(fps);
        }
        if (paused != _paused)
        {
            _paused = paused;
            SetStatus(paused ? $"{SeasonCalendar.Name(_kind)} (paused)" : SeasonCalendar.Name(_kind));
        }
        if (_running.Effect == "auto" && SeasonCalendar.Resolve(_running, DateTime.Now) != _kind) Reconfigure(_running, force: true);
    }

    private static bool Locked()
    {
        var desk = OpenInputDesktop(0, false, 0x0100  );
        if (desk == IntPtr.Zero) return true;
        CloseDesktop(desk);
        return false;
    }

    private static bool OnBattery() => GetSystemPowerStatus(out var st) && st.ACLineStatus == 0;

    private static bool BatterySaverOn()
    {
        try { return Windows.System.Power.PowerManager.EnergySaverStatus == Windows.System.Power.EnergySaverStatus.On; }
        catch { return false; }
    }

    private void Wake()
    {
        if (_screens.Count > 0) KillTimer(_screens[0].Hwnd, WakeTimer);
        foreach (var s in _screens) ShowWindow(s.Hwnd, 4  );
        if (_running.Layer == "desktop") KeepAboveWidgets();
        _lastFrame = _clock.Elapsed.TotalSeconds;
        _pacer.Start(Math.Max(0, _fps));
        _pacer.Next();
    }

    private IntPtr HostProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case 0x0113  when w == WakeTimer:
                Checks();
                if (!_paused || _stopping)
                {
                    if (_stopping) { PostQuitMessage(0); return IntPtr.Zero; }
                    Wake();
                }
                return IntPtr.Zero;
            case 0x007E  :
            case 0x02E0  :
                _rebuild = true;
                return IntPtr.Zero;
            case 0x0084  :
                return new IntPtr(-1);
            case 0x0021  :
                return new IntPtr(3);
        }
        return DefWindowProc(h, msg, w, l);
    }


    private string _brushColor = "";

    private void BuildScreens()
    {
        _brushColor = _running.Color;
        _brushes = MakeBrushes(_kind, _running.Color);
        MakeExtraBrushes();
        var monitors = new List<(RECT Mon, RECT Work, IntPtr H)>();
        MonitorEnumProc cb = (h, _, _, _) =>
        {
            var mi = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(h, ref mi)) monitors.Add((mi.rcMonitor, mi.rcWork, h));
            return true;
        };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero);
        GC.KeepAlive(cb);
        var over = _running.Layer == "over";
        foreach (var (mon, work, hmon) in monitors)
        {
            const uint WS_POPUP = 0x80000000;
            uint ex = 0x00200000  | 0x20  | 0x80000  | 0x80  | 0x08000000  | (over ? 0x8u  : 0);
            var hwnd = CreateWindowEx(ex, ClassName, "Deskify effects", WS_POPUP, mon.L, mon.T, mon.R - mon.L, mon.B - mon.T, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
            if (hwnd == IntPtr.Zero) continue;
            SetLayeredWindowAttributes(hwnd, 0, 255, 2  );
            if (!_running.ShowInScreenshots) SetWindowDisplayAffinity(hwnd, 0x11  );
            GetDpiForMonitor(hmon, 0, out var dpiX, out _);
            var scale = dpiX > 0 ? dpiX / 96f : 1;
            var screen = new Screen { Hwnd = hwnd, Monitor = mon, Scale = scale };
            screen.Target = CreateTarget(hwnd);
            screen.Root = _compositor.CreateContainerVisual();
            screen.Root.RelativeSizeAdjustment = Vector2.One;
            screen.Root.Opacity = (float)_fade;
            screen.DriftLayer = _compositor.CreateContainerVisual();
            screen.ParticleLayer = _compositor.CreateContainerVisual();
            screen.Root.Children.InsertAtBottom(screen.DriftLayer);
            screen.Root.Children.InsertAtTop(screen.ParticleLayer);
            screen.Target.Root = screen.Root;
            screen.Field = new ParticleField(_kind);
            screen.Field.Resize(mon.R - mon.L, mon.B - mon.T, (_running.BehindTaskbar ? mon.B : work.B) - mon.T);
            screen.Field.Configure(_running, scale);
            _screens.Add(screen);
            if (!over) SetWindowPos(hwnd, new IntPtr(1)  , 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            ShowWindow(hwnd, 4  );
        }
        if (!over) KeepAboveWidgets();
        else if (_running.BehindTaskbar) KeepUnderTaskbar();
        UpdateObstacles();
    }

    private void DestroyScreens()
    {
        foreach (var s in _screens)
        {
            try
            {
                foreach (var v in s.Sprites) v?.Dispose();
                foreach (var d in s.Drifts.Values) { foreach (var c in d.Cols) c.Dispose(); d.Box.Dispose(); }
                s.DriftLayer.Dispose();
                s.ParticleLayer.Dispose();
                s.Root.Dispose();
                s.Target?.Dispose();
            }
            catch (Exception ex) { Log.Debug(Src, "Visual cleanup: " + ex.Message); }
            DestroyWindow(s.Hwnd);
        }
        _screens.Clear();
        foreach (var b in _brushes) b.Dispose();
        _brushes = [];
        foreach (var b in new[] { _dotBrush, _lumpBrush, _wiltBrush, _driftBrush }) b?.Dispose();
        _dotBrush = _lumpBrush = _wiltBrush = _driftBrush = null;
    }

    private DesktopWindowTarget CreateTarget(IntPtr hwnd)
    {
        var unknown = ((WinRT.IWinRTObject)_compositor).NativeObject.ThisPtr;
        var iid = new Guid("29E691FA-4567-4DCA-B319-D0F207EB6807");
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in iid, out var interop));
        try
        {
            var vtbl = *(IntPtr**)interop;
            var create = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, IntPtr*, int>)vtbl[3];
            IntPtr target;
            Marshal.ThrowExceptionForHR(create(interop, hwnd, 0, &target));
            try { return DesktopWindowTarget.FromAbi(target); }
            finally { Marshal.Release(target); }
        }
        finally { Marshal.Release(interop); }
    }

    private CompositionBrush[] MakeBrushes(EffectKind kind, string custom)
    {
        Color C(byte r, byte g, byte b, byte a = 255) => Color.FromArgb(a, r, g, b);
        var has = SeasonSettings.TryParseColor(custom, out var cc);
        Color Shade(Color c, float k) => k >= 1
            ? C((byte)(c.R + (255 - c.R) * (k - 1)), (byte)(c.G + (255 - c.G) * (k - 1)), (byte)(c.B + (255 - c.B) * (k - 1)), c.A)
            : C((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k), c.A);
        Color[] palette = kind switch
        {
            EffectKind.Snow => [has ? C(cc.R, cc.G, cc.B) : C(246, 250, 255)],
            EffectKind.Rain => [has ? C(cc.R, cc.G, cc.B) : C(196, 214, 236)],
            EffectKind.Leaves => has
                ? [Shade(C(cc.R, cc.G, cc.B), 1), Shade(C(cc.R, cc.G, cc.B), 0.8f), Shade(C(cc.R, cc.G, cc.B), 1.2f), Shade(C(cc.R, cc.G, cc.B), 0.65f), Shade(C(cc.R, cc.G, cc.B), 1.35f)]
                : [C(214, 96, 40), C(234, 152, 42), C(188, 58, 36), C(158, 108, 42), C(226, 182, 64)],
            _ => has
                ? [Shade(C(cc.R, cc.G, cc.B), 1), Shade(C(cc.R, cc.G, cc.B), 1.2f), Shade(C(cc.R, cc.G, cc.B), 0.9f), Shade(C(cc.R, cc.G, cc.B), 1.35f), Shade(C(cc.R, cc.G, cc.B), 1.1f)]
                : [C(255, 183, 199), C(255, 207, 218), C(248, 168, 190), C(255, 226, 233), C(244, 158, 184)],
        };
        var list = new List<CompositionBrush>();
        foreach (var c in palette)
        {
            switch (kind)
            {
                case EffectKind.Rain:
                    var lin = _compositor.CreateLinearGradientBrush();
                    lin.StartPoint = new Vector2(0.5f, 0);
                    lin.EndPoint = new Vector2(0.5f, 1);
                    lin.ColorStops.Add(_compositor.CreateColorGradientStop(0, C(c.R, c.G, c.B, 0)));
                    lin.ColorStops.Add(_compositor.CreateColorGradientStop(1, C(c.R, c.G, c.B, 210)));
                    list.Add(lin);
                    break;
                case EffectKind.Snow:
                    list.Add(Radial(c, (0, 255), (0.35f, 235), (0.7f, 95), (1, 0)));
                    break;
                case EffectKind.Leaves:
                    list.Add(Radial(c, (0, 255), (0.78f, 255), (0.9f, 230), (1, 0), centerLight: Shade(c, 1.18f)));
                    break;
                default:
                    list.Add(Radial(c, (0, 255), (0.6f, 250), (0.86f, 220), (1, 0), centerLight: Shade(c, 1.3f)));
                    break;
            }
        }
        return [.. list];

        CompositionBrush Radial(Color c, (float At, byte A) s0, (float At, byte A) s1, (float At, byte A) s2, (float At, byte A) s3, Color? centerLight = null)
        {
            var b = _compositor.CreateRadialGradientBrush();
            var inner = centerLight ?? c;
            b.ColorStops.Add(_compositor.CreateColorGradientStop(s0.At, C(inner.R, inner.G, inner.B, s0.A)));
            b.ColorStops.Add(_compositor.CreateColorGradientStop(s1.At, C(c.R, c.G, c.B, s1.A)));
            b.ColorStops.Add(_compositor.CreateColorGradientStop(s2.At, C(c.R, c.G, c.B, s2.A)));
            b.ColorStops.Add(_compositor.CreateColorGradientStop(s3.At, C(c.R, c.G, c.B, s3.A)));
            return b;
        }
    }

    private void MakeExtraBrushes()
    {
        Color C(byte r, byte g, byte b, byte a = 255) => Color.FromArgb(a, r, g, b);
        var has = SeasonSettings.TryParseColor(_running.Color, out var cc);
        var snow = has ? C(cc.R, cc.G, cc.B) : C(246, 250, 255);
        var main = _kind == EffectKind.Rain ? (has ? C(cc.R, cc.G, cc.B) : C(206, 222, 242)) : snow;
        CompositionBrush Round(Color c, byte mid)
        {
            var b = _compositor.CreateRadialGradientBrush();
            b.ColorStops.Add(_compositor.CreateColorGradientStop(0, C(c.R, c.G, c.B, 255)));
            b.ColorStops.Add(_compositor.CreateColorGradientStop(0.55f, C(c.R, c.G, c.B, mid)));
            b.ColorStops.Add(_compositor.CreateColorGradientStop(1, C(c.R, c.G, c.B, 0)));
            return b;
        }
        _dotBrush = Round(main, 200);
        _lumpBrush = Round(snow, 245);
        var wilt = _compositor.CreateRadialGradientBrush();
        wilt.ColorStops.Add(_compositor.CreateColorGradientStop(0, C(236, 190, 182)));
        wilt.ColorStops.Add(_compositor.CreateColorGradientStop(0.55f, C(214, 160, 140, 250)));
        wilt.ColorStops.Add(_compositor.CreateColorGradientStop(0.86f, C(160, 104, 78, 225)));
        wilt.ColorStops.Add(_compositor.CreateColorGradientStop(1, C(150, 96, 70, 0)));
        _wiltBrush = wilt;
        var drift = _compositor.CreateLinearGradientBrush();
        drift.StartPoint = new Vector2(0.5f, 0);
        drift.EndPoint = new Vector2(0.5f, 1);
        var a = (byte)(255 * _running.Opacity);
        drift.ColorStops.Add(_compositor.CreateColorGradientStop(0, C(snow.R, snow.G, snow.B, a)));
        drift.ColorStops.Add(_compositor.CreateColorGradientStop(1, C((byte)(snow.R * 0.86), (byte)(snow.G * 0.9), (byte)Math.Min(255, snow.B * 0.97), (byte)(a * 0.92))));
        _driftBrush = drift;
    }

    private CompositionBrush BrushFor(in Particle p) => p.Tint switch
    {
        ParticleField.DotTint => _dotBrush!,
        ParticleField.LumpTint => _lumpBrush!,
        ParticleField.WiltTint => _wiltBrush!,
        _ => _brushes[p.Tint % _brushes.Length],
    };

    private void DrawDrifts(Screen s)
    {
        var seen = new HashSet<long>();
        foreach (var d in s.Field.Drifts)
        {
            seen.Add(d.Id);
            if (!s.Drifts.TryGetValue(d.Id, out var v))
            {
                v = new DriftSprites { Box = _compositor.CreateContainerVisual() };
                s.DriftLayer.Children.InsertAtTop(v.Box);
                s.Drifts[d.Id] = v;
            }
            var n = d.Columns;
            if (v.Layout != d.Layout || v.Cols.Length != n)
            {
                v.Box.Children.RemoveAll();
                foreach (var c in v.Cols) c?.Dispose();
                v.Cols = new SpriteVisual[n];
                v.Shown = new float[n];
                v.Off = new bool[n];
                v.Layout = d.Layout;
            }
            var depth = d.Depth;
            for (int i = 0; i < n; i++)
            {
                var a = depth[Math.Max(0, i - 1)];
                var b = depth[Math.Min(n - 1, i + 1)];
                var shown = (a + 2 * depth[i] + b) / 4;
                var off = shown < 0.35f || d.Hidden[i];
                var col = v.Cols[i];
                if (col is null)
                {
                    if (off) continue;
                    col = v.Cols[i] = _compositor.CreateSpriteVisual();
                    col.Brush = _driftBrush;
                    v.Box.Children.InsertAtTop(col);
                    v.Shown[i] = -1;
                }
                if (off != v.Off[i]) { v.Off[i] = off; col.IsVisible = !off; }
                if (off || Math.Abs(shown - v.Shown[i]) < 0.2f && v.Shown[i] >= 0) continue;
                v.Shown[i] = shown;
                col.Offset = new Vector3(d.X + i * d.Cw, d.Y + d.Base[i] - shown, 0);
                col.Size = new Vector2(d.Cw + 0.6f, shown + 0.5f);
            }
        }
        foreach (var id in s.Drifts.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            var v = s.Drifts[id];
            foreach (var c in v.Cols) c?.Dispose();
            s.DriftLayer.Children.Remove(v.Box);
            v.Box.Dispose();
            s.Drifts.Remove(id);
        }
    }

    private void Draw(Screen s)
    {
        var f = s.Field;
        var n = f.Total;
        if (s.Sprites.Length < n)
        {
            var size = Math.Min(ParticleField.MaxParticles * 2, Math.Max(n, s.Sprites.Length * 2));
            var old = s.Sprites.Length;
            Array.Resize(ref s.Sprites, size);
            Array.Resize(ref s.Versions, size);
            Array.Resize(ref s.Shown, size);
            Array.Resize(ref s.Turned, size);
            for (int i = old; i < size; i++)
            {
                var v = _compositor.CreateSpriteVisual();
                v.AnchorPoint = new Vector2(0.5f, 0.5f);
                s.Sprites[i] = v;
                s.Versions[i] = -1;
                s.Shown[i] = -1;
                s.Turned[i] = float.NaN;
            }
        }
        while (s.Visible < n) s.ParticleLayer.Children.InsertAtTop(s.Sprites[s.Visible++]);
        while (s.Visible > n) s.ParticleLayer.Children.Remove(s.Sprites[--s.Visible]);

        var rain = _kind == EffectKind.Rain;
        var oval = _kind is EffectKind.Leaves or EffectKind.Blossom;
        for (int i = 0; i < n; i++)
        {
            ref var p = ref f.At(i);
            var v = s.Sprites[i];
            if (s.Versions[i] != p.Version)
            {
                s.Versions[i] = p.Version;
                var bit = p.Tint is ParticleField.DotTint or ParticleField.LumpTint;
                var size = bit ? new Vector2(p.Size, p.Size)
                    : rain ? new Vector2(Math.Max(1.2f, 1.5f * s.Scale), p.Size)
                    : _kind == EffectKind.Leaves ? new Vector2(p.Size, p.Size * 0.55f)
                    : _kind == EffectKind.Blossom ? new Vector2(p.Size, p.Size * 0.78f)
                    : new Vector2(p.Size, p.Size);
                v.Size = size;
                v.CenterPoint = new Vector3(size / 2, 0);
                v.Brush = BrushFor(p);
                if (bit) { v.RotationAngleInDegrees = 0; v.Scale = Vector3.One; s.Turned[i] = 0; }
            }
            v.Offset = new Vector3(p.X, p.Y, 0);
            var alpha = p.Hidden ? 0 : p.Alpha;
            if (Math.Abs(alpha - s.Shown[i]) > 0.01f)
            {
                s.Shown[i] = alpha;
                v.Opacity = alpha;
            }
            if (p.Tint is ParticleField.DotTint or ParticleField.LumpTint) continue;
            if (rain)
            {
                var deg = MathF.Atan2(-p.Vx, Math.Max(1, p.Vy)) * 180 / MathF.PI;
                if (!(Math.Abs(deg - s.Turned[i]) < 0.5f)) { s.Turned[i] = deg; v.RotationAngleInDegrees = deg; }
            }
            else if (oval)
            {
                v.RotationAngleInDegrees = p.Angle;
                v.Scale = new Vector3(Math.Abs(p.Flip) < 0.08f ? 0.08f * Math.Sign(p.Flip == 0 ? 1 : p.Flip) : p.Flip, 1, 1);
            }
        }
    }


    private void UpdateObstacles()
    {
        var shapes = _shapes();
        var cards = new Dictionary<IntPtr, double>();
        foreach (var (h, r) in shapes) cards[h] = r;
        var mine = _screens.Select(x => x.Hwnd).ToHashSet();
        var all = new List<(IntPtr H, RECT R, ObstacleKind Kind, float Radius)>();
        var over = _running.Layer == "over";
        if (!over)
        {
            if (_running.CollideWidgets)
                foreach (var (hwnd, radiusDip) in shapes)
                {
                    if (radiusDip < 0 || !IsWindowVisible(hwnd) || IsIconic(hwnd) || !GetWindowRect(hwnd, out var r)) continue;
                    all.Add((hwnd, r, ObstacleKind.Card, Px(hwnd, radiusDip)));
                }
        }
        else
        {
            for (var h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2  ))
            {
                if (mine.Contains(h) || !IsWindowVisible(h) || IsIconic(h)) continue;
                if (cards.TryGetValue(h, out var radiusDip))
                {
                    if (radiusDip >= 0 && GetWindowRect(h, out var cr)) all.Add((h, cr, ObstacleKind.Card, Px(h, radiusDip)));
                    continue;
                }
                if (!IsAppWindow(h) || !FrameBounds(h, out var r)) continue;
                var mon = MonitorOf(r);
                var kind = IsZoomed(h) || r.T <= mon.T + 2 || (r.R - r.L >= mon.R - mon.L && r.B - r.T >= mon.B - mon.T)
                    ? ObstacleKind.Cover : ObstacleKind.Window;
                all.Add((h, r, kind, Win11 && kind == ObstacleKind.Window ? Px(h, 8) : 0));
            }
        }
        foreach (var s in _screens)
        {
            var list = new List<Obstacle>();
            foreach (var (h, r, kind, radius) in all)
            {
                if (r.R <= s.Monitor.L || r.L >= s.Monitor.R || r.B <= s.Monitor.T || r.T >= s.Monitor.B) continue;
                list.Add(new Obstacle(h.ToInt64(), r.L - s.Monitor.L, r.T - s.Monitor.T, r.R - r.L, r.B - r.T, radius, kind));
            }
            s.Field.SetObstacles(list);
        }
    }

    private static float Px(IntPtr hwnd, double dip)
    {
        var dpi = GetDpiForWindow(hwnd);
        return (float)(dip * (dpi > 0 ? dpi : 96) / 96.0);
    }

    private static readonly bool Win11 = Environment.OSVersion.Version.Build >= 22000;

    private RECT MonitorOf(RECT r)
    {
        foreach (var s in _screens)
            if (r.L + (r.R - r.L) / 2 >= s.Monitor.L && r.L + (r.R - r.L) / 2 < s.Monitor.R && r.T + 8 >= s.Monitor.T && r.T + 8 < s.Monitor.B) return s.Monitor;
        return _screens.Count > 0 ? _screens[0].Monitor : r;
    }

    private static bool IsAppWindow(IntPtr h)
    {
        var ex = GetWindowLongPtr(h, -20  );
        if ((ex & 0x80  ) != 0 && (ex & 0x40000  ) == 0) return false;
        if ((ex & 0x20  ) != 0) return false;
        if (DwmGetWindowAttribute(h, 14  , out int cloaked, 4) == 0 && cloaked != 0) return false;
        var cls = new System.Text.StringBuilder(64);
        GetClassName(h, cls, 64);
        return cls.ToString() is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW" or "Windows.UI.Core.CoreWindow" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland");
    }

    private static bool FrameBounds(IntPtr h, out RECT r)
    {
        if (DwmGetWindowAttribute(h, 9  , out r, Marshal.SizeOf<RECT>()) != 0 && !GetWindowRect(h, out r)) return false;
        return r.R - r.L > 40 && r.B - r.T > 20;
    }

    private void KeepUnderTaskbar()
    {
        var bar = FindWindow("Shell_TrayWnd", null);
        if (bar == IntPtr.Zero) return;
        foreach (var s in _screens)
            if (GetWindow(bar, 2  ) != s.Hwnd)
                SetWindowPos(s.Hwnd, bar, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }

    private void KeepAboveWidgets()
    {
        if (_screens.Count == 0) return;
        var widgets = _shapes().Select(x => x.Hwnd).ToHashSet();
        var mine = _screens.Select(s => s.Hwnd).ToHashSet();
        for (var h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2  ))
        {
            if (mine.Contains(h)) return;
            if (!widgets.Contains(h) || !IsWindowVisible(h)) continue;
            if ((GetWindowLongPtr(h, -20) & 0x8) != 0) continue;
            var above = GetWindow(h, 3  );
            foreach (var s in _screens)
                SetWindowPos(s.Hwnd, above == IntPtr.Zero ? IntPtr.Zero : above, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010  );
            return;
        }
    }

    }


    private static void EnsureDispatcherQueue()
    {
        if (Windows.System.DispatcherQueue.GetForCurrentThread() is not null) return;
        var options = new DispatcherQueueOptions { dwSize = Marshal.SizeOf<DispatcherQueueOptions>(), threadType = 2, apartmentType = 2 };
        Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out _));
    }

    [StructLayout(LayoutKind.Sequential)] private struct DispatcherQueueOptions { public int dwSize, threadType, apartmentType; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public uint cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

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

    private delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    private delegate bool MonitorEnumProc(IntPtr h, IntPtr dc, IntPtr rect, IntPtr data);

    [DllImport("CoreMessaging.dll")] private static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr controller);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr SetTimer(IntPtr h, nint id, uint ms, IntPtr proc);
    [DllImport("user32.dll")] private static extern bool KillTimer(IntPtr h, nint id);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFO mi);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr h, int type, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll")] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr h);
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS st);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT value, int size);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern IntPtr GetTopWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern long GetWindowLongPtr(IntPtr h, int index);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
}
