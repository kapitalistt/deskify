using System.Globalization;
using Deskify.Core.Desktop;
using Deskify.Design.Surfaces;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Deskify.Desktop;

internal static class WidgetDesigns
{
    public static readonly IReadOnlyDictionary<WidgetKind, (string Title, string Description)[]> All = new Dictionary<WidgetKind, (string, string)[]>
    {
        [WidgetKind.Clock] = [("Classic", "Time over the date."), ("Stacked", "Hours over minutes, big and bold."), ("Banner", "Time beside the day and date.")],
        [WidgetKind.AnalogClock] = [("Classic", "Minute ticks and three hands."), ("Minimal", "Twelve dots, slim hands, a second dot on the rim."), ("Numerals", "Hour numbers and the date.")],
        [WidgetKind.Calendar] = [("Month", "The whole month, today highlighted."), ("Today", "Today's date, large, with how far the year is."), ("Week", "This week in one row.")],
        [WidgetKind.Note] = [("Pill", "One line you click and type into."), ("Sticky", "A square note, several lines."), ("Lined", "Handwriting on lined paper.")],
        [WidgetKind.Countdown] = [("Tiles", "Days, hours, minutes and seconds on tiles."), ("Big number", "The days left, large."), ("Line", "Everything on one slim line.")],
        [WidgetKind.Pomodoro] = [("Ring", "A ring with a moving dot."), ("Bar", "A slim bar with a play button."), ("Minimal", "Big time; click it to start or pause.")],
        [WidgetKind.SystemMonitor] = [("Bars", "CPU and memory as bars."), ("Rings", "Two round gauges."), ("Graph", "CPU over the last minute.")],
        [WidgetKind.RingClock] = [("Ticks", "Second ticks fill the ring."), ("Dots", "Sixty dots and the date."), ("Arcs", "Hours, minutes and seconds as rings.")],
        [WidgetKind.Apps] = [("Tile", "Four icons in a square."), ("Dock", "Icons in a row."), ("List", "Icons with their names.")],
        [WidgetKind.Weather] = [("Now", "Temperature, sky and today's range."), ("Hours", "Now and the next six hours."), ("Week", "The coming days with their range.")],
    };

    public static (string Title, string Description)[] Of(WidgetKind kind) => All.TryGetValue(kind, out var d) ? d : [];

    public static WidgetBody? Create(WidgetInstance w, WidgetServices s) => (w.Kind, w.Variant) switch
    {
        (WidgetKind.Clock, 1) => new ClockStackedBody(w),
        (WidgetKind.Clock, 2) => new ClockBannerBody(w),
        (WidgetKind.AnalogClock, 1) => new AnalogMinimalBody(w),
        (WidgetKind.AnalogClock, 2) => new AnalogNumeralsBody(w),
        (WidgetKind.Calendar, 1) => new CalendarTodayBody(),
        (WidgetKind.Calendar, 2) => new CalendarWeekBody(),
        (WidgetKind.Note, 1) => new NoteStickyBody(w, s),
        (WidgetKind.Note, 2) => new NoteLinedBody(w, s),
        (WidgetKind.Countdown, 1) => new CountdownBigBody(w),
        (WidgetKind.Countdown, 2) => new CountdownLineBody(w),
        (WidgetKind.Pomodoro, 1) => new PomodoroBarBody(w),
        (WidgetKind.Pomodoro, 2) => new PomodoroMinimalBody(w),
        (WidgetKind.SystemMonitor, 1) => new SystemRingsBody(s),
        (WidgetKind.SystemMonitor, 2) => new SystemGraphBody(s),
        (WidgetKind.RingClock, 1) => new RingDotsBody(w),
        (WidgetKind.RingClock, 2) => new RingArcsBody(w),
        (WidgetKind.Apps, 1) => new AppsDockBody(w),
        (WidgetKind.Apps, 2) => new AppsListBody(w),
        (WidgetKind.Weather, 1) => new WeatherHoursBody(w, s),
        (WidgetKind.Weather, 2) => new WeatherWeekBody(w, s),
        (WidgetKind.Weather, _) => new WeatherNowBody(w, s),
        _ => null,
    };

    public static string Time(DateTime now, bool h24, bool ampm = true) =>
        now.ToString(h24 ? "H:mm" : "h:mm", CultureInfo.CurrentCulture) + (h24 || !ampm ? "" : now.ToString(" tt", CultureInfo.CurrentCulture));

    public static string Title(string s) => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(s);
}


internal sealed class ClockStackedBody(WidgetInstance w) : WidgetBody
{
    private TextBlock _h = null!, _m = null!, _date = null!;
    public override double BaseWidth => 190;
    public override double BaseHeight => w.ShowDate ? 206 : 180;

