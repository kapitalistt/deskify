using System.Globalization;
using Deskify.Core.Desktop;
using Deskify.Core.Weather;
using Deskify.Design.Surfaces;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Deskify.Desktop;

internal static class WeatherArt
{
    private static readonly Color Sun = Color.FromArgb(255, 0xFF, 0xC8, 0x4A);
    private static readonly Color Moon = Color.FromArgb(255, 0xE9, 0xE6, 0xF5);
    private static readonly Color Drop = Color.FromArgb(255, 0x6C, 0xB8, 0xFF);
    private static readonly Color Flake = Color.FromArgb(255, 0xF2, 0xF7, 0xFF);

    private static SolidColorBrush B(Color c, double opacity = 1) => new(c) { Opacity = opacity };

    public static FrameworkElement Icon(int code, bool day, double size, SurfaceBrushes b)
    {
        var sky = OpenMeteo.SkyOf(code);
        var c = new Canvas { Width = 100, Height = 100 };
        var cloud = b.Primary.Color;
        switch (sky)
        {
            case Sky.Clear:
                if (day) SunAt(c, 50, 50, 22, 36); else MoonAt(c, 50, 50, 30);
                break;
            case Sky.PartlyCloudy:
                if (day) SunAt(c, 38, 38, 17, 28); else MoonAt(c, 40, 38, 22);
                Cloud(c, 34, 46, 60, B(cloud, 0.95));
                break;
            case Sky.Cloudy:
                Cloud(c, 30, 26, 52, B(cloud, 0.45));
                Cloud(c, 16, 42, 66, B(cloud, 0.95));
                break;
            case Sky.Fog:
                Cloud(c, 22, 18, 56, B(cloud, 0.6));
                for (var i = 0; i < 3; i++) Bar(c, 14 + i * 6, 66 + i * 11, 72 - i * 12, 6, B(cloud, 0.85 - i * 0.15));
                break;
            case Sky.Drizzle:
                Cloud(c, 16, 18, 68, B(cloud, 0.95));
                for (var i = 0; i < 3; i++) Dot(c, 32 + i * 17, 74 + (i % 2) * 8, 4.5, B(Drop));
                break;
            case Sky.Rain:
                Cloud(c, 16, 16, 68, B(cloud, 0.95));
                for (var i = 0; i < 3; i++) Streak(c, 36 + i * 15, 68, 9, 20, B(Drop));
                break;
            case Sky.Snow:
                Cloud(c, 16, 16, 68, B(cloud, 0.95));
                for (var i = 0; i < 3; i++) Dot(c, 32 + i * 17, 74 + (i % 2) * 9, 5.5, B(Flake));
                break;
            case Sky.Thunder:
                Cloud(c, 16, 14, 68, B(cloud, 0.8));
                Bolt(c, 44, 56, B(Sun));
                break;
        }
        return new Viewbox { Width = size, Height = size, Child = c };
    }

    private static void SunAt(Canvas c, double cx, double cy, double r, double rays)
    {
        for (var i = 0; i < 8; i++)
        {
            var a = i * Math.PI / 4;
            c.Children.Add(new Line
            {
                X1 = cx + Math.Cos(a) * (r + 6), Y1 = cy + Math.Sin(a) * (r + 6), X2 = cx + Math.Cos(a) * rays, Y2 = cy + Math.Sin(a) * rays,
                Stroke = B(Sun), StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            });
        }
        var disc = new Ellipse { Width = r * 2, Height = r * 2, Fill = B(Sun) };
        Canvas.SetLeft(disc, cx - r);
        Canvas.SetTop(disc, cy - r);
        c.Children.Add(disc);
    }

