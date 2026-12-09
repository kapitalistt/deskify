using System.Globalization;
using Deskify.Core.Desktop;
using Deskify.Design.Surfaces;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Deskify.Desktop;

internal static class Ui
{
    public static TextBlock Text(string text, double size, Brush? brush = null, Windows.UI.Text.FontWeight? weight = null, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var t = new TextBlock { Text = text, FontSize = size, HorizontalAlignment = align, TextTrimming = TextTrimming.CharacterEllipsis };
        if (brush is not null) t.Foreground = brush;
        if (weight is { } w) t.FontWeight = w;
        return t;
    }

    public static (Grid Track, Border Fill) Bar(SurfaceBrushes b, double height = 4)
    {
        var track = new Grid { Height = height };
        track.Children.Add(new Border { Background = b.Subtle, CornerRadius = new CornerRadius(height / 2) });
        var fill = new Border { Background = b.Highlight, CornerRadius = new CornerRadius(height / 2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        track.Children.Add(fill);
        return (track, fill);
    }

    public static void SetBar(Grid track, Border fill, double fraction) =>
        fill.Width = Math.Max(fill.Height > 0 ? fill.Height : 4, (track.ActualWidth > 0 ? track.ActualWidth : track.Width is > 0 and var w ? w : 0) * Math.Clamp(fraction, 0, 1));

    private static void Flat(Button b, Brush? rest = null)
    {
        b.Background = rest ?? new SolidColorBrush(Colors.Transparent);
        b.BorderThickness = new Thickness(0);
        b.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Windows.UI.Color.FromArgb(0x2A, 0xA0, 0xA0, 0xA0));
        b.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Windows.UI.Color.FromArgb(0x18, 0xA0, 0xA0, 0xA0));
    }

    public static Button IconButton(string glyph, string name, double size = 15, double box = 36)
    {
        var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = size }, Width = box, Height = box, Padding = new Thickness(0), CornerRadius = new CornerRadius(box / 2) };
        Flat(b);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, name);
        ToolTipService.SetToolTip(b, name);
        return b;
    }

    public static Button PillButton(string text, SurfaceBrushes b, double width = 74, double height = 28)
    {
        var label = Text(text, 13, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
        var btn = new Button { Content = label, Width = width, Height = height, Padding = new Thickness(0), CornerRadius = new CornerRadius(height / 2) };
        Flat(btn, new SolidColorBrush(Windows.UI.Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)));
        btn.Resources["ButtonForegroundPointerOver"] = b.Primary;
        btn.Resources["ButtonForegroundPressed"] = b.Primary;
        return btn;
    }

    public static Border Tile(SurfaceBrushes card, double radius) => new()
    {
        Background = card.Background, BorderBrush = card.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(radius),
    };

    public static TextBlock Caps(string text, double size, Brush brush) =>
        new() { Text = text.ToUpperInvariant(), FontSize = size, Foreground = brush, FontWeight = FontWeights.SemiBold, CharacterSpacing = 120, HorizontalAlignment = HorizontalAlignment.Center };

    public static Geometry Arc(double cx, double cy, double r, double fraction)
    {
        fraction = Math.Clamp(fraction, 0, 0.9999);
        var angle = fraction * 2 * Math.PI;
        var end = new Point(cx + r * Math.Sin(angle), cy - r * Math.Cos(angle));
        var fig = new PathFigure { StartPoint = new Point(cx, cy - r), IsClosed = false };
        fig.Segments.Add(new ArcSegment { Point = end, Size = new Size(r, r), IsLargeArc = fraction > 0.5, SweepDirection = SweepDirection.Clockwise });
        var g = new PathGeometry();
        g.Figures.Add(fig);
        return g;
    }

    public static Point OnCircle(double cx, double cy, double r, double fraction)
    {
        var a = fraction * 2 * Math.PI;
        return new Point(cx + r * Math.Sin(a), cy - r * Math.Cos(a));
    }
}


internal sealed class ClockBody(WidgetInstance w) : WidgetBody
{
    private TextBlock _time = null!, _date = null!;
    private Grid _track = null!;
    private Border _fill = null!;
    public override double BaseWidth => 230;
    public override double BaseHeight => w.ShowDate || w.ShowSeconds ? 124 : 100;