    public override UIElement Build(SurfaceBrushes b)
    {
        _h = Ui.Text("", 74, b.Primary, FontWeights.Bold, HorizontalAlignment.Center);
        _m = Ui.Text("", 74, b.Highlight, FontWeights.Light, HorizontalAlignment.Center);
        _h.LineHeight = _m.LineHeight = 72;
        _h.LineStackingStrategy = _m.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        _date = Ui.Caps("", 11, b.Secondary);
        _date.Margin = new Thickness(0, 6, 0, 0);
        _date.Visibility = w.ShowDate ? Visibility.Visible : Visibility.Collapsed;
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _h, _m, _date } };
    }

    public override void Tick(DateTime now)
    {
        _h.Text = now.ToString(w.Use24Hour ? "HH" : "hh", CultureInfo.CurrentCulture);
        _m.Text = now.ToString("mm", CultureInfo.CurrentCulture);
        _date.Text = now.ToString("ddd d MMM", CultureInfo.CurrentCulture).ToUpperInvariant();
    }
}

internal sealed class ClockBannerBody(WidgetInstance w) : WidgetBody
{
    private TextBlock _time = null!, _day = null!, _date = null!, _extra = null!;
    private Grid _track = null!;
    private Border _fill = null!;
    public override double BaseWidth => 330;
    public override double BaseHeight => 108;

    public override UIElement Build(SurfaceBrushes b)
    {
        _time = Ui.Text("", 50, b.Primary, FontWeights.Light);
        _time.VerticalAlignment = VerticalAlignment.Center;
        _day = Ui.Caps("", 11, b.Highlight);
        _day.HorizontalAlignment = HorizontalAlignment.Left;
        _date = Ui.Text("", 17, b.Primary, FontWeights.SemiBold);
        _extra = Ui.Text("", 12, b.Secondary);
        (_track, _fill) = Ui.Bar(b, 3);
        _track.Width = 110;
        _track.HorizontalAlignment = HorizontalAlignment.Left;
        _track.Margin = new Thickness(0, 6, 0, 0);
        _track.Visibility = w.ShowSeconds ? Visibility.Visible : Visibility.Collapsed;
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1, Children = { _day, _date, _extra, _track } };
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(_time);
        var rule = new Border { Width = 1.5, Background = b.Subtle, Margin = new Thickness(0, 14, 0, 14) };
        Grid.SetColumn(rule, 1);
        grid.Children.Add(rule);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        return grid;
    }

    public override void Tick(DateTime now)
    {
        _time.Text = WidgetDesigns.Time(now, w.Use24Hour, ampm: false);
        _day.Text = now.ToString("dddd", CultureInfo.CurrentCulture).ToUpperInvariant();
        _date.Text = now.ToString("d MMMM", CultureInfo.CurrentCulture);
        _extra.Text = w.Use24Hour ? $"{now.Year} · week {ISOWeek.GetWeekOfYear(now)}" : now.ToString("tt", CultureInfo.CurrentCulture) + $" · {now.Year}";
        if (w.ShowSeconds) Ui.SetBar(_track, _fill, now.Second / 59.0);
    }
}


internal sealed class AnalogMinimalBody(WidgetInstance w) : WidgetBody
{
    private const double S = 160, C = S / 2;
    private readonly RotateTransform _h = new() { CenterX = C, CenterY = C }, _m = new() { CenterX = C, CenterY = C };
    private Ellipse _sec = null!;
    public override double BaseWidth => 192;
    public override double BaseHeight => 192;

    public override UIElement Build(SurfaceBrushes b)
    {
        var c = new Canvas { Width = S, Height = S };
        for (var i = 0; i < 12; i++)
        {
            var major = i % 3 == 0;
            var r = major ? 3.2 : 1.8;
            var p = Ui.OnCircle(C, C, C - 12, i / 12.0);
            var dot = new Ellipse { Width = r * 2, Height = r * 2, Fill = major ? b.Primary : b.Secondary };
            Canvas.SetLeft(dot, p.X - r);
            Canvas.SetTop(dot, p.Y - r);
            c.Children.Add(dot);
        }
        Line Hand(double length, double thickness, Brush brush, RotateTransform t) => new()
        {
            X1 = C, Y1 = C, X2 = C, Y2 = C - length, StrokeThickness = thickness, Stroke = brush,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = t,
        };
        c.Children.Add(Hand(36, 4, b.Primary, _h));
        c.Children.Add(Hand(56, 2.5, b.Primary, _m));
        var hub = new Ellipse { Width = 8, Height = 8, Fill = b.Primary };
        Canvas.SetLeft(hub, C - 4);
        Canvas.SetTop(hub, C - 4);
        c.Children.Add(hub);
        _sec = new Ellipse { Width = 7, Height = 7, Fill = b.Highlight, Visibility = w.ShowSeconds ? Visibility.Visible : Visibility.Collapsed };
        c.Children.Add(_sec);
        return new Viewbox { Child = c };
    }

