using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.InteropServices;
using Deskify.Core.Design;
using Deskify.Core.Input;
using Deskify.Core.Logging;
using Deskify.Core.Nimbus;
using Deskify.Core.Nimbus.Sensors;
using Deskify.Core.Settings;
using Deskify.Desktop;
using Deskify.Services;
using Microsoft.UI.Dispatching;

namespace Deskify.Nimbus;

public sealed class NimbusHost : IDisposable
{
    public const string ModuleId = "nimbus";
    private const string Src = "Nimbus";
    private const string HostClass = "DeskifyNimbusHost";
    private const uint WM_APP_RUN = 0x8001;
    private const int FullscreenTimer = 2, WallpaperTimer = 3;

    private readonly SettingsService _settings;
    private readonly WidgetServices _services;
    private readonly HotkeyService? _hotkeys;
    private readonly DispatcherQueue _ui;
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly Dictionary<string, PanelWindow> _panels = [];
    private readonly VolumeSource _volume = new();
    private DispatcherQueueTimer? _liveTimer;
    private Thread? _thread;
    private IntPtr _hostWnd;
    private WndProc? _proc;
    private WinEventProc? _fgProc;
    private IntPtr _fgHook;
    private bool _framing;
    private readonly Deskify.Services.RenderPacer _frames = new();
    private long _lastFrame;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private string _appliedJson = "";
    private NimbusSettings _cfg = new();
    private bool _hidden, _fullscreen, _editMode;
    private NimbusPalette _from = NimbusPalettes.Preset("obsidian"), _to = NimbusPalettes.Preset("obsidian");
    private double? _fadeStart;
    private List<(Argb Color, double Share)>? _wallGroups;
    private string _wallKey = "";
    private int _wallRequest;
    private bool _wallReading;
    private int _dumpCount;
    private bool _geocoding;
    private int _shownCount = -1;

    internal SensorHub Hub { get; } = new();
    internal IPanelCommands Commands { get; }
    internal NimbusLayout Layout { get; private set; } = new();
    internal LiveData Live { get; private set; } = LiveData.Empty;
    internal NimbusPalette Palette { get; private set; } = NimbusPalettes.Preset("obsidian");
    internal bool SystemAnimations { get; private set; } = true;
    internal double Time => _clock.Elapsed.TotalSeconds;

    public Action<string>? OpenPage { get; set; }
    public bool Running => _thread is not null;
    public int FpsSetting => Layout.Animations.Fps;

    public NimbusHost(SettingsService settings, WidgetServices services, HotkeyService? hotkeys)
    {
        _settings = settings;
        _services = services;
        _hotkeys = hotkeys;
        _ui = DispatcherQueue.GetForCurrentThread();
        Commands = new UiCommands(this);
    }