    private static void MoonAt(Canvas c, double cx, double cy, double r)
    {
        var fig = new PathFigure { StartPoint = new Point(cx + r * 0.2, cy - r), IsClosed = true };
        fig.Segments.Add(new ArcSegment { Point = new Point(cx + r * 0.2, cy + r), Size = new Size(r, r), IsLargeArc = true, SweepDirection = SweepDirection.Counterclockwise });
        fig.Segments.Add(new ArcSegment { Point = new Point(cx + r * 0.2, cy - r), Size = new Size(r * 0.62, r), IsLargeArc = false, SweepDirection = SweepDirection.Clockwise });
        var g = new PathGeometry();
        g.Figures.Add(fig);
        c.Children.Add(new Microsoft.UI.Xaml.Shapes.Path { Data = g, Fill = B(Moon) });
    }

    private static void Cloud(Canvas c, double x, double y, double w, Brush fill)
    {
        var h = w * 0.62;
        var g = new GeometryGroup { FillRule = FillRule.Nonzero };
        g.Children.Add(new EllipseGeometry { Center = new Point(x + w * 0.30, y + h * 0.62), RadiusX = w * 0.22, RadiusY = w * 0.22 });
        g.Children.Add(new EllipseGeometry { Center = new Point(x + w * 0.56, y + h * 0.42), RadiusX = w * 0.28, RadiusY = w * 0.28 });
        g.Children.Add(new EllipseGeometry { Center = new Point(x + w * 0.78, y + h * 0.68), RadiusX = w * 0.19, RadiusY = w * 0.19 });
        g.Children.Add(new RectangleGeometry { Rect = new Rect(x + w * 0.12, y + h * 0.62, w * 0.78, h * 0.38) });
        g.Children.Add(new EllipseGeometry { Center = new Point(x + w * 0.12, y + h * 0.81), RadiusX = h * 0.19, RadiusY = h * 0.19 });
        g.Children.Add(new EllipseGeometry { Center = new Point(x + w * 0.90, y + h * 0.81), RadiusX = h * 0.19, RadiusY = h * 0.19 });
        c.Children.Add(new Microsoft.UI.Xaml.Shapes.Path { Data = g, Fill = fill });
    }

    private static void Bar(Canvas c, double x, double y, double w, double h, Brush fill)
    {
        var r = new Rectangle { Width = w, Height = h, RadiusX = h / 2, RadiusY = h / 2, Fill = fill };
        Canvas.SetLeft(r, x);
        Canvas.SetTop(r, y);
        c.Children.Add(r);
    }

    private static void Dot(Canvas c, double cx, double cy, double r, Brush fill)
    {
        var e = new Ellipse { Width = r * 2, Height = r * 2, Fill = fill };
        Canvas.SetLeft(e, cx - r);
        Canvas.SetTop(e, cy - r);
        c.Children.Add(e);
    }

    private static void Streak(Canvas c, double x, double y, double dx, double dy, Brush stroke) =>
        c.Children.Add(new Line { X1 = x, Y1 = y, X2 = x - dx, Y2 = y + dy, Stroke = stroke, StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });

    private static void Bolt(Canvas c, double x, double y, Brush fill)
    {
        var p = new Polygon { Fill = fill };
        foreach (var (px, py) in new[] { (12.0, 0.0), (0.0, 22.0), (10.0, 22.0), (4.0, 40.0), (22.0, 15.0), (12.0, 15.0), (18.0, 0.0) })
            p.Points.Add(new Point(x + px, y + py));
        c.Children.Add(p);
    }
}

internal abstract class WeatherBodyBase(WidgetInstance w, WidgetServices services) : WidgetBody
{
    protected readonly WidgetInstance W = w;
    protected SurfaceBrushes Brushes = null!;
    private Border _host = null!;
    private WeatherReport? _shown;
    private string _shownKey = "";

    public override UIElement Build(SurfaceBrushes b)
    {
        Brushes = b;
        _shown = null;
        _shownKey = "";
        services.Weather.TryLocate(W, services.Save);
        return _host = new Border();
    }

