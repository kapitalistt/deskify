using System.Text.Json;
using Deskify.Core.Battery;
using Deskify.Core.Battery.Providers;
using Deskify.Core.Design;
using Deskify.Core.Logging;
using Deskify.Core.Settings;
using Deskify.Desktop;
using Microsoft.UI.Dispatching;
using Windows.Graphics;

namespace Deskify.Battery;

public sealed class BatteryHub : IDisposable
{
    private const string Src = "Battery";
    private readonly SettingsService _settings;
    private readonly Action<string, string> _notify;
    private readonly DispatcherQueue _ui;
    private readonly BatteryMonitor _monitor;
    private readonly LowBatteryAlerts _alerts = new();
    private readonly HoverIntent _intent = new();
    private readonly BatteryHistory _history = BatteryHistory.Load();
    private readonly DispatcherQueueTimer _intentTimer, _guard;
    private BatteryPillWindow? _pill;
    private BatteryTaskbarStrip? _strip;
    private BatteryPanelWindow? _panel;
    private DesktopWatcher? _desktop;
    private PillZone _pillZone, _panelZone;
    private string _applied = "";
    private BatteryHubSettings _s = new();
    private int _refreshSeconds;
    private bool _sample, _hiddenForFullscreen, _moveMode, _panelAbove = true;

    public BatteryHub(SettingsService settings, Action<string, string> notify)
    {
        _settings = settings;
        _notify = notify;
        _ui = DispatcherQueue.GetForCurrentThread();
        _monitor = new BatteryMonitor((IBatteryProvider[])
        [
            new LogitechHidppProvider(),
            new WindowsBluetoothProvider(),
            new BleBatteryServiceProvider(),
            new SystemBatteryProvider(),
            new SampleBatteryProvider(() => _s.SampleDevices),
        ]);
        _monitor.Changed += (_, _) => _ui.TryEnqueue(OnDevices);
        _intentTimer = _ui.CreateTimer();
        _intentTimer.Interval = TimeSpan.FromMilliseconds(40);
        _intentTimer.Tick += (_, _) => { Act(_intent.Tick(DateTime.Now)); if (_intent.NextDeadline is null) _intentTimer.Stop(); };
        _guard = _ui.CreateTimer();
        _guard.Interval = TimeSpan.FromMilliseconds(250);
        _guard.Tick += (_, _) => Guard();
    }

    public BatteryHubSettings Current => _settings.GetModule<BatteryHubSettings>(BatteryHubSettings.ModuleId).Normalize();
    public IReadOnlyList<BatteryDevice> Devices => _monitor.Devices;
    public DateTime? LastRefresh => _monitor.LastRefresh;
    public IReadOnlyList<string> Sources => _monitor.ProviderNames;
    public event EventHandler? DevicesChanged;

    public void Update(Action<BatteryHubSettings> change)
    {
        var s = Current;
        change(s);
        _settings.SetModule(BatteryHubSettings.ModuleId, s.Normalize());
    }

    public void Refresh() => _ = _monitor.RefreshAsync();

    public bool MoveMode
    {
        get => _moveMode;
        set
        {
            _moveMode = value && _s.Placement != PillPlacement.Taskbar;
            if (_moveMode) Act(_intent.Dismiss());
            _pill?.SetMoveMode(_moveMode);
        }
    }

    public void Start()
    {
        _settings.Settled += (_, _) => _ui.TryEnqueue(Sync);
        Sync();
    }