    public void Start()
    {
        _settings.Settled += OnSettingsChanged;
        ApplySettings();
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => _ui.TryEnqueue(ApplySettings);

    public void ApplySettings()
    {
        var cfg = _settings.GetModule<NimbusSettings>(ModuleId);
        cfg.EnsureLayouts();
        var json = System.Text.Json.JsonSerializer.Serialize(cfg, SettingsService.JsonOptions);
        if (json == _appliedJson) return;
        var layoutChanged = cfg.Active != _cfg.Active;
        _appliedJson = json;
        _cfg = cfg;
        if (!cfg.Enabled)
        {
            StopThread();
            return;
        }
        var starting = _thread is null;
        EnsureThread();
        RegisterHotkeys(cfg.Current.General);
        _services.Media.Start();
        StartLiveFeed();
        GeocodeIfNeeded(cfg);
        var layout = cfg.Current.Clone();
        Post(() => ApplyLayout(layout, layoutChanged, starting));
    }

    private void EnsureThread()
    {
        if (_thread is not null) return;
        var ready = new ManualResetEventSlim();
        _thread = new Thread(() => ThreadMain(ready)) { IsBackground = true, Name = "Nimbus panels" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait(3000);
        _volume.Changed += OnVolumeChanged;
        Log.Info(Src, "Panels started.");
    }

    private void StopThread()
    {
        _liveTimer?.Stop();
        _volume.Changed -= OnVolumeChanged;
        UnregisterHotkeys();
        if (_thread is null) return;
        Post(() =>
        {
            _wallRequest++;
            _wallReading = false;
            foreach (var p in _panels.Values) p.Dispose();
            _panels.Clear();
            Hub.Configure([], Layout.General);
            PostQuitMessage(0);
        });
        _thread.Join(2000);
        _thread = null;
        _hostWnd = IntPtr.Zero;
        Log.Info(Src, "Panels stopped.");
    }

    public void Dispose()
    {
        _settings.Settled -= OnSettingsChanged;
        StopThread();
        _frames.Dispose();
        Hub.Dispose();
        _volume.Dispose();
    }


    private void ThreadMain(ManualResetEventSlim ready)
    {
        try
        {
            _proc = HostProc;
            var hinst = GetModuleHandle(null);
            var wc = new WNDCLASSEX { cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), hInstance = hinst, lpszClassName = HostClass };
            RegisterClassEx(ref wc);
            _hostWnd = CreateWindowEx(0x80  , HostClass, "Deskify Nimbus", 0x80000000  , 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, hinst, IntPtr.Zero);
            _fgProc = (_, _, _, _, _, _, _) => CheckFullscreen();
            _fgHook = SetWinEventHook(3  , 3, IntPtr.Zero, _fgProc, 0, 0, 0  );
            SetTimer(_hostWnd, FullscreenTimer, 2000, IntPtr.Zero);
            SetTimer(_hostWnd, WallpaperTimer, 5_000, IntPtr.Zero);
            Hub.Changed += () => Post(OnData);
            ready.Set();
            _frames.RunLoop(SafeFrame);
        }
        catch (Exception ex) { Log.Error(Src, "Panel thread stopped.", ex); }
        finally
        {
            _frames.Stop();
            _framing = false;
            ready.Set();
            if (_fgHook != IntPtr.Zero) UnhookWinEvent(_fgHook);
            if (_hostWnd != IntPtr.Zero) DestroyWindow(_hostWnd);
        }
    }

    private IntPtr HostProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        try
        {
            switch (msg)
            {
                case WM_APP_RUN:
                    while (_queue.TryDequeue(out var a)) a();
                    return IntPtr.Zero;
                case 0x0113 when w == FullscreenTimer: CheckFullscreen(); return IntPtr.Zero;
                case 0x0113 when w == WallpaperTimer: RefreshWallpaper(force: false); return IntPtr.Zero;
                case 0x001A:
                    if (w == 0x0014  ) RefreshWallpaper(force: true);
                    SystemAnimations = ClientAnimations();
                    return IntPtr.Zero;
            }
        }
        catch (Exception ex) { Log.Error(Src, "Panel host message failed.", ex); }
        return DefWindowProc(h, msg, w, l);
    }

    private void Post(Action a)
    {
        _queue.Enqueue(a);
        if (_hostWnd != IntPtr.Zero) PostMessage(_hostWnd, WM_APP_RUN, IntPtr.Zero, IntPtr.Zero);
    }

    private void ApplyLayout(NimbusLayout layout, bool restartIntro, bool starting)
    {
        var previousTheme = Layout.Theme;
        Layout = layout;
        SystemAnimations = ClientAnimations();
        if (starting || previousTheme.Mode != layout.Theme.Mode || previousTheme.WallSource != layout.Theme.WallSource)
            RefreshWallpaper(force: true);
        SetPalette();
        var seen = new HashSet<string>();
        foreach (var pc in layout.Panels.Where(p => p.Enabled))
        {
            seen.Add(pc.Id);
            if (!_panels.TryGetValue(pc.Id, out var panel))
            {
                panel = new PanelWindow(this);
                _panels[pc.Id] = panel;
                panel.Apply(pc, true);
            }
            else panel.Apply(pc, restartIntro);
            panel.SetEdit(_editMode);
        }
        foreach (var id in _panels.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _panels[id].Dispose();
            _panels.Remove(id);
        }
        if (restartIntro || _panels.Count != _shownCount)
            Log.Info(Src, $"Layout '{layout.Name}': {_panels.Count} panel(s).");
        _shownCount = _panels.Count;
        var wanted = layout.Panels.Where(p => p.Enabled).SelectMany(p => p.Widgets).SelectMany(PanelItem.Needs).Distinct();
        Hub.Configure(wanted, layout.General);
        OnData();
    }