    public override UIElement Build(SurfaceBrushes b)
    {
        _time = Ui.Text("", 52, weight: FontWeights.Light, align: HorizontalAlignment.Center);
        _date = Ui.Text("", 13, b.Secondary, align: HorizontalAlignment.Center);
        _date.Visibility = w.ShowDate ? Visibility.Visible : Visibility.Collapsed;
        (_track, _fill) = Ui.Bar(b, 3);
        _track.Visibility = w.ShowSeconds ? Visibility.Visible : Visibility.Collapsed;
        _track.Margin = new Thickness(14, 8, 14, 0);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _time, _date, _track } };
    }

    public override void Tick(DateTime now)
    {
        _time.Text = now.ToString(w.Use24Hour ? "HH:mm" : "h:mm", CultureInfo.CurrentCulture)
            + (w.Use24Hour ? "" : now.ToString(" tt", CultureInfo.CurrentCulture));
        _date.Text = now.ToString("dddd, d MMMM", CultureInfo.CurrentCulture);
        if (w.ShowSeconds) Ui.SetBar(_track, _fill, now.Second / 59.0);
    }
}

internal sealed class RingClockBody(WidgetInstance w) : WidgetBody
{
    private const double Size = 168, C = Size / 2;
    private readonly Line[] _ticks = new Line[60];
    private SurfaceBrushes _b = null!;
    private TextBlock _time = null!;
    private int _lastSecond = -1;
    public override double BaseWidth => 184;
    public override double BaseHeight => 184;
    public override double BasePadding => 8;
    public override bool Frameless => true;

    public override UIElement Build(SurfaceBrushes b)
    {
        _b = b;
        _lastSecond = -1;
        var canvas = new Canvas { Width = Size, Height = Size };
        for (var i = 0; i < 60; i++)
        {
            var major = i % 5 == 0;
            var outer = Ui.OnCircle(C, C, C - 2, i / 60.0);
            var inner = Ui.OnCircle(C, C, C - (major ? 17 : 12), i / 60.0);
            _ticks[i] = new Line
            {
                X1 = inner.X, Y1 = inner.Y, X2 = outer.X, Y2 = outer.Y, StrokeThickness = major ? 2.6 : 1.8,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Stroke = b.Subtle,
            };
            canvas.Children.Add(_ticks[i]);
        }
        _time = Ui.Text("", 38, weight: FontWeights.SemiBold, align: HorizontalAlignment.Center);
        _time.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid { Width = Size, Height = Size };
        grid.Children.Add(canvas);
        grid.Children.Add(_time);
        return grid;
    }

    public override void Tick(DateTime now)
    {
        _time.Text = now.ToString(w.Use24Hour ? "H:mm" : "h:mm", CultureInfo.CurrentCulture);
        if (now.Second == _lastSecond) return;
        _lastSecond = now.Second;
        for (var i = 0; i < 60; i++) _ticks[i].Stroke = i <= now.Second ? _b.Primary : _b.Subtle;
    }
}

internal sealed class AnalogClockBody(WidgetInstance w) : WidgetBody
{
    private readonly RotateTransform _h = new() { CenterX = 80, CenterY = 80 }, _m = new() { CenterX = 80, CenterY = 80 }, _s = new() { CenterX = 80, CenterY = 80 };
    public override double BaseWidth => 192;
    public override double BaseHeight => 192;