    public override void Tick(DateTime now)
    {
        _h.Angle = (now.Hour % 12 + now.Minute / 60.0) * 30;
        _m.Angle = (now.Minute + now.Second / 60.0) * 6;
        var p = Ui.OnCircle(C, C, C - 3.5, now.Second / 60.0);
        Canvas.SetLeft(_sec, p.X - 3.5);
        Canvas.SetTop(_sec, p.Y - 3.5);
    }
}

internal sealed class AnalogNumeralsBody(WidgetInstance w) : WidgetBody
{
    private const double S = 160, C = S / 2;
    private readonly RotateTransform _h = new() { CenterX = C, CenterY = C }, _m = new() { CenterX = C, CenterY = C }, _s = new() { CenterX = C, CenterY = C };
    private TextBlock _date = null!;
    public override double BaseWidth => 192;
    public override double BaseHeight => 192;

    public override UIElement Build(SurfaceBrushes b)
    {
        var c = new Canvas { Width = S, Height = S };
        for (var i = 1; i <= 12; i++)
        {
            var p = Ui.OnCircle(C, C, C - 13, i / 12.0);
            var major = i % 3 == 0;
            var t = new TextBlock
            {
                Text = i.ToString(CultureInfo.InvariantCulture), FontSize = major ? 17 : 12, Width = 30, TextAlignment = TextAlignment.Center,
                Foreground = major ? b.Primary : b.Secondary, FontWeight = major ? FontWeights.SemiBold : FontWeights.Normal,
            };
            Canvas.SetLeft(t, p.X - 15);
            Canvas.SetTop(t, p.Y - (major ? 12 : 9));
            c.Children.Add(t);
        }
        var pill = new Border { Background = b.Subtle, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 7, 2), Width = 52 };
        _date = Ui.Text("", 10, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
        pill.Child = _date;
        Canvas.SetLeft(pill, C - 26);
        Canvas.SetTop(pill, C + 22);
        c.Children.Add(pill);
        Line Hand(double length, double tail, double thickness, Brush brush, RotateTransform t) => new()
        {
            X1 = C, Y1 = C + tail, X2 = C, Y2 = C - length, StrokeThickness = thickness, Stroke = brush,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = t,
        };
        c.Children.Add(Hand(38, 0, 5, b.Primary, _h));
        c.Children.Add(Hand(54, 0, 3, b.Primary, _m));
        if (w.ShowSeconds) c.Children.Add(Hand(58, 14, 1.4, b.Highlight, _s));
        var hub = new Ellipse { Width = 9, Height = 9, Fill = b.Highlight };
        Canvas.SetLeft(hub, C - 4.5);
        Canvas.SetTop(hub, C - 4.5);
        c.Children.Add(hub);
        return new Viewbox { Child = c };
    }

    public override void Tick(DateTime now)
    {
        _h.Angle = (now.Hour % 12 + now.Minute / 60.0) * 30;
        _m.Angle = (now.Minute + now.Second / 60.0) * 6;
        _s.Angle = now.Second * 6;
        _date.Text = now.ToString("ddd d", CultureInfo.CurrentCulture).ToUpperInvariant();
    }
}


internal sealed class CalendarTodayBody : WidgetBody
{
    private TextBlock _weekday = null!, _day = null!, _month = null!, _year = null!;
    private Grid _track = null!;
    private Border _fill = null!;
    public override double BaseWidth => 190;
    public override double BaseHeight => 214;

    public override UIElement Build(SurfaceBrushes b)
    {
        _weekday = Ui.Caps("", 12, b.Highlight);
        _day = Ui.Text("", 86, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
        _day.Margin = new Thickness(0, -2, 0, -8);
        _month = Ui.Text("", 16, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
        _year = Ui.Text("", 11, b.Secondary, null, HorizontalAlignment.Center);
        (_track, _fill) = Ui.Bar(b, 3);
        _track.Margin = new Thickness(18, 10, 18, 4);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _weekday, _day, _month, _track, _year } };
    }

    public override void Tick(DateTime now)
    {
        var c = CultureInfo.CurrentCulture;
        _weekday.Text = now.ToString("dddd", c).ToUpperInvariant();
        _day.Text = now.Day.ToString(c);
        _month.Text = WidgetDesigns.Title(now.ToString("MMMM yyyy", c));
        var days = DateTime.IsLeapYear(now.Year) ? 366 : 365;
        _year.Text = $"Day {now.DayOfYear} of {days} · {now.DayOfYear * 100 / days}%";
        Ui.SetBar(_track, _fill, now.DayOfYear / (double)days);
    }
}