    private void OnData()
    {
        SyncVisibility();
        foreach (var p in _panels.Values) p.OnData();
        Wake();
    }

    private bool PanelShouldShow(NimbusPanel pc)
    {
        if (_hidden || (_fullscreen && pc.HideFullscreen)) return false;
        if (pc.Style == NimbusNames.Island && pc.IslandVisibility == "playing") return Live.Media is { Playing: true };
        return true;
    }

    private void SyncVisibility()
    {
        foreach (var p in _panels.Values)
        {
            var show = PanelShouldShow(p.Cfg) || _editMode;
            if (show != p.WantsShown || (show && !p.Visible)) p.FadeTo(show);
        }
    }

    internal void Wake()
    {
        if (_framing || _hostWnd == IntPtr.Zero) return;
        _framing = true;
        _lastFrame = _clock.ElapsedTicks;
        _frames.Start(Layout.Animations.Fps);
        Frame();
    }

    public int FramesDrawn => Volatile.Read(ref _framesDrawn);
    private int _framesDrawn;

    public double FrameMsTotal { get; private set; }

    private void SafeFrame()
    {
        var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        try { Frame(); }
        catch (Exception ex) { Log.Error(Src, "Panel frame failed.", ex); }
        FrameMsTotal += System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    }

    private void Frame()
    {
        var now = _clock.ElapsedTicks;
        var dt = (now - _lastFrame) / (double)System.Diagnostics.Stopwatch.Frequency;
        _lastFrame = now;
        var moving = false;
        if (_fadeStart is { } fadeStart)
        {
            var t = Math.Clamp((Time - fadeStart) / 0.7, 0, 1);
            Palette = t < 1 ? _from.Blend(_to, 1 - Math.Pow(1 - t, 3)) : _to;
            foreach (var p in _panels.Values) p.Ctx.Pal = Palette;
            moving = t < 1;
            if (!moving) _fadeStart = null;
        }
        foreach (var p in _panels.Values.ToList()) moving |= p.Tick(dt);
        Interlocked.Increment(ref _framesDrawn);
        if (!moving)
        {
            _frames.Stop();
            _framing = false;
        }
        else _frames.Next();
    }


    private void CheckFullscreen()
    {
        var fs = ForegroundIsFullscreen();
        if (fs == _fullscreen) return;
        _fullscreen = fs;
        SyncVisibility();
        Wake();
    }