    private void Sync()
    {
        var s = _s = Current;
        var style = s.Style ?? _settings.Current.Appearance.WidgetStyle;
        var key = JsonSerializer.Serialize(s) + JsonSerializer.Serialize(style);
        if (key == _applied) return;
        _applied = key;

        if (!s.Enabled) { Shutdown(); return; }
        _intent.Configure(s.Trigger, s.HoverDelayMs, s.CloseDelayMs);
        if (_panel is null)
        {
            _panel = new BatteryPanelWindow();
            _panel.PointerInside += (_, inside) => { _panelZone = inside ? PillZone.Panel : PillZone.None; Pointer(); };
            _panel.RefreshRequested += (_, _) => Refresh();
            _panel.Deactivated += (_, _) => { if (_intent.Trigger == ExpandTrigger.ArrowClick) Act(_intent.Dismiss()); };
            _guard.Start();
        }

        if (s.Placement == PillPlacement.Taskbar)
        {
            ClosePill();
            if (_strip is null)
            {
                _strip = new BatteryTaskbarStrip();
                _strip.Pointer += z => _ui.TryEnqueue(() => { _pillZone = z; Pointer(); });
                _strip.Clicked += () => _ui.TryEnqueue(() => Act(_intent.Click(DateTime.Now)));
                _strip.SettingsRequested += () => _ui.TryEnqueue(() => OpenSettings?.Invoke());
                _strip.RefreshRequested += () => _ui.TryEnqueue(Refresh);
                Log.Info(Src, "Battery widget added to the taskbar.");
            }
        }
        else
        {
            CloseStrip();
            if (_pill is null)
            {
                _pill = new BatteryPillWindow();
                _pill.ZoneChanged += (_, z) => { _pillZone = z; Pointer(); };
                _pill.ArrowClicked += (_, _) => { if (!_moveMode) Act(_intent.Click(DateTime.Now)); };
                _pill.Moved += (_, p) => Update(x => { x.X = p.X; x.Y = p.Y; });
                _desktop = new DesktopWatcher(h => h == _pill?.Hwnd || h == _panel?.Hwnd);
                _desktop.Changed += (_, front) => { if (_pill is not null && _s.Placement == PillPlacement.Desktop) DesktopNative.SetRaised(_pill.Hwnd, front); };
                Log.Info(Src, "Battery pill started.");
            }
        }
        if (s.Placement == PillPlacement.Taskbar) _moveMode = false;

        if (_refreshSeconds != s.RefreshSeconds || _sample != s.SampleDevices)
        {
            _refreshSeconds = s.RefreshSeconds;
            _sample = s.SampleDevices;
            _monitor.Start(TimeSpan.FromSeconds(s.RefreshSeconds));
        }
        Render();
    }

    public Action? OpenSettings { get; set; }

    private void ClosePill()
    {
        _desktop?.Dispose();
        _desktop = null;
        if (_pill is not null) { DesktopNative.Forget(_pill.Hwnd); _pill.Close(); }
        _pill = null;
        _moveMode = false;
    }

    private void CloseStrip()
    {
        _strip?.Dispose();
        _strip = null;
    }

    private void Shutdown()
    {
        _monitor.Stop();
        _refreshSeconds = 0;
        _guard.Stop();
        _intentTimer.Stop();
        _intent.Dismiss();
        ClosePill();
        CloseStrip();
        _panel?.Close();
        _panel = null;
        _pillZone = _panelZone = PillZone.None;
    }

    private void OnDevices()
    {
        var s = _s;
        if (_history.Record(_monitor.Devices.Where(d => !d.Id.StartsWith("sample:", StringComparison.Ordinal)), DateTime.Now)) _history.Save();
        if (s.NotifyLow)
            foreach (var d in _alerts.Check(s.Visible(_monitor.Devices), s.LowThreshold))
            {
                Log.Info(Src, $"Low battery: {d.Name} {d.Level}%.");
                _notify($"{s.DisplayName(d)} battery is low", $"{d.Level}% left. Time to charge it.");
            }
        Render();
        DevicesChanged?.Invoke(this, EventArgs.Empty);
    }

    private SurfaceStyle Style(BatteryHubSettings s) => s.Style ?? _settings.Current.Appearance.WidgetStyle;

    private void Render()
    {
        if (_panel is null) return;
        var s = _s;
        var left = TimeLeft();
        _strip?.Update(new StripContent(s.ForPill(_monitor.Devices), s, _intent.IsOpen, left));
        if (_pill is not null)
        {
            _pill.Render(s.ForPill(_monitor.Devices), s, Style(s), _intent.IsOpen, _panelAbove);
            _pill.SetMoveMode(_moveMode);
            Place(s);
        }
        if (_intent.IsOpen) _panel.Render(s.Visible(_monitor.Devices), s, Style(s), left);
    }