internal sealed class CalendarWeekBody : WidgetBody
{
    private Border _host = null!;
    private SurfaceBrushes _b = null!;
    private DateTime _shown;
    public override double BaseWidth => 336;
    public override double BaseHeight => 122;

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
        var b = _b;
        var c = CultureInfo.CurrentCulture;
        var root = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        var head = new Grid();
        head.Children.Add(Ui.Text(WidgetDesigns.Title(now.ToString("MMMM yyyy", c)), 15, b.Primary, FontWeights.SemiBold));
        head.Children.Add(Ui.Text($"Week {ISOWeek.GetWeekOfYear(now)}", 12, b.Secondary, FontWeights.SemiBold, HorizontalAlignment.Right).Also(t => t.VerticalAlignment = VerticalAlignment.Center));
        root.Children.Add(head);
        var row = new Grid();
        var first = (int)c.DateTimeFormat.FirstDayOfWeek;
        var start = now.Date.AddDays(-(((int)now.DayOfWeek - first + 7) % 7));
        for (var i = 0; i < 7; i++)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var d = start.AddDays(i);
            var today = d == now.Date;
            var cell = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
            cell.Children.Add(Ui.Text(c.DateTimeFormat.GetShortestDayName(d.DayOfWeek)[..1].ToUpperInvariant(), 11, today ? b.Highlight : b.Secondary, FontWeights.SemiBold, HorizontalAlignment.Center));
            var num = Ui.Text(d.Day.ToString(c), 15, today ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x1C, 0x1D, 0x22)) : (d < now.Date ? b.Secondary : b.Primary),
                today ? FontWeights.Bold : FontWeights.SemiBold, HorizontalAlignment.Center);
            num.VerticalAlignment = VerticalAlignment.Center;
            var dot = new Grid { Width = 32, Height = 32 };
            if (today) dot.Children.Add(new Ellipse { Fill = b.Primary, Opacity = 0.92 });
            dot.Children.Add(num);
            cell.Children.Add(dot);
            Grid.SetColumn(cell, i);
            row.Children.Add(cell);
        }
        root.Children.Add(row);
        _host.Child = root;
    }
}


internal static class NoteEditor
{
    public static TextBox Create(WidgetInstance w, WidgetServices services, SurfaceBrushes b, bool multiline, double size, string? font = null)
    {
        var box = new TextBox
        {
            AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap, PlaceholderText = "Click to write",
            BorderThickness = new Thickness(0), Background = new SolidColorBrush(Colors.Transparent),
            FontSize = size, Foreground = b.Primary, Padding = new Thickness(4), MinHeight = 0,
            VerticalAlignment = multiline ? VerticalAlignment.Stretch : VerticalAlignment.Center,
        };
        box.Text = multiline ? w.NoteText.ReplaceLineEndings("\r") : w.NoteText.ReplaceLineEndings(" ");
        if (font is not null) box.FontFamily = new FontFamily(font);
        foreach (var key in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
                                    "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused" })
            box.Resources[key] = new SolidColorBrush(Colors.Transparent);
        foreach (var key in new[] { "TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused" })
            box.Resources[key] = b.Primary;
        foreach (var key in new[] { "TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver", "TextControlPlaceholderForegroundFocused" })
            box.Resources[key] = b.Secondary;
        var save = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        void Store() { save.Stop(); w.NoteText = box.Text.ReplaceLineEndings("\n"); services.Save(w); }
        save.Tick += (_, _) => Store();
        box.TextChanged += (_, _) => { save.Stop(); save.Start(); };
        box.Unloaded += (_, _) => { if (save.IsEnabled) Store(); };
        return box;
    }
}

internal sealed class NoteStickyBody(WidgetInstance w, WidgetServices services) : WidgetBody
{
    public override double BaseWidth => 230;
    public override double BaseHeight => 220;
    public override double BasePadding => 14;

    public override UIElement Build(SurfaceBrushes b)
    {
        var grid = new Grid { RowSpacing = 6 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Margin = new Thickness(4, 0, 0, 0) };
        head.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = b.Highlight, VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(Ui.Caps("Note", 10, b.Secondary));
        grid.Children.Add(head);
        var box = NoteEditor.Create(w, services, b, multiline: true, size: 15);
        Grid.SetRow(box, 1);
        grid.Children.Add(box);
        return grid;
    }
}

internal sealed class NoteLinedBody(WidgetInstance w, WidgetServices services) : WidgetBody
{
    private const double Size = 22, Top = 6, Ascent = 20.0, LineHeight = 27.24;
    public override double BaseWidth => 280;
    public override double BaseHeight => 190;
    public override double BasePadding => 14;