    internal static bool ForegroundIsFullscreen()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        var cls = new System.Text.StringBuilder(64);
        GetClassName(hwnd, cls, 64);
        if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == Environment.ProcessId) return false;
        var style = GetWindowLongPtr(hwnd, -16  );
        if ((style & 0x00C00000  ) == 0x00C00000 || (style & 0x00040000  ) != 0) return false;
        if (!GetWindowRect(hwnd, out var r)) return false;
        var mon = MonitorFromWindow(hwnd, 2);
        var mi = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(mon, ref mi)) return false;
        var m = mi.rcMonitor;
        return r.L <= m.L && r.T <= m.T && r.R >= m.R && r.B >= m.B;
    }


    private void SetPalette()
    {
        var target = NimbusPalettes.Resolve(Layout.Theme, _wallGroups);
        var fade = Layout.Animations.ThemeFade && Layout.Animations.Enabled && SystemAnimations && _panels.Count > 0;
        if (target == _to && (fade || _fadeStart is null)) return;
        _from = Palette;
        _to = target;
        if (fade) { _fadeStart = Time; Wake(); }
        else
        {
            _fadeStart = null;
            Palette = target;
            foreach (var p in _panels.Values) p.Ctx.Pal = Palette;
            Wake();
        }
    }

    public string? WallSourceName { get; private set; }

    public IReadOnlyList<(Argb Color, double Share)>? WallColors => _wallGroups;

    public NimbusPalette TargetPalette => _to;

    public event Action? WallpaperRead;

    public void ReloadWallpaper() => Post(() => RefreshWallpaper(force: true));

    public void PlayIntro() => Post(() => { foreach (var p in _panels.Values) p.RestartIntro(); Wake(); });

    private void RefreshWallpaper(bool force)
    {
        if (Layout.Theme.Mode != NimbusNames.ThemeWallpaper)
        {
            _wallRequest++;
            _wallReading = false;
            return;
        }
        if (_wallReading && !force) return;

        var request = ++_wallRequest;
        _wallReading = true;
        var source = Layout.Theme.WallSource;
        var previousKey = _wallKey;
        _ = Task.Run(() =>
        {
            string? path = null, name = null;
            var key = "";
            List<(Argb Color, double Share)>? groups = null;
            try
            {
                if (source != "windows" && WallpaperEngine.RunningFolder() is { } we)
                {
                    var project = WallpaperEngine.CurrentProject(we);
                    path = project is null ? null : WallpaperEngine.Preview(project);
                    name = "Wallpaper Engine" + (project is null ? "" : " · " + WallpaperEngine.Title(project));
                }
                if (path is null)
                {
                    path = WallpaperSource.CurrentPath();
                    name = name is null ? "Windows wallpaper" : name + " (no preview, using Windows wallpaper)";
                }
                if (path is not null)
                {
                    key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
                    if (force || key != previousKey) groups = SampleWallpaper(path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Log.Warn(Src, "Wallpaper source could not be read.", ex);
            }
            Post(() =>
            {
                if (request != _wallRequest) return;
                _wallReading = false;
                if (!force && key == previousKey) return;
                if (groups is null && path is not null) return;

                WallSourceName = path is null ? "No wallpaper picture (solid color or slideshow?)" : name;
                _wallKey = key;
                _wallGroups = groups;
                SetPalette();
                _ui.TryEnqueue(() => WallpaperRead?.Invoke());
            });
        });
    }

    private static List<(Argb, double)>? SampleWallpaper(string path)
    {
        try
        {
            using var src = Image.FromFile(path);
            using var small = new Bitmap(56, 40);
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                g.DrawImage(src, 0, 0, 56, 40);
            }
            var pixels = new List<Argb>(56 * 40);
            for (int y = 0; y < small.Height; y++)
                for (int x = 0; x < small.Width; x++)
                {
                    var c = small.GetPixel(x, y);
                    pixels.Add(new Argb(255, c.R, c.G, c.B));
                }
            return NimbusPalettes.Clusters(pixels);
        }
        catch (Exception ex) when (ex is OutOfMemoryException or IOException or ArgumentException or ExternalException)
        {
            Log.Warn(Src, "Wallpaper colors could not be read.", ex);
            return null;
        }
    }


    private int _lastMediaVersion = -1;
    private bool _lastPlaying;
    private VolumeNow? _lastVolume;
    private string? _lastWeather;

    private void StartLiveFeed()
    {
        if (_liveTimer is null)
        {
            _liveTimer = _ui.CreateTimer();
            _liveTimer.Interval = TimeSpan.FromMilliseconds(500);
            _liveTimer.Tick += (_, _) => PushLive(volumeEvent: false);
        }
        _liveTimer.Start();
        PushLive(volumeEvent: false);
    }

    private void OnVolumeChanged() => _ui.TryEnqueue(() => PushLive(volumeEvent: true));

    private void PushLive(bool volumeEvent)
    {
        if (_thread is null) return;
        var m = _services.Media;
        var media = new MediaNow(m.Title, m.Artist, m.IsPlaying, m.Position, m.Duration, Environment.TickCount64, m.ThumbnailBytes, m.Version);
        var volume = _volume.Read();
        var weather = ReadWeather();
        var weatherKey = weather is null ? null : $"{weather.Temperature}|{weather.Code}|{weather.IsDay}";
        var trackChanged = m.Version != _lastMediaVersion && _lastMediaVersion >= 0 && m.Title.Length > 0;
        var playChanged = m.IsPlaying != _lastPlaying;
        var volumeChanged = volume != _lastVolume;
        if (m.Version == _lastMediaVersion && !playChanged && !volumeChanged && weatherKey == _lastWeather) return;
        var showVolume = volumeChanged && _lastVolume is not null && volumeEvent;
        _lastMediaVersion = m.Version;
        _lastPlaying = m.IsPlaying;
        _lastVolume = volume;
        _lastWeather = weatherKey;
        var live = new LiveData(media, volume, weather);
        Post(() =>
        {
            Live = live;
            OnData();
            if (trackChanged || (playChanged && media.Playing)) foreach (var p in _panels.Values) p.ShowActivity("media");
            if (showVolume) foreach (var p in _panels.Values) p.ShowActivity("volume");
        });
    }

    private WeatherNowInfo? ReadWeather()
    {
        var g = _cfg.Current.General;
        var module = _cfg.Current.Panels.Where(p => p.Enabled).SelectMany(p => p.Widgets).FirstOrDefault(w => w.Type == "weather");
        if (module is null || g.Latitude is null || g.Longitude is null) return null;
        var fahrenheit = module.Bool("fahrenheit");
        var report = _services.Weather.Get(new Core.Desktop.WidgetInstance { Latitude = g.Latitude, Longitude = g.Longitude, Fahrenheit = fahrenheit });
        if (report is null) return null;
        return new WeatherNowInfo(report.Now.Temperature, report.Now.Code, report.Now.IsDay, Core.Weather.OpenMeteo.Describe(report.Now.Code, report.Now.IsDay), fahrenheit);
    }

    private async void GeocodeIfNeeded(NimbusSettings cfg)
    {
        var g = cfg.Current.General;
        if (_geocoding || g.Latitude is not null || string.IsNullOrWhiteSpace(g.WeatherCity)) return;
        if (!cfg.Current.Panels.SelectMany(p => p.Widgets).Any(w => w.Type == "weather")) return;
        _geocoding = true;
        try
        {
            var places = await WeatherService.SearchAsync(g.WeatherCity.Trim());
            if (places.FirstOrDefault() is { } place)
                UpdateSettings(s =>
                {
                    var gen = s.Current.General;
                    (gen.PlaceName, gen.Latitude, gen.Longitude) = (place.Label, place.Latitude, place.Longitude);
                });
        }
        catch (Exception ex) { Log.Warn(Src, "Weather place lookup failed.", ex); }
        finally { _geocoding = false; }
    }

    private void UpdateSettings(Action<NimbusSettings> change)
    {
        var s = _settings.GetModule<NimbusSettings>(ModuleId);
        s.EnsureLayouts();
        change(s);
        _settings.SetModule(ModuleId, s);
    }


    internal void PanelMoved(NimbusPanel moved)
    {
        var (id, anchor, x, y, monitor) = (moved.Id, moved.Anchor, moved.X, moved.Y, moved.Monitor);
        _ui.TryEnqueue(() => UpdateSettings(s =>
        {
            if (s.Current.Panels.FirstOrDefault(p => p.Id == id) is { } p)
                (p.Anchor, p.X, p.Y, p.Monitor) = (anchor, x, y, monitor);
        }));
    }

    public void ToggleHidden() => Post(() => { _hidden = !_hidden; if (_hidden) _editMode = false; SyncEdit(); SyncVisibility(); Wake(); });

    public void ToggleEdit() => Post(() => { _editMode = !_editMode; if (_editMode) _hidden = false; SyncEdit(); SyncVisibility(); Wake(); });

    private void SyncEdit()
    {
        foreach (var p in _panels.Values) p.SetEdit(_editMode);
    }

    public void NextLayout() => _ui.TryEnqueue(() => UpdateSettings(s =>
    {
        var i = s.Layouts.FindIndex(l => l.Name == s.Active);
        s.Active = s.Layouts[(i + 1) % s.Layouts.Count].Name;
    }));

    public HashSet<string> HotkeysInUse { get; } = [];

    private void RegisterHotkeys(NimbusGeneral g)
    {
        if (_hotkeys is null) return;
        void Reg(string name, string text, Action act)
        {
            if (!Hotkey.TryParse(text, out var hk)) { _hotkeys.Unregister(name); return; }
            HotkeysInUse.Remove(text);
            if (_hotkeys.Register(name, hk, act) == HotkeyResult.InUse)
            {
                HotkeysInUse.Add(text);
                Log.Warn(Src, $"Shortcut {text} is used by another app; pick another one in Nimbus settings.");
            }
        }
        Reg("nimbus-toggle", g.HotkeyToggle, ToggleHidden);
        Reg("nimbus-edit", g.HotkeyEdit, ToggleEdit);
        Reg("nimbus-next", g.HotkeyNext, NextLayout);
    }

    private void UnregisterHotkeys()
    {
        foreach (var n in new[] { "nimbus-toggle", "nimbus-edit", "nimbus-next" }) _hotkeys?.Unregister(n);
    }

    private static readonly (string Key, string Label)[] StyleNames =
        [(NimbusNames.Segments, "Chips"), (NimbusNames.Bar, "Bar"), (NimbusNames.Island, "Island"), (NimbusNames.Overlay, "Game overlay")];

    internal void ShowMenu(PanelWindow panel, Point at)
    {
        var menu = CreatePopupMenu();
        Item(menu, 0x1  , 0, $"Nimbus · {_cfg.Active}");
        Item(menu, 0x800  , 0, null);

        var layouts = CreatePopupMenu();
        var names = _cfg.Layouts.Select(l => l.Name).ToList();
        for (int i = 0; i < names.Count; i++)
            Item(layouts, names[i] == _cfg.Active ? 0x8u  : 0, (uint)(100 + i), names[i]);
        Item(layouts, 0x800, 0, null);
        Item(layouts, 0, 6, $"Next	{Layout.General.HotkeyNext}");
        Item(layouts, 0, 7, "Save as a new layout");
        Sub(menu, layouts, "Layouts");

        var panels = CreatePopupMenu();
        var all = Layout.Panels.ToList();
        for (int i = 0; i < all.Count; i++)
            Item(panels, all[i].Enabled ? 0x8u : 0, (uint)(200 + i), $"{all[i].Name}  ·  {StyleNames.FirstOrDefault(x => x.Key == all[i].Style).Label}");
        Sub(menu, panels, "Panels");

        var styles = CreatePopupMenu();
        for (int i = 0; i < StyleNames.Length; i++) Item(styles, 0, (uint)(300 + i), StyleNames[i].Label);
        Sub(menu, styles, "Style of all panels");

        var colors = CreatePopupMenu();
        var theme = Layout.Theme;
        Item(colors, theme.Mode == NimbusNames.ThemeWallpaper ? 0x8u : 0, 8, "From the wallpaper");
        Item(colors, 0x800, 0, null);
        var presets = NimbusPalettes.Presets;
        for (int i = 0; i < presets.Count; i++)
            Item(colors, theme.Mode == "preset" && theme.Preset == presets[i].Key ? 0x8u : 0, (uint)(400 + i), presets[i].Name);
        Sub(menu, colors, "Colors");

        Item(menu, 0x800, 0, null);
        Item(menu, _editMode ? 0x8u : 0, 1, $"Move panels with the mouse	{Layout.General.HotkeyEdit}");
        var islands = all.Where(p => p.Style == NimbusNames.Island).ToList();
        for (int i = 0; i < islands.Count; i++)
            Item(menu, islands[i].IslandPinned ? 0x8u : 0, (uint)(500 + i), $"Keep open · {islands[i].Name}");
        Item(menu, 0, 3, $"Hide panels	{Layout.General.HotkeyToggle}");
        Item(menu, 0x800, 0, null);
        Item(menu, 0, 4, "Nimbus settings…");
        Item(menu, 0, 5, "Turn panels off");
        SetForegroundWindow(_hostWnd);
        var cmd = TrackPopupMenuEx(menu, 0x0100  | 0x0002  , at.X, at.Y, _hostWnd, IntPtr.Zero);
        DestroyMenu(menu);

        void Change(Action<NimbusSettings> change) => _ui.TryEnqueue(() => UpdateSettings(change));
        switch (cmd)
        {
            case >= 500 when cmd - 500 < islands.Count:
                var islandId = islands[(int)cmd - 500].Id;
                Change(s => { if (s.Current.Panels.FirstOrDefault(p => p.Id == islandId) is { } p) p.IslandPinned = !p.IslandPinned; });
                break;
            case >= 400 when cmd - 400 < presets.Count:
                var key = presets[(int)cmd - 400].Key;
                Change(s => { s.Current.Theme.Mode = "preset"; s.Current.Theme.Preset = key; });
                break;
            case >= 300 when cmd - 300 < StyleNames.Length:
                var style = StyleNames[(int)cmd - 300].Key;
                Change(s => { foreach (var p in s.Current.Panels) p.Style = style; });
                break;
            case >= 200 when cmd - 200 < all.Count:
                var panelId = all[(int)cmd - 200].Id;
                Change(s => { if (s.Current.Panels.FirstOrDefault(p => p.Id == panelId) is { } p) p.Enabled = !p.Enabled; });
                break;
            case >= 100 when cmd - 100 < names.Count:
                var name = names[(int)cmd - 100];
                Change(s => s.Active = name);
                break;
            case 1: ToggleEdit(); break;
            case 3: ToggleHidden(); break;
            case 4: _ui.TryEnqueue(() => OpenPage?.Invoke("nimbus/panels")); break;
            case 5: Change(s => s.Enabled = false); break;
            case 6: NextLayout(); break;
            case 7: Change(SaveAsNew); break;
            case 8: Change(s => s.Current.Theme.Mode = NimbusNames.ThemeWallpaper); break;
        }
    }

    public static void SaveAsNew(NimbusSettings s)
    {
        var name = UniqueName(s, s.Current.Name + " copy");
        var copy = s.Current.Clone(name);
        foreach (var p in copy.Panels) p.Id = NimbusDefaults.NewId();
        s.Layouts.Add(copy);
        s.Active = name;
    }

    public static string UniqueName(NimbusSettings s, string name)
    {
        var n = name;
        for (int i = 2; s.Layouts.Any(l => l.Name == n); i++) n = $"{name} {i}";
        return n;
    }

    internal int DumpFrame(string id) => _dumpCount < 3000 ? _dumpCount++ : -1;

    private sealed class UiCommands(NimbusHost host) : IPanelCommands
    {
        public void Media(string action) => host._ui.TryEnqueue(() => _ = action switch
        {
            "next" => host._services.Media.NextAsync(),
            "prev" => host._services.Media.PreviousAsync(),
            _ => host._services.Media.TogglePlayPauseAsync(),
        });

        public void ToggleMute() => host._ui.TryEnqueue(() =>
        {
            host._volume.ToggleMute();
            host.PushLive(volumeEvent: true);
        });

        public void Launch(string command) => host._ui.TryEnqueue(() =>
        {
            try
            {
                if (command is "" or "desktop") Keys.ShowDesktop();
                else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(command) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
            {
                Log.Warn(Src, $"Could not open '{command}'.", ex);
            }
        });
    }

    private static bool ClientAnimations() => !SystemParametersInfo(0x1042  , 0, out var on, 0) || on;


    private delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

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

    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public uint cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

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
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern long GetWindowLongPtr(IntPtr h, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, System.Text.StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFO mi);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, uint flags, nuint id, string? text);
    private static void Item(IntPtr menu, uint flags, uint id, string? text) => AppendMenu(menu, flags, id, text);
    private static void Sub(IntPtr menu, IntPtr sub, string text) => AppendMenu(menu, 0x10  , (nuint)(nint)sub, text);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr h, IntPtr tpm);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint param, [MarshalAs(UnmanagedType.Bool)] out bool value, uint winIni);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