    public override UIElement Build(SurfaceBrushes b)
    {
        var c = new Canvas { Width = 160, Height = 160 };
        for (var i = 0; i < 60; i++)
        {
            var major = i % 5 == 0;
            var len = major ? 10 : 4;
            c.Children.Add(new Line
            {
                X1 = 80, Y1 = 4, X2 = 80, Y2 = 4 + len, StrokeThickness = major ? 2.5 : 1,
                Stroke = major ? b.Primary : b.Subtle, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                RenderTransform = new RotateTransform { Angle = i * 6, CenterX = 80, CenterY = 80 },
            });
        }
        Line Hand(double length, double thickness, Brush brush, RotateTransform t) => new()
        {
            X1 = 80, Y1 = 92, X2 = 80, Y2 = 80 - length, StrokeThickness = thickness, Stroke = brush,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = t,
        };
        c.Children.Add(Hand(40, 5, b.Primary, _h));
        c.Children.Add(Hand(60, 3.5, b.Primary, _m));
        if (w.ShowSeconds) c.Children.Add(Hand(64, 1.5, b.Highlight, _s));
        c.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = b.Highlight, Margin = new Thickness(75.5, 75.5, 0, 0) });
        return new Viewbox { Child = c };
    }

    public override void Tick(DateTime now)
    {
        _h.Angle = (now.Hour % 12 + now.Minute / 60.0) * 30;
        _m.Angle = (now.Minute + now.Second / 60.0) * 6;
        _s.Angle = now.Second * 6;
    }
}


internal sealed class CalendarBody(WidgetInstance w) : WidgetBody
{
    private Border _host = null!;
    private SurfaceBrushes _b = null!;
    private DateTime _shown;
    public override double BaseWidth => 250;
    public override double BaseHeight => w.ShowFooter ? 284 : 252;
    public override double BasePadding => 16;

    public override UIElement Build(SurfaceBrushes b)
    {
        _b = b;
        _shown = default;
        return _host = new Border();
    }

    public override void Tick(DateTime now)
    {
        if (_shown == now.Date) return;
        _shown = now.Date;
        _host.Child = Month(_b, now.Date, w.ShowFooter);
    }

    private static UIElement Month(SurfaceBrushes b, DateTime today, bool footer)
    {
        var culture = CultureInfo.CurrentCulture;
        var root = new StackPanel { Spacing = 8 };

        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(2, 0, 0, 2) };
        head.Children.Add(Ui.Text(culture.TextInfo.ToTitleCase(today.ToString("MMMM", culture)), 22, b.Primary, FontWeights.SemiBold));
        var year = Ui.Text(today.Year.ToString(culture), 12, b.Secondary, FontWeights.SemiBold);
        year.VerticalAlignment = VerticalAlignment.Bottom;
        year.Margin = new Thickness(0, 0, 0, 4);
        head.Children.Add(year);
        root.Children.Add(head);

        var grid = new Grid { RowSpacing = 3 };
        for (var c = 0; c < 7; c++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        var first = (int)culture.DateTimeFormat.FirstDayOfWeek;
        var names = culture.DateTimeFormat.ShortestDayNames;
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
        for (var c = 0; c < 7; c++)
        {
            var t = Ui.Text(names[(first + c) % 7][..1].ToUpperInvariant(), 11, b.Secondary, FontWeights.SemiBold, HorizontalAlignment.Center);
            Grid.SetColumn(t, c);
            grid.Children.Add(t);
        }
        var start = new DateTime(today.Year, today.Month, 1);
        var offset = ((int)start.DayOfWeek - first + 7) % 7;
        var days = DateTime.DaysInMonth(today.Year, today.Month);
        var rows = (offset + days + 6) / 7;
        for (var r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
        for (var d = 1; d <= days; d++)
        {
            var cell = offset + d - 1;
            var isToday = d == today.Day;
            var text = Ui.Text(d.ToString(culture), 13, isToday ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x1C, 0x1D, 0x22)) : b.Primary,
                isToday ? FontWeights.Bold : FontWeights.Normal, HorizontalAlignment.Center);
            text.VerticalAlignment = VerticalAlignment.Center;
            UIElement content = text;
            if (isToday)
            {
                var dot = new Grid { Width = 26, Height = 26, HorizontalAlignment = HorizontalAlignment.Center };
                dot.Children.Add(new Ellipse { Fill = b.Primary, Opacity = 0.92 });
                dot.Children.Add(text);
                content = dot;
            }
            Grid.SetRow((FrameworkElement)content, 1 + cell / 7);
            Grid.SetColumn((FrameworkElement)content, cell % 7);
            grid.Children.Add(content);
        }
        root.Children.Add(grid);

