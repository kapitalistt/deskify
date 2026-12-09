using System.Runtime.InteropServices;
using Deskify.Core.Battery;
using Deskify.Core.Design;
using Deskify.Design.Surfaces;
using Deskify.Desktop;
using Deskify.Shell;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace Deskify.Battery;

internal static class BatteryVisuals
{
    public static string GlyphOf(DeviceKind k) => k switch
    {
        DeviceKind.Headset => "",
        DeviceKind.Headphones => "",
        DeviceKind.Mouse => "",
        DeviceKind.Keyboard => "",
        DeviceKind.Controller => "",
        DeviceKind.Phone => "",
        DeviceKind.Speaker => "",
        DeviceKind.Pen => "",
        DeviceKind.Computer => "",
        _ => "",
    };

    public static SolidColorBrush LevelBrush(BatteryDevice d, BatteryHubSettings s, SurfaceBrushes b)
    {
        if (d.State == ChargeState.Charging) return new SolidColorBrush(SurfaceBrushes.ToColor(s.ChargingColor));
        if (d.IsLow(s.LowThreshold)) return new SolidColorBrush(SurfaceBrushes.ToColor(s.LowColor));
        return s.LevelColor is { } c && ColorUtil.TryParse(c, out _) ? new SolidColorBrush(SurfaceBrushes.ToColor(c)) : b.Highlight;
    }

    public static string Percent(BatteryDevice d) => d.Level is { } l ? $"{l}%" : "–";

    public static string StateText(BatteryDevice d)
    {
        if (!d.Connected)
        {
            var ago = DateTime.Now - d.UpdatedAt;
            var when = ago.TotalMinutes < 1 ? "just now" : ago.TotalHours < 1 ? $"{(int)ago.TotalMinutes} min ago" : ago.TotalDays < 1 ? $"{(int)ago.TotalHours} h ago" : $"{(int)ago.TotalDays} d ago";
            return $"Disconnected · seen {when}";
        }
        return d.State switch
        {
            ChargeState.Charging => "Charging",
            ChargeState.Full => "Full",
            ChargeState.Discharging => "On battery",
            _ => "Connected",
        };
    }
}

public abstract partial class BatterySurfaceWindow : Window
{
    protected readonly SurfacePresenter Surface = new();
    protected readonly Grid Root = new() { Background = new SolidColorBrush(Colors.Transparent) };
    public IntPtr Hwnd { get; }

    protected BatterySurfaceWindow(string title)
    {
        Title = title;
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.SetBorderAndTitleBar(false, false);
            p.IsResizable = p.IsMaximizable = p.IsMinimizable = false;
        }
        AppWindow.IsShownInSwitchers = false;
        ExtendsContentIntoTitleBar = true;
        DesktopNative.MakeBorderlessTransparent(Hwnd);
        SystemBackdrop = new TransparentBackdrop();
        Root.Children.Add(Surface);
        Content = Root;
    }

    public double DpiScale => Native.GetDpiForWindow(Hwnd) / 96.0;

    protected void ApplyStyle(SurfaceStyle style, double width, double height, double padding)
    {
        var s = style.Clone();
        s.Shadow = false;
        var blurred = s.Material == SurfaceMaterial.Blurred;
        if (blurred)
        {
            if (SystemBackdrop is not GlassBackdrop g || Math.Abs(g.Transparency - (1 - s.BackgroundOpacity)) > 0.001)
                SystemBackdrop = new GlassBackdrop { IsDark = true, Transparency = Math.Clamp(1 - s.BackgroundOpacity, 0, 1) };
            s.BackgroundOpacity = Math.Min(s.BackgroundOpacity, 0.25);
            s.Material = SurfaceMaterial.Tinted;
        }
        else if (SystemBackdrop is not TransparentBackdrop)
        {
            SystemBackdrop = new TransparentBackdrop();
            DesktopNative.ClearRegion(Hwnd);
        }
        Surface.BaseWidth = width;
        Surface.BaseHeight = height;
        Surface.BasePadding = padding;
        Surface.SurfaceStyle = s;
        var px = DpiScale * s.Scale;
        int w = (int)Math.Ceiling(width * px), h = (int)Math.Ceiling(height * px);
        AppWindow.ResizeClient(new SizeInt32(w, h));
        if (blurred) DesktopNative.SetRoundedRegion(Hwnd, w, h, (int)(s.CornerRadius * px));
    }

    public RectInt32 ScreenBounds => new(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
}

public sealed partial class BatteryPillWindow : BatterySurfaceWindow
{
    private const double Height = 36;
    private PillZone _zone;
    private bool _moving;
    private readonly DispatcherTimer _moveSettle = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private bool _programmaticMove;