    public override void Tick(DateTime now)
    {
        var report = services.Weather.Get(W);
        var key = $"{W.Latitude}|{now:yyyyMMddHH}";
        if (ReferenceEquals(report, _shown) && key == _shownKey && _host.Child is not null) return;
        _shown = report;
        _shownKey = key;
        _host.Child = report is null ? Waiting() : Render(report, report.PlaceNow(DateTime.UtcNow));
    }

    protected abstract UIElement Render(WeatherReport r, DateTime placeNow);

    private UIElement Waiting()
    {
        var text = W.Latitude is null ? "Pick a city in Deskify › Widgets" : "Getting the weather…";
        var s = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        s.Children.Add(WeatherArt.Icon(2, true, 44, Brushes).Also(e => e.HorizontalAlignment = HorizontalAlignment.Center));
        s.Children.Add(new TextBlock { Text = text, FontSize = 12, Foreground = Brushes.Secondary, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        return s;
    }

    protected string Place => string.IsNullOrWhiteSpace(W.PlaceName) ? "Weather" : W.PlaceName!;

    protected static string Hour(DateTime t, bool h24) =>
        h24 ? t.ToString("HH", CultureInfo.InvariantCulture) : t.ToString("h tt", CultureInfo.CurrentCulture).ToLowerInvariant().Replace(" ", "");

    protected static string Day(DateTime d, DateTime today) =>
        d.Date == today.Date ? "Today" : CultureInfo.CurrentCulture.TextInfo.ToTitleCase(d.ToString("ddd", CultureInfo.CurrentCulture));
}

internal sealed class WeatherNowBody(WidgetInstance w, WidgetServices s) : WeatherBodyBase(w, s)
{
    public override double BaseWidth => 250;
    public override double BaseHeight => 150;

    protected override UIElement Render(WeatherReport r, DateTime placeNow)
    {
        var b = Brushes;
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
        var place = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        place.Children.Add(new FontIcon { Glyph = "", FontSize = 11, Foreground = b.Secondary });
        place.Children.Add(Ui.Text(Place, 12, b.Secondary, FontWeights.SemiBold));
        left.Children.Add(place);
        left.Children.Add(Ui.Text(OpenMeteo.Degrees(r.Now.Temperature), 50, b.Primary, FontWeights.Light).Also(t => t.Margin = new Thickness(-2, -4, 0, -4)));
        left.Children.Add(Ui.Text(OpenMeteo.Describe(r.Now.Code, r.Now.IsDay), 14, b.Primary, FontWeights.SemiBold));
        var today = r.Days.FirstOrDefault(d => d.Date == placeNow.Date) ?? r.Days.FirstOrDefault();
        var line = today is null ? $"Feels like {OpenMeteo.Degrees(r.Now.FeelsLike)}" : $"H {OpenMeteo.Degrees(today.Max)}  L {OpenMeteo.Degrees(today.Min)}  ·  Feels {OpenMeteo.Degrees(r.Now.FeelsLike)}";
        left.Children.Add(Ui.Text(line, 12, b.Secondary).Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        grid.Children.Add(left);
        var icon = WeatherArt.Icon(r.Now.Code, r.Now.IsDay, 78, b);
        icon.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(icon, 1);
        grid.Children.Add(icon);
        return grid;
    }
}

internal sealed class WeatherHoursBody(WidgetInstance w, WidgetServices s) : WeatherBodyBase(w, s)
{
    public override double BaseWidth => 320;
    public override double BaseHeight => 160;

    protected override UIElement Render(WeatherReport r, DateTime placeNow)
    {
        var b = Brushes;
        var root = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        var head = new Grid { ColumnSpacing = 10 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.Children.Add(WeatherArt.Icon(r.Now.Code, r.Now.IsDay, 40, b));
        var temp = Ui.Text(OpenMeteo.Degrees(r.Now.Temperature), 32, b.Primary, FontWeights.SemiBold);
        temp.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(temp, 1);
        head.Children.Add(temp);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Ui.Text(OpenMeteo.Describe(r.Now.Code, r.Now.IsDay), 13, b.Primary, FontWeights.SemiBold));
        words.Children.Add(Ui.Text(Place, 12, b.Secondary));
        Grid.SetColumn(words, 2);
        head.Children.Add(words);
        root.Children.Add(head);

        var hours = new Grid();
        var next = r.Upcoming(placeNow, 7).Skip(1).Take(6).ToList();
        for (var i = 0; i < next.Count; i++)
        {
            hours.ColumnDefinitions.Add(new ColumnDefinition());
            var h = next[i];
            var col = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
            col.Children.Add(Ui.Text(Hour(h.Time, W.Use24Hour), 11, b.Secondary, FontWeights.SemiBold, HorizontalAlignment.Center));
            col.Children.Add(WeatherArt.Icon(h.Code, h.IsDay, 24, b).Also(e => e.HorizontalAlignment = HorizontalAlignment.Center));
            col.Children.Add(Ui.Text(OpenMeteo.Degrees(h.Temperature), 13, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center));
            Grid.SetColumn(col, i);
            hours.Children.Add(col);
        }
        root.Children.Add(hours);
        return root;
    }
}

internal sealed class WeatherWeekBody(WidgetInstance w, WidgetServices s) : WeatherBodyBase(w, s)
{
    private const int Rows = 5;
    public override double BaseWidth => 260;
    public override double BaseHeight => 236;

    protected override UIElement Render(WeatherReport r, DateTime placeNow)
    {
        var b = Brushes;
        var root = new StackPanel { Spacing = 10 };
        var head = new Grid();
        var title = new StackPanel();
        title.Children.Add(Ui.Text(Place, 15, b.Primary, FontWeights.SemiBold));
        title.Children.Add(Ui.Text($"{OpenMeteo.Degrees(r.Now.Temperature)} · {OpenMeteo.Describe(r.Now.Code, r.Now.IsDay)}", 12, b.Secondary));
        head.Children.Add(title);
        var icon = WeatherArt.Icon(r.Now.Code, r.Now.IsDay, 36, b);
        icon.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(icon);
        root.Children.Add(head);

        var days = r.Days.Where(d => d.Date >= placeNow.Date).Take(Rows).ToList();
        if (days.Count == 0) return root;
        double lo = days.Min(d => d.Min), hi = days.Max(d => d.Max), span = Math.Max(1, hi - lo);
        const double barWidth = 84;
        var list = new StackPanel { Spacing = 5 };
        foreach (var d in days)
        {
            var row = new Grid { ColumnSpacing = 8, Height = 24 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(barWidth) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            var name = Ui.Text(Day(d.Date, placeNow), 13, b.Primary, FontWeights.SemiBold);
            name.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(name);
            var pic = WeatherArt.Icon(d.Code, true, 22, b);
            pic.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(pic, 1);
            row.Children.Add(pic);
            var min = Ui.Text(OpenMeteo.Degrees(d.Min), 12, b.Secondary, null, HorizontalAlignment.Right);
            min.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(min, 2);
            row.Children.Add(min);
            var track = new Grid { Height = 5, VerticalAlignment = VerticalAlignment.Center };
            track.Children.Add(new Border { Background = b.Subtle, CornerRadius = new CornerRadius(2.5) });
            track.Children.Add(new Border
            {
                Background = b.Highlight, CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(barWidth * (d.Min - lo) / span, 0, 0, 0), Width = Math.Max(5, barWidth * (d.Max - d.Min) / span),
            });
            Grid.SetColumn(track, 3);
            row.Children.Add(track);
            var max = Ui.Text(OpenMeteo.Degrees(d.Max), 12, b.Primary, FontWeights.SemiBold);
            max.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(max, 4);
            row.Children.Add(max);
            list.Children.Add(row);
        }
        root.Children.Add(list);
        return root;
    }
}