        if (!footer) return root;
        root.Children.Add(new Border { Height = 1, Background = b.Subtle, Margin = new Thickness(2, 4, 2, 0) });
        var week = ISOWeek.GetWeekOfYear(today);
        var left = (new DateTime(today.Year + 1, 1, 1) - today).Days;
        root.Children.Add(Ui.Text($"Week {week} · {left} days left this year", 12, b.Secondary, FontWeights.SemiBold));
        return root;
    }
}


internal sealed class NoteBody(WidgetInstance w, WidgetServices services) : WidgetBody
{
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromSeconds(1) };
    public override double BaseWidth => 250;
    public override double BaseHeight => 46;
    public override double BasePadding => 6;
    public override double? CornerRadius => 23;

    public override UIElement Build(SurfaceBrushes b)
    {
        var box = new TextBox
        {
            Text = w.NoteText.ReplaceLineEndings(" "), PlaceholderText = "Click to write", AcceptsReturn = false, TextWrapping = TextWrapping.NoWrap,
            BorderThickness = new Thickness(0), Background = new SolidColorBrush(Colors.Transparent), FontSize = 15,
            Foreground = b.Primary, Padding = new Thickness(10, 5, 10, 5), VerticalAlignment = VerticalAlignment.Center, MinHeight = 0,
        };
        foreach (var key in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused" })
            box.Resources[key] = new SolidColorBrush(Colors.Transparent);
        foreach (var key in new[] { "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused" })
            box.Resources[key] = new SolidColorBrush(Colors.Transparent);
        foreach (var key in new[] { "TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused" })
            box.Resources[key] = b.Primary;
        box.Resources["TextControlPlaceholderForeground"] = b.Secondary;
        box.Resources["TextControlPlaceholderForegroundPointerOver"] = b.Secondary;
        box.Resources["TextControlPlaceholderForegroundFocused"] = b.Secondary;
        _save.Tick += (_, _) => { _save.Stop(); w.NoteText = box.Text; services.Save(w); };
        box.TextChanged += (_, _) => { _save.Stop(); _save.Start(); };
        return box;
    }
}


internal sealed class CountdownBody(WidgetInstance w) : WidgetBody
{
    private readonly TextBlock?[] _digits = new TextBlock?[4];
    private TextBlock _title = null!;
    private int Tiles => w.CountdownSeconds ? 4 : 3;
    public override double BaseWidth => Tiles * 64 + 14;
    public override double BaseHeight => 128;
    public override double BasePadding => 6;
    public override bool Frameless => true;

    public override UIElement Build(SurfaceBrushes b)
    {
        var card = Card ?? b;
        _title = Ui.Text($"{w.CountdownTitle} in", 16, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
        var row = new Grid { ColumnSpacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        string[] labels = ["Days", "Hours", "Min", "Sec"];
        for (var i = 0; i < Tiles; i++)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            var digit = _digits[i] = Ui.Text("00", 26, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
            digit.VerticalAlignment = VerticalAlignment.Center;
            var tile = Ui.Tile(card, 12);
            tile.Height = 52;
            tile.Child = digit;
            var cell = new StackPanel { Spacing = 5, Children = { tile, Ui.Caps(labels[i], 9, b.Secondary) } };
            Grid.SetColumn(cell, i);
            row.Children.Add(cell);
        }
        return new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center, Children = { _title, row } };
    }

    public override void Tick(DateTime now)
    {
        var left = Countdown.TargetFor(w, now) - now;
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        _digits[0]!.Text = Math.Min(999, (int)left.TotalDays).ToString("00", CultureInfo.InvariantCulture);
        _digits[1]!.Text = left.Hours.ToString("00", CultureInfo.InvariantCulture);
        _digits[2]!.Text = left.Minutes.ToString("00", CultureInfo.InvariantCulture);
        if (_digits[3] is { } sec) sec.Text = left.Seconds.ToString("00", CultureInfo.InvariantCulture);
    }
}


internal sealed class PomodoroBody(WidgetInstance w) : WidgetBody
{
    private const double Ring = 132, R = 62, C = Ring / 2;
    private readonly PomodoroTimer _timer = new(Math.Clamp(w.FocusMinutes, 1, 180), Math.Clamp(w.BreakMinutes, 1, 60));
    private SurfaceBrushes _b = null!;
    private TextBlock _focusTab = null!, _breakTab = null!, _time = null!, _startLabel = null!;
    private Microsoft.UI.Xaml.Shapes.Path _arc = null!;
    private Ellipse _dot = null!;
    private readonly Ellipse[] _sessions = new Ellipse[4];
    public override double BaseWidth => 222;
    public override double BaseHeight => 268;
    public override double BasePadding => 16;