    public event EventHandler<PillZone>? ZoneChanged;
    public event EventHandler? ArrowClicked;
    public event EventHandler<PointInt32>? Moved;

    public BatteryPillWindow() : base("Deskify battery")
    {
        Root.PointerMoved += (_, _) => SetZone(PillZone.Arrow);
        Root.PointerEntered += (_, _) => SetZone(PillZone.Arrow);
        Root.PointerExited += (_, _) => SetZone(PillZone.None);
        DesktopNative.PinToBottom(Hwnd);
        _moveSettle.Tick += (_, _) => { _moveSettle.Stop(); Moved?.Invoke(this, AppWindow.Position); };
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidPositionChange && _moving && !_programmaticMove) { _moveSettle.Stop(); _moveSettle.Start(); }
        };
    }

    private void SetZone(PillZone z)
    {
        if (z == _zone) return;
        _zone = z;
        ZoneChanged?.Invoke(this, z);
    }

    public void Render(IReadOnlyList<BatteryDevice> devices, BatteryHubSettings s, SurfaceStyle style, bool open, bool panelAbove)
    {
        var b = SurfaceBrushes.From(style);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) };
        double width = 14;
        if (devices.Count == 0)
        {
            row.Children.Add(new FontIcon { Glyph = BatteryVisuals.GlyphOf(DeviceKind.Mouse), FontSize = 15, Opacity = 0.55 });
            width += 18;
        }
        foreach (var d in devices)
        {
            var color = BatteryVisuals.LevelBrush(d, s, b);
            var icon = new Grid { Width = 18, Height = 22 };
            icon.Children.Add(new FontIcon { Glyph = BatteryVisuals.GlyphOf(d.Kind), FontSize = 15, VerticalAlignment = VerticalAlignment.Top });
            var track = new Grid { Height = 3, VerticalAlignment = VerticalAlignment.Bottom };
            track.Children.Add(new Border { Background = b.Subtle, CornerRadius = new CornerRadius(1.5) });
            track.Children.Add(new Border { Background = color, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, Width = 18 * (d.Level ?? 0) / 100.0 });
            icon.Children.Add(track);
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Opacity = d.Connected ? 1 : 0.5, Children = { icon } };
            width += 18;
            if (s.ShowPercent)
            {
                item.Children.Add(new TextBlock { Text = BatteryVisuals.Percent(d), FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = d.IsLow(s.LowThreshold) ? color : b.Primary });
                width += 5 + 32;
            }
            if (d.State == ChargeState.Charging) { item.Children.Add(new FontIcon { Glyph = "", FontSize = 10, Foreground = color }); width += 10 + 5; }
            ToolTipService.SetToolTip(item, $"{s.DisplayName(d)} · {BatteryVisuals.Percent(d)}");
            row.Children.Add(item);
        }
        width += Math.Max(0, devices.Count - 1) * 10;

        var hit = new Button
        {
            Content = row, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(Height / 2),
            Background = new SolidColorBrush(open ? Windows.UI.Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF) : Colors.Transparent), BorderThickness = new Thickness(0),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(hit, "Show battery devices");
        hit.Click += (_, _) => ArrowClicked?.Invoke(this, EventArgs.Empty);
        var grid = new Grid { Children = { hit } };
        width += 4;

        var st = style.Clone();
        st.CornerRadius = Height / 2;
        ApplyStyle(st, Math.Ceiling(width), Height, 3);
        Surface.Body = grid;
        _zone = PillZone.None;
    }

    public void MoveTo(int x, int y)
    {
        _programmaticMove = true;
        AppWindow.Move(new PointInt32(x, y));
        _programmaticMove = false;
    }

    public void SetMoveMode(bool moving)
    {
        _moving = moving;
        try
        {
            var src = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
            if (!moving) src.ClearRegionRects(NonClientRegionKind.Caption);
            else src.SetRegionRects(NonClientRegionKind.Caption, [new RectInt32(0, 0, AppWindow.ClientSize.Width, AppWindow.ClientSize.Height)]);
        }
        catch { }
    }
}

public sealed partial class BatteryPanelWindow : BatterySurfaceWindow
{
    private const double Width = 300, RowHeight = 54, HeaderHeight = 40;
    public event EventHandler<bool>? PointerInside;
    public event EventHandler? RefreshRequested;
    public event EventHandler? Deactivated;

