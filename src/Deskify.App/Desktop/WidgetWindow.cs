using Deskify.Core.Desktop;
using Deskify.Core.Design;
using Deskify.Core.Logging;
using Deskify.Design.Surfaces;
using Deskify.Shell;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace Deskify.Desktop;

public sealed partial class WidgetWindow : Window
{
    private readonly SurfacePresenter _surface = new();
    private readonly Grid _root = new() { Background = new SolidColorBrush(Colors.Transparent) };
    private readonly DispatcherTimer _moveSettle = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly IntPtr _hwnd;
    private WidgetBody _body;
    private bool _locked = true, _blurred, _programmaticMove;
    private int _snapGrid = 8;

    public WidgetInstance Instance { get; private set; }

    public event EventHandler<PointInt32>? Moved;
    public event EventHandler<double>? Resized;

    private readonly Grid _editLayer = new() { Visibility = Visibility.Collapsed };
    private readonly Microsoft.UI.Xaml.Shapes.Rectangle _outline = new()
    {
        Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1.5,
        StrokeDashArray = [4, 3], IsHitTestVisible = false,
    };
    private readonly Border _handle = new()
    {
        Width = HandleDip, Height = HandleDip, CornerRadius = new CornerRadius(HandleDip / 2), HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xE6, 0xF3, 0xF4, 0xF7)),
        Child = new FontIcon { Glyph = "", FontSize = 10, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x1C, 0x1D, 0x22)) },
    };
    private const double HandleDip = 22;
    private SurfaceStyle? _sizedFrom;
    private double _resizeFactor, _resizeStartFactor;
    private int _resizeStartWidth;
    private Windows.Graphics.PointInt32 _resizeStartCursor;
    private bool _resizing;

    public WidgetWindow(WidgetInstance instance, WidgetBody body)
    {
        Instance = instance;
        _body = body;
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Title = "Deskify widget";

        _root.Children.Add(_surface);
        _editLayer.Children.Add(_outline);
        _editLayer.Children.Add(_handle);
        _root.Children.Add(_editLayer);
        Content = _root;
        _handle.PointerPressed += Handle_PointerPressed;
        _handle.PointerMoved += Handle_PointerMoved;
        _handle.PointerReleased += Handle_PointerReleased;
        _handle.PointerCaptureLost += (_, _) => FinishResize();
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_handle, "Resize");

        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.SetBorderAndTitleBar(false, false);
            p.IsResizable = p.IsMaximizable = p.IsMinimizable = false;
        }
        AppWindow.IsShownInSwitchers = false;
        ExtendsContentIntoTitleBar = true;
        DesktopNative.MakeBorderlessTransparent(_hwnd);

        _moveSettle.Tick += (_, _) => { _moveSettle.Stop(); SnapAndReport(); };
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidPositionChange && !_programmaticMove && !_locked) { _moveSettle.Stop(); _moveSettle.Start(); }
        };
        _surface.SizeChanged += (_, _) => FitWindow();
        ApplyBody();
    }

    public WidgetBody Body => _body;
    public IntPtr Hwnd => _hwnd;

    public double CardRadiusDip { get; private set; } = -1;

    public void ShowOnDesktop()
    {
        AppWindow.Show(activateWindow: false);
        DesktopNative.PinToBottom(_hwnd);
    }

    public void Update(WidgetInstance instance, SurfaceStyle globalStyle, WidgetBody? newBody = null)
    {
        Instance = instance;
        if (newBody is not null) _body = newBody;
        var style = (instance.Style ?? globalStyle).Clone();
        style.Scale = Math.Clamp(style.Scale * DesktopSettings.ClampSize(instance.Size), 0.4, 3);
        if (_body.Frameless)
        {
            var card = style.Clone();
            card.Material = SurfaceMaterial.Tinted;
            if (style.Material == SurfaceMaterial.Blurred) card.BackgroundOpacity = Math.Max(card.BackgroundOpacity, 0.55);
            _body.Card = SurfaceBrushes.From(card);
            style.BackgroundOpacity = 0;
            style.BorderWidth = 0;
            style.Material = SurfaceMaterial.Tinted;
        }
        if (_body.CornerRadius is { } radius) style.CornerRadius = radius;
        CardRadiusDip = style.BackgroundOpacity > 0.01 || style.BorderWidth > 0 ? style.CornerRadius * style.Scale : -1;
        _blurred = style.Material == SurfaceMaterial.Blurred;
        if (_blurred)
        {
            SystemBackdrop = new GlassBackdrop { IsDark = true, Transparency = Math.Clamp(1 - style.BackgroundOpacity, 0, 1) };
            style.BackgroundOpacity = Math.Min(style.BackgroundOpacity, 0.25);
            style.Material = SurfaceMaterial.Tinted;
        }
        else if (SystemBackdrop is not TransparentBackdrop)
        {
            SystemBackdrop = new TransparentBackdrop();
            DesktopNative.ClearRegion(_hwnd);
        }
        style.Shadow = false;
        _surface.BaseWidth = _body.BaseWidth;
        _surface.BaseHeight = _body.BaseHeight;
        _surface.BasePadding = _body.BasePadding;
        _surface.SurfaceStyle = style;
        _sizedFrom = style.Clone();
        _resizeFactor = DesktopSettings.ClampSize(instance.Size);
        _outline.RadiusX = _outline.RadiusY = style.BackgroundOpacity > 0 || style.BorderWidth > 0 ? style.CornerRadius * style.Scale : 10;
        ApplyBody();
        FitWindow();
    }

    private void Handle_PointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (_locked) return;
        _resizing = _handle.CapturePointer(e.Pointer);
        _resizeStartCursor = Cursor();
        _resizeStartWidth = AppWindow.Size.Width;
        _resizeStartFactor = _resizeFactor;
        e.Handled = true;
    }

    private void Handle_PointerMoved(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (!_resizing || _sizedFrom is null || _resizeStartWidth <= 0) return;
        var now = Cursor();
        var dx = now.X - _resizeStartCursor.X;
        var dy = (now.Y - _resizeStartCursor.Y) * (double)AppWindow.Size.Width / Math.Max(1, AppWindow.Size.Height);
        var d = Math.Abs(dx) > Math.Abs(dy) ? dx : dy;
        var factor = DesktopSettings.ClampSize(_resizeStartFactor * (_resizeStartWidth + d) / _resizeStartWidth);
        if (Math.Abs(factor - _resizeFactor) < 0.005) return;
        var style = _sizedFrom.Clone();
        style.Scale = Math.Clamp(style.Scale / _resizeStartFactor * factor, 0.4, 3);
        _resizeFactor = factor;
        _surface.SurfaceStyle = style;
        FitWindow();
        e.Handled = true;
    }

    private void Handle_PointerReleased(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        _handle.ReleasePointerCapture(e.Pointer);
        FinishResize();
    }

    private void FinishResize()
    {
        if (!_resizing) return;
        _resizing = false;
        if (Math.Abs(_resizeFactor - _resizeStartFactor) >= 0.005) Resized?.Invoke(this, _resizeFactor);
    }

    private static Windows.Graphics.PointInt32 Cursor()
    {
        GetCursorPos(out var p);
        return new Windows.Graphics.PointInt32(p.X, p.Y);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint p);

    private void ApplyBody()
    {
        _surface.Body = _body.Build(_surface.Brushes);
        _body.Tick(DateTime.Now);
    }

    public void SetEditMode(bool editing, int snapGrid)
    {
        _locked = !editing;
        _snapGrid = Math.Max(1, snapGrid);
        _editLayer.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        UpdateDragRegion();
    }

    public void MoveTo(int x, int y)
    {
        _programmaticMove = true;
        AppWindow.Move(new PointInt32(x, y));
        _programmaticMove = false;
    }

    private double Scale => Native.GetDpiForWindow(_hwnd) / 96.0;

    private void FitWindow()
    {
        var w = (int)Math.Ceiling(_body.BaseWidth * _surface.SurfaceStyle.Scale * Scale);
        var h = (int)Math.Ceiling(_body.BaseHeight * _surface.SurfaceStyle.Scale * Scale);
        if (w <= 0 || h <= 0) return;
        _programmaticMove = true;
        AppWindow.ResizeClient(new SizeInt32(w, h));
        _programmaticMove = false;
        if (_blurred) DesktopNative.SetRoundedRegion(_hwnd, w, h, (int)(_surface.SurfaceStyle.CornerRadius * _surface.SurfaceStyle.Scale * Scale));
        UpdateDragRegion();
    }

    private void UpdateDragRegion()
    {
        try
        {
            var src = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
            var size = AppWindow.ClientSize;
            if (_locked) { src.ClearRegionRects(NonClientRegionKind.Caption); return; }
            var hs = (int)Math.Ceiling(HandleDip * Scale);
            src.SetRegionRects(NonClientRegionKind.Caption,
            [
                new RectInt32(0, 0, size.Width, Math.Max(0, size.Height - hs)),
                new RectInt32(0, Math.Max(0, size.Height - hs), Math.Max(0, size.Width - hs), hs),
            ]);
        }
        catch (Exception ex) { Log.Debug("Widgets", "Drag region: " + ex.Message); }
    }

    private void SnapAndReport()
    {
        var pos = AppWindow.Position;
        var size = AppWindow.Size;
        var area = DisplayArea.GetFromPoint(pos, DisplayAreaFallback.Nearest).WorkArea;
        var g = (int)Math.Round(_snapGrid * Scale);
        int Snap(int v, int origin) => origin + (int)Math.Round((v - origin) / (double)g) * g;
        var x = Snap(pos.X, area.X);
        var y = Snap(pos.Y, area.Y);
        var edge = (int)(16 * Scale);
        if (Math.Abs(x - area.X) < edge) x = area.X;
        if (Math.Abs(y - area.Y) < edge) y = area.Y;
        if (Math.Abs(area.X + area.Width - (x + size.Width)) < edge) x = area.X + area.Width - size.Width;
        if (Math.Abs(area.Y + area.Height - (y + size.Height)) < edge) y = area.Y + area.Height - size.Height;
        if (x != pos.X || y != pos.Y) MoveTo(x, y);
        Moved?.Invoke(this, new PointInt32(x, y));
    }
}