    public override UIElement Build(SurfaceBrushes b)
    {
        _b = b;
        _focusTab = Ui.Text($"Focus {Math.Clamp(w.FocusMinutes, 1, 180)}", 14, null, FontWeights.SemiBold);
        _breakTab = Ui.Text($"Break {Math.Clamp(w.BreakMinutes, 1, 60)}", 14, null, FontWeights.SemiBold);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, HorizontalAlignment = HorizontalAlignment.Center, Children = { _focusTab, _breakTab } };

        var canvas = new Canvas { Width = Ring, Height = Ring };
        canvas.Children.Add(new Ellipse { Width = R * 2, Height = R * 2, Stroke = b.Subtle, StrokeThickness = 1.6, Margin = new Thickness(C - R, C - R, 0, 0) });
        _arc = new Microsoft.UI.Xaml.Shapes.Path { Stroke = b.Primary, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        canvas.Children.Add(_arc);
        _dot = new Ellipse { Width = 10, Height = 10, Fill = b.Primary };
        canvas.Children.Add(_dot);
        _time = Ui.Text("", 36, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
        _time.VerticalAlignment = VerticalAlignment.Center;
        var ring = new Grid { Width = Ring, Height = Ring, HorizontalAlignment = HorizontalAlignment.Center, Children = { canvas, _time } };

        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < 4; i++) dots.Children.Add(_sessions[i] = new Ellipse { Width = 5, Height = 5, Fill = b.Subtle });

        var start = Ui.PillButton("Start", b);
        _startLabel = (TextBlock)start.Content;
        start.Click += (_, _) =>
        {
            var now = DateTime.Now;
            if (_timer.Running) _timer.Pause(now); else _timer.Start(now);
            Tick(now);
        };
        var reset = Ui.PillButton("Reset", b);
        reset.Click += (_, _) => { _timer.Reset(); Tick(DateTime.Now); };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Children = { start, reset } };

        return new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center, Children = { tabs, ring, dots, buttons } };
    }

    public override void Tick(DateTime now)
    {
        _timer.Tick(now);
        var focus = _timer.Phase == PomodoroPhase.Focus;
        _focusTab.Foreground = focus ? _b.Primary : _b.Secondary;
        _breakTab.Foreground = focus ? _b.Secondary : _b.Primary;
        _time.Text = PomodoroTimer.Format(_timer.Remaining(now));
        _startLabel.Text = _timer.Running ? "Pause" : "Start";
        var p = _timer.Progress(now);
        _arc.Data = Ui.Arc(C, C, R, p);
        var pt = Ui.OnCircle(C, C, R, p);
        Canvas.SetLeft(_dot, pt.X - 5);
        Canvas.SetTop(_dot, pt.Y - 5);
        var done = _timer.CompletedFocus % 4;
        for (var i = 0; i < 4; i++) _sessions[i].Fill = i < done ? _b.Primary : _b.Subtle;
    }
}


internal sealed class SystemMonitorBody(WidgetServices services) : WidgetBody
{
    private TextBlock _cpu = null!, _mem = null!, _memDetail = null!;
    private (Grid, Border) _cpuBar, _memBar;
    public override double BaseWidth => 240;
    public override double BaseHeight => 140;