    public BatteryPanelWindow() : base("Deskify battery devices")
    {
        Root.PointerEntered += (_, _) => PointerInside?.Invoke(this, true);
        Root.PointerExited += (_, _) => PointerInside?.Invoke(this, false);
        Activated += (_, e) => { if (e.WindowActivationState == WindowActivationState.Deactivated) Deactivated?.Invoke(this, EventArgs.Empty); };
        if (AppWindow.Presenter is OverlappedPresenter p) p.IsAlwaysOnTop = true;
    }

    public void Render(IReadOnlyList<BatteryDevice> devices, BatteryHubSettings s, SurfaceStyle style, IReadOnlyDictionary<string, TimeSpan>? left = null)
    {
        var b = SurfaceBrushes.From(style);
        var list = new StackPanel();
        var head = new Grid { Height = HeaderHeight };
        head.Children.Add(new TextBlock { Text = "BATTERY", FontSize = 11, FontWeight = FontWeights.SemiBold, CharacterSpacing = 160, Foreground = b.Secondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
        var refresh = Ui.IconButton("", "Refresh", 12, 30);
        refresh.HorizontalAlignment = HorizontalAlignment.Right;
        refresh.Click += (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty);
        head.Children.Add(refresh);
        list.Children.Add(head);

        double height = HeaderHeight;
        if (devices.Count == 0)
        {
            list.Children.Add(new TextBlock
            {
                Text = "No devices with a battery level yet. Connect a Bluetooth headset, mouse, keyboard or controller, or turn on sample devices in Deskify › Battery Hub.",
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = b.Secondary, Margin = new Thickness(4, 0, 4, 8),
            });
            height += 70;
        }
        foreach (var d in devices)
        {
            var color = BatteryVisuals.LevelBrush(d, s, b);
            var row = new Grid { Height = RowHeight, ColumnSpacing = 12, Opacity = d.Connected ? 1 : 0.55 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var badge = new Grid { Width = 36, Height = 36 };
            badge.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = b.Subtle });
            badge.Children.Add(new FontIcon { Glyph = BatteryVisuals.GlyphOf(d.Kind), FontSize = 16 });
            row.Children.Add(badge);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };
            text.Children.Add(new TextBlock { Text = s.DisplayName(d), FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var (track, fill) = Ui.Bar(b, 4);
            fill.Background = color;
            fill.Width = 150 * (d.Level ?? 0) / 100.0;
            track.Width = 150;
            track.HorizontalAlignment = HorizontalAlignment.Left;
            text.Children.Add(track);
            var state = BatteryVisuals.StateText(d);
            if (d.Connected && left is not null && left.TryGetValue(d.Id, out var t))
                state += d.State == ChargeState.Charging ? $" · full in {BatteryHistory.Short(t)}" : $" · {BatteryHistory.Short(t)} left";
            text.Children.Add(new TextBlock { Text = state, FontSize = 10.5, Foreground = b.Secondary, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var pct = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            if (d.State == ChargeState.Charging) pct.Children.Add(new FontIcon { Glyph = "", FontSize = 11, Foreground = color });
            pct.Children.Add(new TextBlock { Text = BatteryVisuals.Percent(d), FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = d.IsLow(s.LowThreshold) ? color : b.Primary });
            Grid.SetColumn(pct, 2);
            row.Children.Add(pct);
            list.Children.Add(row);
            height += RowHeight;
        }
        var st = style.Clone();
        st.CornerRadius = Math.Min(st.CornerRadius, 20);
        ApplyStyle(st, Width, height + 24, 12);
        Surface.Body = list;
    }

    public void ShowNear(RectInt32 pill, bool above, bool activate)
    {
        var size = AppWindow.Size;
        var area = DisplayArea.GetFromPoint(new PointInt32(pill.X, pill.Y), DisplayAreaFallback.Nearest).WorkArea;
        var gap = (int)(8 * DpiScale);
        var x = Math.Clamp(pill.X + pill.Width - size.Width, area.X + gap, area.X + area.Width - size.Width - gap);
        var y = above ? pill.Y - size.Height - gap : pill.Y + pill.Height + gap;
        y = Math.Clamp(y, area.Y + gap, area.Y + area.Height - size.Height - gap);
        AppWindow.Move(new PointInt32(x, y));
        AppWindow.Show(activate);
    }
}

internal static class BatteryNative
{
    public static bool FullscreenApp() => SHQueryUserNotificationState(out var s) == 0 && s is 2 or 3 or 4;

    public static PointInt32 Cursor()
    {
        GetCursorPos(out var p);
        return new PointInt32(p.X, p.Y);
    }

    public static bool Contains(RectInt32 r, PointInt32 p) => p.X >= r.X && p.Y >= r.Y && p.X < r.X + r.Width && p.Y < r.Y + r.Height;

    [StructLayout(LayoutKind.Sequential)] private struct Pt { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Pt p);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
}