    public IReadOnlyDictionary<string, TimeSpan> TimeLeft()
    {
        var now = DateTime.Now;
        var left = new Dictionary<string, TimeSpan>();
        foreach (var d in _monitor.Devices)
            if (d.Connected && d.State != ChargeState.Full && _history.Estimate(d.Id, now) is { } t) left[d.Id] = t;
        return left;
    }


    private void Place(BatteryHubSettings s)
    {
        if (_pill is null) return;
        var size = _pill.AppWindow.Size;
        var area = Microsoft.UI.Windowing.DisplayArea.Primary.WorkArea;
        var margin = (int)(16 * _pill.DpiScale);
        var x = s.X ?? area.X + area.Width - size.Width - margin;
        var y = s.Y ?? area.Y + area.Height - size.Height - margin;
        var on = Microsoft.UI.Windowing.DisplayArea.GetFromPoint(new PointInt32(x + size.Width / 2, y + size.Height / 2), Microsoft.UI.Windowing.DisplayAreaFallback.Nearest).WorkArea;
        x = Math.Clamp(x, on.X, on.X + on.Width - size.Width);
        y = Math.Clamp(y, on.Y, on.Y + on.Height - size.Height);
        _panelAbove = y + size.Height / 2 > on.Y + on.Height / 2;
        var pos = _pill.AppWindow.Position;
        if (pos.X != x || pos.Y != y) _pill.MoveTo(x, y);
        if (!_pill.AppWindow.IsVisible && !_hiddenForFullscreen) _pill.AppWindow.Show(false);
        DesktopNative.SetAlwaysOnTop(_pill.Hwnd, s.Placement == PillPlacement.Floating);
    }

    private void Guard()
    {
        if (_panel is null) return;
        var s = _s;
        var cursor = BatteryNative.Cursor();
        if (_panelZone != PillZone.None && (!_panel.AppWindow.IsVisible || !BatteryNative.Contains(_panel.ScreenBounds, cursor))) { _panelZone = PillZone.None; Pointer(); }
        if (_pill is null) return;

        var fullscreen = s.Placement == PillPlacement.Floating && BatteryNative.FullscreenApp();
        if (fullscreen != _hiddenForFullscreen)
        {
            _hiddenForFullscreen = fullscreen;
            if (fullscreen) { Act(_intent.Dismiss()); _pill.AppWindow.Hide(); }
            else _pill.AppWindow.Show(false);
        }
        if (fullscreen) return;
        Place(s);
        if (_pillZone != PillZone.None && !BatteryNative.Contains(_pill.ScreenBounds, cursor)) { _pillZone = PillZone.None; Pointer(); }
    }


    private void Pointer()
    {
        if (_moveMode) return;
        var zone = _panelZone != PillZone.None ? PillZone.Panel : _pillZone;
        Act(_intent.PointerAt(zone, DateTime.Now));
        if (_intent.NextDeadline is not null) _intentTimer.Start();
    }

    private void Act(PanelAction action)
    {
        if (_panel is null) return;
        var s = _s;
        switch (action)
        {
            case PanelAction.Open:
                _panel.Render(s.Visible(_monitor.Devices), s, Style(s), TimeLeft());
                RectInt32 anchor;
                bool above;
                if (_strip is not null)
                {
                    var c = BatteryNative.Cursor();
                    anchor = _strip.Bounds ?? new RectInt32(c.X, c.Y, 1, 1);
                    var screen = Microsoft.UI.Windowing.DisplayArea.GetFromPoint(new PointInt32(anchor.X, anchor.Y), Microsoft.UI.Windowing.DisplayAreaFallback.Nearest).OuterBounds;
                    above = anchor.Y + anchor.Height / 2 > screen.Y + screen.Height / 2;
                }
                else if (_pill is not null) { anchor = _pill.ScreenBounds; above = _panelAbove; }
                else return;
                _panel.ShowNear(anchor, above, activate: _intent.Trigger == ExpandTrigger.ArrowClick);
                DesktopNative.SetAlwaysOnTop(_panel.Hwnd, true);
                Render();
                break;
            case PanelAction.Close:
                _panel.AppWindow.Hide();
                _panelZone = PillZone.None;
                Render();
                break;
        }
    }

    public void Dispose()
    {
        Shutdown();
        _monitor.Dispose();
    }
}