    public override UIElement Build(SurfaceBrushes b)
    {
        _cpu = Ui.Text("", 16, weight: FontWeights.SemiBold);
        _mem = Ui.Text("", 16, weight: FontWeights.SemiBold);
        _memDetail = Ui.Text("", 11, b.Secondary);
        _cpuBar = Ui.Bar(b, 5);
        _memBar = Ui.Bar(b, 5);
        StackPanel Row(string label, TextBlock value, Grid bar, TextBlock? detail = null)
        {
            var head = new Grid();
            head.Children.Add(Ui.Caps(label, 11, b.Secondary).Also(t => t.HorizontalAlignment = HorizontalAlignment.Left));
            value.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(value);
            var s = new StackPanel { Spacing = 5, Children = { head, bar } };
            if (detail is not null) s.Children.Add(detail);
            return s;
        }
        return new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Spacing = 12,
            Children = { Row("CPU", _cpu, _cpuBar.Item1), Row("Memory", _mem, _memBar.Item1, _memDetail) },
        };
    }

    public override void Tick(DateTime now)
    {
        var s = services.Stats;
        _cpu.Text = $"{s.CpuPercent:0}%";
        _mem.Text = $"{s.MemoryPercent:0}%";
        _memDetail.Text = $"{s.MemoryUsedBytes / 1073741824.0:0.0} of {s.MemoryTotalBytes / 1073741824.0:0.0} GB";
        Ui.SetBar(_cpuBar.Item1, _cpuBar.Item2, s.CpuPercent / 100);
        Ui.SetBar(_memBar.Item1, _memBar.Item2, s.MemoryPercent / 100);
    }
}


internal sealed class AppsBody(WidgetInstance w) : WidgetBody
{
    private int Icon => Math.Clamp(w.IconSize, WidgetInstance.MinIconSize, WidgetInstance.MaxIconSize);
    public override double BaseWidth => 2 * (Icon + 14) + 8 + 2 * BasePadding;
    public override double BaseHeight => BaseWidth;
    public override double BasePadding => Math.Round(Icon * 0.3);

    public override UIElement Build(SurfaceBrushes b)
    {
        var grid = new Grid { RowSpacing = 8, ColumnSpacing = 8 };
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var apps = w.Apps.Take(WidgetInstance.MaxApps).ToList();
        if (apps.Count == 0) return Hint(b);
        for (var i = 0; i < apps.Count; i++)
        {
            var btn = AppButton(apps[i], Icon);
            btn.HorizontalAlignment = HorizontalAlignment.Stretch;
            btn.VerticalAlignment = VerticalAlignment.Stretch;
            Grid.SetRow(btn, i / 2);
            Grid.SetColumn(btn, i % 2);
            grid.Children.Add(btn);
        }
        return grid;
    }

    public static UIElement Hint(SurfaceBrushes b) => new TextBlock
    {
        Text = "Pick apps in Deskify › Widgets", FontSize = 12, Foreground = b.Secondary, TextWrapping = TextWrapping.Wrap,
        TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
    };

    public static Button AppButton(string path, int size, string? label = null, SurfaceBrushes? b = null)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(path);
        var icon = new Grid { Width = size, Height = size };
        icon.Children.Add(new FontIcon { Glyph = "", FontSize = size * 0.62 });
        _ = LoadIconAsync(icon, path, size);
        UIElement content = icon;
        if (label is not null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            row.Children.Add(icon);
            row.Children.Add(Ui.Text(label, 13, b?.Primary, FontWeights.SemiBold).Also(t => t.VerticalAlignment = VerticalAlignment.Center));
            content = row;
        }
        var btn = new Button
        {
            Content = content, Padding = label is null ? new Thickness(0) : new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(0), Background = new SolidColorBrush(Colors.Transparent),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = label is null ? HorizontalAlignment.Center : HorizontalAlignment.Left,
        };
        btn.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Windows.UI.Color.FromArgb(0x2A, 0xA0, 0xA0, 0xA0));
        btn.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Windows.UI.Color.FromArgb(0x18, 0xA0, 0xA0, 0xA0));
        if (b is not null) btn.Resources["ButtonForegroundPointerOver"] = b.Primary;
        ToolTipService.SetToolTip(btn, name);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(btn, name);
        btn.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { Deskify.Core.Logging.Log.Warn("Widgets", $"Could not start {path}.", ex); }
        };
        return btn;
    }

    private static async Task LoadIconAsync(Grid host, string path, int size)
    {
        var src = await ShellIcons.GetAsync(path, System.IO.Directory.Exists(path));
        if (src is null) return;
        host.Children.Clear();
        host.Children.Add(new Image { Source = src, Width = size, Height = size });
    }
}

internal static class FluentExtensions
{
    public static T Also<T>(this T value, Action<T> action) { action(value); return value; }
}