    public override UIElement Build(SurfaceBrushes b)
    {
        var grid = new Grid();
        var rules = new Canvas();
        for (var i = 0; i < 6; i++)
        {
            var y = Top + Ascent + 3 + i * LineHeight;
            if (y > BaseHeight - 2 * BasePadding) break;
            rules.Children.Add(new Line { X1 = 0, X2 = BaseWidth - 2 * BasePadding, Y1 = y, Y2 = y, Stroke = b.Subtle, StrokeThickness = 1 });
        }
        grid.Children.Add(rules);
        var box = NoteEditor.Create(w, services, b, multiline: true, size: Size, font: "Ink Free");
        box.Padding = new Thickness(6, Top, 6, 0);
        grid.Children.Add(box);
        return grid;
    }
}


internal sealed class CountdownBigBody(WidgetInstance w) : WidgetBody
{
    private TextBlock _days = null!, _unit = null!, _rest = null!, _target = null!;
    public override double BaseWidth => 230;
    public override double BaseHeight => 170;

    public override UIElement Build(SurfaceBrushes b)
    {
        var title = Ui.Caps($"Until {w.CountdownTitle}", 11, b.Highlight);
        _days = Ui.Text("", 72, b.Primary, FontWeights.SemiBold);
        _unit = Ui.Text("", 18, b.Secondary, FontWeights.SemiBold);
        _unit.VerticalAlignment = VerticalAlignment.Bottom;
        _unit.Margin = new Thickness(0, 0, 0, 16);
        var big = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -8, 0, -10), Children = { _days, _unit } };
        _rest = Ui.Text("", 14, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
        _target = Ui.Text("", 11, b.Secondary, null, HorizontalAlignment.Center);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { title, big, _rest, _target } };
    }

    public override void Tick(DateTime now)
    {
        var target = Countdown.TargetFor(w, now);
        var left = target - now;
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        var days = (int)left.TotalDays;
        _days.Text = days.ToString(CultureInfo.CurrentCulture);
        _unit.Text = days == 1 ? "day" : "days";
        _rest.Text = w.CountdownSeconds ? $"{left.Hours} h  {left.Minutes:00} min  {left.Seconds:00} s" : $"{left.Hours} h  {left.Minutes:00} min";
        _target.Text = target.ToString("dddd, d MMMM yyyy", CultureInfo.CurrentCulture);
    }
}

internal sealed class CountdownLineBody(WidgetInstance w) : WidgetBody
{
    private TextBlock _left = null!;
    public override double BaseWidth => 300;
    public override double BaseHeight => 52;
    public override double BasePadding => 6;
    public override double? CornerRadius => 26;

    public override UIElement Build(SurfaceBrushes b)
    {
        var grid = new Grid { Margin = new Thickness(12, 0, 14, 0), ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new FontIcon { Glyph = "", FontSize = 15, Foreground = b.Highlight, VerticalAlignment = VerticalAlignment.Center });
        var title = Ui.Text(w.CountdownTitle, 15, b.Primary, FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(title, 1);
        grid.Children.Add(title);
        _left = Ui.Text("", 16, b.Primary, FontWeights.SemiBold);
        _left.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_left, 2);
        grid.Children.Add(_left);
        return grid;
    }

    public override void Tick(DateTime now)
    {
        var left = Countdown.TargetFor(w, now) - now;
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        var clock = w.CountdownSeconds ? $"{left.Hours:00}:{left.Minutes:00}:{left.Seconds:00}" : $"{left.Hours:00}:{left.Minutes:00}";
        _left.Text = $"{(int)left.TotalDays}d  {clock}";
    }
}


internal sealed class PomodoroBarBody(WidgetInstance w) : WidgetBody
{
    private readonly PomodoroTimer _timer = new(Math.Clamp(w.FocusMinutes, 1, 180), Math.Clamp(w.BreakMinutes, 1, 60));
    private SurfaceBrushes _b = null!;
    private TextBlock _phase = null!, _time = null!;
    private FontIcon _play = null!;
    private Grid _track = null!;
    private Border _fill = null!;
    public override double BaseWidth => 300;
    public override double BaseHeight => 78;
    public override double BasePadding => 10;

