using System.Text.Json;
using Deskify.Core.Desktop;
using Deskify.Core.Logging;
using Deskify.Core.Settings;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace Deskify.Desktop;

public sealed class WidgetHost
{
    private readonly SettingsService _settings;
    private readonly Dictionary<string, WidgetWindow> _windows = [];
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly WidgetServices _services;
    public WidgetServices Services => _services;
    private string _lastJson = "";
    private bool _saving;

    public WidgetHost(SettingsService settings)
    {
        _settings = settings;
        _services = new WidgetServices { Save = SaveInstance };
        _tick.Tick += (_, _) => Tick();
    }

    public DesktopSettings Current => _settings.GetModule<DesktopSettings>(DesktopSettings.ModuleId);

    private DesktopWatcher? _desktop;
    private EditBar? _editBar;

    public bool EditMode { get; private set; }
    public event EventHandler? EditModeChanged;
    public Action? OpenWidgetsPage { get; set; }

    public void SetEditMode(bool on)
    {
        if (EditMode == on) return;
        EditMode = on;
        var snap = Current.SnapGrid;
        foreach (var w in _windows.Values)
        {
            w.SetEditMode(on, snap);
            DesktopNative.SetRaised(w.Hwnd, on || _desktop?.DesktopInFront == true);
        }
        if (on)
        {
            _editBar ??= new EditBar(() => SetEditMode(false), () => OpenWidgetsPage?.Invoke());
            _editBar.AppWindow.Show(activateWindow: false);
        }
        else _editBar?.AppWindow.Hide();
        EditModeChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Start()
    {
        _desktop = new DesktopWatcher(h => _windows.Values.Any(w => w.Hwnd == h));
        _desktop.Changed += (_, front) =>
        {
            foreach (var w in _windows.Values) DesktopNative.SetRaised(w.Hwnd, front || EditMode);
        };
        var ui = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _settings.Settled += (_, _) => ui.TryEnqueue(Sync);
        Sync();
        _tick.Start();
    }

    public void Stop()
    {
        _tick.Stop();
        try { _editBar?.Close(); } catch { }
        _desktop?.Dispose();
        _desktop = null;
        foreach (var w in _windows.Values) Close(w);
        _windows.Clear();
    }

    public void Update(Action<DesktopSettings> change)
    {
        var d = Current;
        change(d);
        _settings.SetModule(DesktopSettings.ModuleId, d);
    }

    private void SaveInstance(WidgetInstance changed)
    {
        _saving = true;
        try
        {
            Update(d =>
            {
                var i = d.Widgets.FindIndex(x => x.Id == changed.Id);
                if (i >= 0) d.Widgets[i] = changed;
            });
        }
        finally { _saving = false; }
    }

    public void Sync()
    {
        var d = Current;
        var style = _settings.Current.Appearance.WidgetStyle;
        var json = JsonSerializer.Serialize(d, SettingsService.JsonOptions) + JsonSerializer.Serialize(style, SettingsService.JsonOptions);
        if (json == _lastJson) return;
        _lastJson = json;

        var wanted = d.Widgets.Where(w => w.Visible).ToDictionary(w => w.Id);
        foreach (var id in _windows.Keys.Where(id => !wanted.ContainsKey(id)).ToList())
        {
            Close(_windows[id]);
            _windows.Remove(id);
        }

        var placed = 0;
        foreach (var w in wanted.Values)
        {
            try
            {
                if (!_windows.TryGetValue(w.Id, out var win))
                {
                    win = new WidgetWindow(w, WidgetBody.Create(w, _services));
                    win.Moved += (_, p) => SaveInstance(Clone(win.Instance, i => { i.X = p.X; i.Y = p.Y; }));
                    win.Resized += (_, size) => SaveInstance(Clone(win.Instance, i => { i.Size = size; i.X = win.AppWindow.Position.X; i.Y = win.AppWindow.Position.Y; }));
                    _windows[w.Id] = win;
                    win.Update(w, style);
                    Place(win, w, placed);
                    win.ShowOnDesktop();
                    if (_desktop?.DesktopInFront == true || EditMode) DesktopNative.SetRaised(win.Hwnd, true);
                    if (w.Kind == WidgetKind.SystemMonitor) _services.Stats.Sample();
                    if (w.Kind == WidgetKind.Music) _services.Media.Start();
                }
                else if (!_saving)
                {
                    var newBody = NeedsNewBody(win.Instance, w) ? WidgetBody.Create(w, _services) : null;
                    win.Update(w, style, newBody);
                    if (w.X is { } x && w.Y is { } y && (win.AppWindow.Position.X != x || win.AppWindow.Position.Y != y)) win.MoveTo(x, y);
                }
                win.SetEditMode(EditMode, d.SnapGrid);
                DesktopNative.SetAlwaysOnTop(win.Hwnd, w.OnTop);
                placed++;
            }
            catch (Exception ex) { Log.Error("Widgets", $"Widget {w.Kind} failed.", ex); }
        }
        PublishShapes();
    }

    public IReadOnlyList<(IntPtr Hwnd, double RadiusDip)> Shapes => Volatile.Read(ref _shapes);
    private IReadOnlyList<(IntPtr Hwnd, double RadiusDip)> _shapes = [];

    private void PublishShapes() =>
        Volatile.Write(ref _shapes, _windows.Values.Select(w => (w.Hwnd, w.CardRadiusDip)).ToArray());

    private static bool NeedsNewBody(WidgetInstance a, WidgetInstance b) =>
        a.Kind != b.Kind || a.Use24Hour != b.Use24Hour || a.ShowSeconds != b.ShowSeconds || a.CountdownTitle != b.CountdownTitle
        || a.CountdownTarget != b.CountdownTarget || a.FocusMinutes != b.FocusMinutes || a.BreakMinutes != b.BreakMinutes
        || a.ShowDate != b.ShowDate || a.ShowFooter != b.ShowFooter || a.CountdownSeconds != b.CountdownSeconds || a.ShowTitle != b.ShowTitle
        || a.IconSize != b.IconSize || !a.Apps.SequenceEqual(b.Apps) || a.MusicStyle != b.MusicStyle
        || a.Variant != b.Variant || a.PlaceName != b.PlaceName || a.Latitude != b.Latitude || a.Longitude != b.Longitude || a.Fahrenheit != b.Fahrenheit;

    private static WidgetInstance Clone(WidgetInstance w, Action<WidgetInstance> change)
    {
        var c = JsonSerializer.Deserialize<WidgetInstance>(JsonSerializer.Serialize(w, SettingsService.JsonOptions), SettingsService.JsonOptions)!;
        change(c);
        return c;
    }

    private void Place(WidgetWindow win, WidgetInstance w, int index)
    {
        var size = win.AppWindow.Size;
        if (w.X is { } x && w.Y is { } y)
        {
            var area = DisplayArea.GetFromPoint(new Windows.Graphics.PointInt32(x, y), DisplayAreaFallback.Nearest).WorkArea;
            win.MoveTo(Math.Clamp(x, area.X, area.X + area.Width - size.Width), Math.Clamp(y, area.Y, area.Y + area.Height - size.Height));
            return;
        }
        var spot = FreeSpot(size.Width, size.Height, _windows.Values.Where(o => o != win)
            .Select(o => new Windows.Graphics.RectInt32(o.AppWindow.Position.X, o.AppWindow.Position.Y, o.AppWindow.Size.Width, o.AppWindow.Size.Height)).ToList());
        win.MoveTo(spot.X, spot.Y);
        SaveInstance(Clone(w, i => { i.X = spot.X; i.Y = spot.Y; }));
    }

    internal static Windows.Graphics.PointInt32 FreeSpot(int width, int height, IReadOnlyList<Windows.Graphics.RectInt32> taken)
    {
        var area = DisplayArea.Primary.WorkArea;
        const int margin = 32, gap = 16, step = 16;
        bool Free(int x, int y) => taken.All(r => x + width + gap <= r.X || r.X + r.Width + gap <= x || y + height + gap <= r.Y || r.Y + r.Height + gap <= y);
        for (var x = area.X + area.Width - margin - width; x >= area.X + margin; x -= step)
            for (var y = area.Y + margin; y + height <= area.Y + area.Height - margin; y += step)
                if (Free(x, y)) return new(x, y);
        return new(area.X + area.Width - margin - width, area.Y + margin);
    }

    private void Tick()
    {
        if (_windows.Count == 0) return;
        if (_windows.Values.Any(w => w.Instance.Kind == WidgetKind.SystemMonitor)) _services.Stats.Sample();
        var now = DateTime.Now;
        foreach (var w in _windows.Values)
        {
            try { w.Body.Tick(now); }
            catch (Exception ex) { Log.Debug("Widgets", $"Tick failed: {ex.Message}"); }
        }
    }

    private static void Close(WidgetWindow w)
    {
        DesktopNative.Forget(w.Hwnd);
        try { w.Body.Dispose(); w.Close(); } catch { }
    }
}