    public override UIElement Build(SurfaceBrushes b)
    {
        _b = b;
        var play = Ui.IconButton("", "Start or pause", 16, 44);
        play.Background = b.Subtle;
        _play = (FontIcon)play.Content;
        play.Click += (_, _) => { var now = DateTime.Now; if (_timer.Running) _timer.Pause(now); else _timer.Start(now); Tick(now); };
        var reset = Ui.IconButton("", "Reset", 13, 34);
        reset.Click += (_, _) => { _timer.Reset(); Tick(DateTime.Now); };
        _phase = Ui.Caps("", 10, b.Secondary);
        _phase.HorizontalAlignment = HorizontalAlignment.Left;
        _time = Ui.Text("", 22, b.Primary, FontWeights.SemiBold);
        (_track, _fill) = Ui.Bar(b, 3);
        _track.Margin = new Thickness(0, 5, 0, 0);
        var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _phase, _time, _track } };
        var grid = new Grid { ColumnSpacing = 12, Margin = new Thickness(4, 0, 2, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        play.VerticalAlignment = reset.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(play);
        Grid.SetColumn(mid, 1);
        grid.Children.Add(mid);
        Grid.SetColumn(reset, 2);
        grid.Children.Add(reset);
        return grid;
    }

    public override void Tick(DateTime now)
    {
        _timer.Tick(now);
        var focus = _timer.Phase == PomodoroPhase.Focus;
        _phase.Text = (focus ? "Focus" : "Break").ToUpperInvariant() + $"  ·  {_timer.CompletedFocus % 4}/4";
        _time.Text = PomodoroTimer.Format(_timer.Remaining(now));
        _play.Glyph = _timer.Running ? "" : "";
        _fill.Background = focus ? _b.Highlight : _b.Primary;
        Ui.SetBar(_track, _fill, _timer.Progress(now));
    }
}

internal sealed class PomodoroMinimalBody(WidgetInstance w) : WidgetBody
{
    private readonly PomodoroTimer _timer = new(Math.Clamp(w.FocusMinutes, 1, 180), Math.Clamp(w.BreakMinutes, 1, 60));
    private TextBlock _time = null!, _phase = null!;
    private Grid _track = null!;
    private Border _fill = null!;
    public override double BaseWidth => 210;
    public override double BaseHeight => 158;

    public override UIElement Build(SurfaceBrushes b)
    {
        _time = Ui.Text("", 54, b.Primary, FontWeights.Light, HorizontalAlignment.Center);
        var big = new Button
        {
            Content = _time, Padding = new Thickness(10, 0, 10, 0), Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Center, CornerRadius = new CornerRadius(14),
        };
        big.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Windows.UI.Color.FromArgb(0x1A, 0xA0, 0xA0, 0xA0));
        big.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Windows.UI.Color.FromArgb(0x10, 0xA0, 0xA0, 0xA0));
        big.Resources["ButtonForegroundPointerOver"] = b.Primary;
        ToolTipService.SetToolTip(big, "Start or pause");
        big.Click += (_, _) => { var now = DateTime.Now; if (_timer.Running) _timer.Pause(now); else _timer.Start(now); Tick(now); };
        _phase = Ui.Caps("", 10, b.Secondary);
        (_track, _fill) = Ui.Bar(b, 3);
        _track.Margin = new Thickness(26, 4, 26, 0);
        var reset = Ui.IconButton("", "Reset", 11, 26);
        reset.HorizontalAlignment = HorizontalAlignment.Center;
        reset.Click += (_, _) => { _timer.Reset(); Tick(DateTime.Now); };
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4, Children = { big, _track, _phase, reset } };
    }

    public override void Tick(DateTime now)
    {
        _timer.Tick(now);
        _time.Text = PomodoroTimer.Format(_timer.Remaining(now));
        _phase.Text = (_timer.Phase == PomodoroPhase.Focus ? "Focus" : "Break") + (_timer.Running ? "" : " · paused");
        Ui.SetBar(_track, _fill, _timer.Progress(now));
    }
}


internal sealed class SystemRingsBody(WidgetServices services) : WidgetBody
{
    private const double D = 84, R = 36, C = D / 2;
    private Microsoft.UI.Xaml.Shapes.Path _cpu = null!, _mem = null!;
    private TextBlock _cpuText = null!, _memText = null!, _memDetail = null!;
    public override double BaseWidth => 250;
    public override double BaseHeight => 160;

    public override UIElement Build(SurfaceBrushes b)
    {
        (Grid Cell, Microsoft.UI.Xaml.Shapes.Path Arc, TextBlock Value) Gauge(string label, Brush color)
        {
            var canvas = new Canvas { Width = D, Height = D };
            canvas.Children.Add(new Ellipse { Width = R * 2, Height = R * 2, Stroke = b.Subtle, StrokeThickness = 7, Margin = new Thickness(C - R, C - R, 0, 0) });
            var arc = new Microsoft.UI.Xaml.Shapes.Path { Stroke = color, StrokeThickness = 7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            canvas.Children.Add(arc);
            var value = Ui.Text("", 19, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
            value.VerticalAlignment = VerticalAlignment.Center;
            var ring = new Grid { Width = D, Height = D, Children = { canvas, value } };
            var cell = new Grid();
            cell.Children.Add(new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, Children = { ring, Ui.Caps(label, 10, b.Secondary) } });
            return (cell, arc, value);
        }
        var (cpuCell, cpu, cpuText) = Gauge("CPU", b.Highlight);
        var (memCell, mem, memText) = Gauge("Memory", b.Primary);
        (_cpu, _cpuText, _mem, _memText) = (cpu, cpuText, mem, memText);
        _memDetail = Ui.Text("", 10, b.Secondary, null, HorizontalAlignment.Center);
        ((StackPanel)memCell.Children[0]).Children.Add(_memDetail);
        var grid = new Grid { VerticalAlignment = VerticalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(cpuCell);
        Grid.SetColumn(memCell, 1);
        grid.Children.Add(memCell);
        return grid;
    }

    public override void Tick(DateTime now)
    {
        var s = services.Stats;
        _cpuText.Text = $"{s.CpuPercent:0}%";
        _memText.Text = $"{s.MemoryPercent:0}%";
        _memDetail.Text = $"{s.MemoryUsedBytes / 1073741824.0:0.0} of {s.MemoryTotalBytes / 1073741824.0:0} GB";
        _cpu.Data = Ui.Arc(C, C, R, Math.Max(0.005, s.CpuPercent / 100));
        _mem.Data = Ui.Arc(C, C, R, Math.Max(0.005, s.MemoryPercent / 100));
    }
}

internal sealed class SystemGraphBody(WidgetServices services) : WidgetBody
{
    private const int Samples = 60;
    private const double GW = 228, GH = 62;
    private readonly Queue<double> _history = new();
    private Polyline _line = null!;
    private Polygon _area = null!;
    private TextBlock _cpu = null!, _mem = null!;
    private Grid _memTrack = null!;
    private Border _memFill = null!;
    public override double BaseWidth => 260;
    public override double BaseHeight => 168;

    public override UIElement Build(SurfaceBrushes b)
    {
        var head = new Grid();
        head.Children.Add(Ui.Caps("CPU", 11, b.Secondary).Also(t => t.HorizontalAlignment = HorizontalAlignment.Left));
        _cpu = Ui.Text("", 15, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Right);
        head.Children.Add(_cpu);
        var canvas = new Canvas { Width = GW, Height = GH };
        for (var i = 1; i < 4; i++) canvas.Children.Add(new Line { X1 = 0, X2 = GW, Y1 = GH * i / 4, Y2 = GH * i / 4, Stroke = b.Subtle, StrokeThickness = 0.6 });
        _area = new Polygon { Fill = b.Highlight, Opacity = 0.22 };
        _line = new Polyline { Stroke = b.Highlight, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        canvas.Children.Add(_area);
        canvas.Children.Add(_line);
        var mem = new Grid();
        mem.Children.Add(Ui.Caps("Memory", 11, b.Secondary).Also(t => t.HorizontalAlignment = HorizontalAlignment.Left));
        _mem = Ui.Text("", 12, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Right);
        mem.Children.Add(_mem);
        (_memTrack, _memFill) = Ui.Bar(b, 4);
        return new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { head, canvas, mem, _memTrack } };
    }

    public override void Tick(DateTime now)
    {
        var s = services.Stats;
        _history.Enqueue(Math.Clamp(s.CpuPercent, 0, 100));
        while (_history.Count > Samples) _history.Dequeue();
        _cpu.Text = $"{s.CpuPercent:0}%";
        _mem.Text = $"{s.MemoryPercent:0}% · {s.MemoryUsedBytes / 1073741824.0:0.0} GB";
        Ui.SetBar(_memTrack, _memFill, s.MemoryPercent / 100);
        var points = new PointCollection();
        var area = new PointCollection();
        var step = GW / (Samples - 1);
        var x0 = GW - step * (_history.Count - 1);
        var i = 0;
        foreach (var v in _history)
        {
            var p = new Point(x0 + step * i++, GH - 1 - (GH - 2) * v / 100);
            points.Add(p);
            area.Add(p);
        }
        if (points.Count > 0)
        {
            area.Add(new Point(GW, GH));
            area.Add(new Point(x0, GH));
        }
        _line.Points = points;
        _area.Points = area;
    }
}


internal sealed class RingDotsBody(WidgetInstance w) : WidgetBody
{
    private const double Size = 168, C = Size / 2;
    private readonly Ellipse[] _dots = new Ellipse[60];
    private SurfaceBrushes _b = null!;
    private TextBlock _time = null!, _date = null!;
    private int _last = -1;
    public override double BaseWidth => 184;
    public override double BaseHeight => 184;
    public override double BasePadding => 8;
    public override bool Frameless => true;

    public override UIElement Build(SurfaceBrushes b)
    {
        _b = b;
        _last = -1;
        var canvas = new Canvas { Width = Size, Height = Size };
        for (var i = 0; i < 60; i++)
        {
            var r = i % 5 == 0 ? 3.4 : 2.2;
            var p = Ui.OnCircle(C, C, C - 6, i / 60.0);
            var dot = _dots[i] = new Ellipse { Width = r * 2, Height = r * 2, Fill = b.Subtle };
            Canvas.SetLeft(dot, p.X - r);
            Canvas.SetTop(dot, p.Y - r);
            canvas.Children.Add(dot);
        }
        _time = Ui.Text("", 40, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
        _date = Ui.Caps("", 10, b.Secondary);
        var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = -2, Children = { _time, _date } };
        return new Grid { Width = Size, Height = Size, Children = { canvas, mid } };
    }

    public override void Tick(DateTime now)
    {
        _time.Text = now.ToString(w.Use24Hour ? "H:mm" : "h:mm", CultureInfo.CurrentCulture);
        _date.Text = now.ToString("ddd d MMM", CultureInfo.CurrentCulture).ToUpperInvariant();
        if (now.Second == _last) return;
        _last = now.Second;
        for (var i = 0; i < 60; i++) _dots[i].Fill = i == now.Second ? _b.Highlight : i < now.Second ? _b.Primary : _b.Subtle;
    }
}

internal sealed class RingArcsBody(WidgetInstance w) : WidgetBody
{
    private const double Size = 168, C = Size / 2;
    private readonly Microsoft.UI.Xaml.Shapes.Path[] _arcs = new Microsoft.UI.Xaml.Shapes.Path[3];
    private static readonly double[] Radii = [C - 6, C - 20, C - 34];
    private TextBlock _time = null!;
    public override double BaseWidth => 184;
    public override double BaseHeight => 184;
    public override double BasePadding => 8;
    public override bool Frameless => true;

    public override UIElement Build(SurfaceBrushes b)
    {
        var canvas = new Canvas { Width = Size, Height = Size };
        Brush[] colors = [b.Highlight, b.Primary, b.Secondary];
        for (var i = 0; i < 3; i++)
        {
            var r = Radii[i];
            canvas.Children.Add(new Ellipse { Width = r * 2, Height = r * 2, Stroke = b.Subtle, StrokeThickness = 9, Margin = new Thickness(C - r, C - r, 0, 0) });
            canvas.Children.Add(_arcs[i] = new Microsoft.UI.Xaml.Shapes.Path { Stroke = colors[i], StrokeThickness = 9, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        }
        _time = Ui.Text("", 26, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
        _time.VerticalAlignment = VerticalAlignment.Center;
        return new Grid { Width = Size, Height = Size, Children = { canvas, _time } };
    }

    public override void Tick(DateTime now)
    {
        _time.Text = now.ToString(w.Use24Hour ? "H:mm" : "h:mm", CultureInfo.CurrentCulture);
        double[] parts = [(now.Hour % 12 + now.Minute / 60.0) / 12, (now.Minute + now.Second / 60.0) / 60, now.Second / 60.0];
        for (var i = 0; i < 3; i++) _arcs[i].Data = Ui.Arc(C, C, Radii[i], Math.Max(0.004, parts[i]));
    }
}


internal sealed class AppsDockBody(WidgetInstance w) : WidgetBody
{
    private int Icon => Math.Clamp(w.IconSize, WidgetInstance.MinIconSize, WidgetInstance.MaxIconSize);
    private int Count => Math.Max(1, Math.Min(WidgetInstance.MaxApps, w.Apps.Count));
    public override double BasePadding => Math.Round(Icon * 0.25);
    public override double BaseWidth => w.Apps.Count == 0 ? 230 : Count * (Icon + 16) + (Count - 1) * 6 + 2 * BasePadding;
    public override double BaseHeight => Icon + 16 + 2 * BasePadding;
    public override double? CornerRadius => BaseHeight / 2;

    public override UIElement Build(SurfaceBrushes b)
    {
        if (w.Apps.Count == 0) return AppsBody.Hint(b);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var path in w.Apps.Take(WidgetInstance.MaxApps))
        {
            var btn = AppsBody.AppButton(path, Icon);
            btn.Width = btn.Height = Icon + 16;
            btn.CornerRadius = new CornerRadius((Icon + 16) / 2.0);
            row.Children.Add(btn);
        }
        return row;
    }
}

internal sealed class AppsListBody(WidgetInstance w) : WidgetBody
{
    private const int Icon = 24, Row = 40;
    private int Count => Math.Max(1, Math.Min(WidgetInstance.MaxApps, w.Apps.Count));
    public override double BasePadding => 8;
    public override double BaseWidth => 220;
    public override double BaseHeight => w.Apps.Count == 0 ? 90 : Count * Row + (Count - 1) * 2 + 2 * BasePadding;

    public override UIElement Build(SurfaceBrushes b)
    {
        if (w.Apps.Count == 0) return AppsBody.Hint(b);
        var list = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        foreach (var path in w.Apps.Take(WidgetInstance.MaxApps))
        {
            var btn = AppsBody.AppButton(path, Icon, System.IO.Path.GetFileNameWithoutExtension(path), b);
            btn.Height = Row;
            list.Children.Add(btn);
        }
        return list;
    }
}
