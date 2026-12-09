using Deskify.Core.Desktop;
using Deskify.Design.Surfaces;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace Deskify.Desktop;

internal static class FrameClock
{
    private static readonly List<Func<double, bool>> Subscribers = [];
    private static DateTime _last;
    private static bool _hooked;

    public static void Run(Func<double, bool> frame)
    {
        if (Subscribers.Contains(frame)) return;
        Subscribers.Add(frame);
        if (_hooked) return;
        _hooked = true;
        _last = DateTime.Now;
        CompositionTarget.Rendering += OnFrame;
    }

    public static void Stop(Func<double, bool> frame)
    {
        Subscribers.Remove(frame);
        if (Subscribers.Count > 0 || !_hooked) return;
        _hooked = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private static void OnFrame(object? sender, object e)
    {
        var now = DateTime.Now;
        var dt = (now - _last).TotalSeconds;
        if (dt <= 0) return;
        _last = now;
        dt = Math.Min(dt, 0.1);
        foreach (var f in Subscribers.ToArray())
            if (!f(dt)) Stop(f);
    }
}

internal static class MusicBodies
{
    public static WidgetBody Create(WidgetInstance w, WidgetServices services) => w.MusicStyle switch
    {
        MusicStyle.Classic => new ClassicMusicBody(w, services),
        MusicStyle.Mini => new MiniMusicBody(w, services),
        MusicStyle.Cassette => new CassetteMusicBody(w, services),
        MusicStyle.Pulse => new PulseMusicBody(w, services),
        _ => new TurntableMusicBody(w, services),
    };

    public static string TitleOf(MusicStyle s) => s switch
    {
        MusicStyle.Classic => "Classic card",
        MusicStyle.Mini => "Mini bar",
        MusicStyle.Cassette => "Cassette",
        MusicStyle.Pulse => "Pulse visualizer",
        _ => "Turntable",
    };

    public static string DescriptionOf(MusicStyle s) => s switch
    {
        MusicStyle.Classic => "Cover, title, progress and controls.",
        MusicStyle.Mini => "A slim pill with a spinning cover.",
        MusicStyle.Cassette => "A tape whose reels wind as the song plays.",
        MusicStyle.Pulse => "Cover ringed by bars that move with the sound.",
        _ => "A record player: the arm swings in and lowers, the record spins up.",
    };
}

internal abstract class MusicBodyBase(WidgetInstance w, WidgetServices services) : WidgetBody
{
    private int _version = -1;
    private bool? _playing;
    private Func<double, bool>? _frame;
    protected readonly List<FontIcon> PlayIcons = [];

    protected WidgetInstance W => w;
    protected MediaWatcher Media => services.Media;
    protected bool Playing => Media.IsPlaying;
    protected string TitleText => string.IsNullOrEmpty(Media.Title) ? "Nothing playing" : Media.Title;

    protected void Reset()
    {
        _version = -1;
        _playing = null;
        PlayIcons.Clear();
    }

    public override void Tick(DateTime now)
    {
        var m = Media;
        if (_playing != m.IsPlaying)
        {
            _playing = m.IsPlaying;
            foreach (var i in PlayIcons) i.Glyph = m.IsPlaying ? "" : "";
            PlayingChanged(m.IsPlaying);
        }
        if (_version != m.Version)
        {
            _version = m.Version;
            TrackChanged();
        }
        Update(now);
    }

    protected virtual void PlayingChanged(bool playing) { }
    protected virtual void TrackChanged() { }
    protected virtual void Update(DateTime now) { }

    protected virtual bool Frame(double dt) => false;

    protected void Animate()
    {
        _frame ??= Frame;
        FrameClock.Run(_frame);
    }

    public override void Dispose()
    {
        if (_frame is not null) FrameClock.Stop(_frame);
    }

    protected Brush Cover(Color fallback) =>
        Media.Thumbnail is { } art ? new ImageBrush { ImageSource = art, Stretch = Stretch.UniformToFill } : new SolidColorBrush(fallback);

    protected async void Toggle()
    {
        await Media.TogglePlayPauseAsync();
        await Task.Delay(250);
        Tick(DateTime.Now);
    }

    protected Button PlayButton(double glyph = 15, double box = 36)
    {
        var b = Ui.IconButton("", "Play or pause", glyph, box);
        PlayIcons.Add((FontIcon)b.Content);
        b.Click += (_, _) => Toggle();
        return b;
    }

    protected Button SkipButton(bool next, double glyph = 12, double box = 30)
    {
        var b = Ui.IconButton(next ? "" : "", next ? "Next" : "Previous", glyph, box);
        b.Click += async (_, _) => { if (next) await Media.NextAsync(); else await Media.PreviousAsync(); };
        return b;
    }

    protected Button ClickArea(UIElement content, string name)
    {
        var b = new Button { Content = content, Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = new SolidColorBrush(Colors.Transparent) };
        b.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Colors.Transparent);
        b.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Colors.Transparent);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, name);
        ToolTipService.SetToolTip(b, name);
        b.Click += (_, _) => Toggle();
        return b;
    }

    protected static string Time(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    protected static double Approach(double value, double target, double maxStep) =>
        Math.Abs(target - value) <= maxStep ? target : value + Math.Sign(target - value) * maxStep;
}


internal sealed class TurntableMusicBody(WidgetInstance w, WidgetServices services) : MusicBodyBase(w, services)
{
    private const double CardW = 214, CardH = 164, Disc = 132, PivotX = 186, PivotY = 24;
    private const double RestAngle = 0, LeadInAngle = 21, RunOutAngle = 34, SpinDegPerSec = 200;
    private RotateTransform _spin = null!, _arm = null!;
    private ScaleTransform _headLift = null!;
    private TranslateTransform _shadowOffset = null!;
    private Ellipse _label = null!, _shadow = null!, _led = null!;
    private TextBlock _title = null!, _artist = null!;
    private SurfaceBrushes _b = null!;
    private double _speed, _armAngle = RestAngle, _lift = 1;
    private bool _cueing;

    public override double BaseWidth => 222;
    public override double BaseHeight => W.ShowTitle ? 218 : 172;
    public override double BasePadding => 4;
    public override bool Frameless => true;

    public override UIElement Build(SurfaceBrushes b)
    {
        Reset();
        _b = b;
        var card = Ui.Tile(Card ?? b, 18);
        card.Width = CardW;
        card.Height = CardH;
        card.HorizontalAlignment = HorizontalAlignment.Center;
        var deck = new Canvas { Width = CardW, Height = CardH };

        var platter = new Grid { Width = Disc + 8, Height = Disc + 8 };
        platter.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromArgb(255, 0x3A, 0x3B, 0x40)) });
        var record = new Grid { Width = Disc, Height = Disc };
        record.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromArgb(255, 0x10, 0x10, 0x13)) });
        foreach (var inset in new[] { 7.0, 14, 21, 28, 35 })
            record.Children.Add(new Ellipse { Margin = new Thickness(inset), Stroke = new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)), StrokeThickness = 0.7 });
        record.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = Ui.Arc(Disc / 2, Disc / 2, Disc / 2 - 18, 0.12), Stroke = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)),
            StrokeThickness = 1.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        });
        _label = new Ellipse { Width = 50, Height = 50 };
        record.Children.Add(_label);
        record.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = new SolidColorBrush(Color.FromArgb(255, 0xD8, 0xD9, 0xDE)) });
        _spin = new RotateTransform { CenterX = Disc / 2, CenterY = Disc / 2 };
        record.RenderTransform = _spin;
        record.HorizontalAlignment = HorizontalAlignment.Center;
        record.VerticalAlignment = VerticalAlignment.Center;
        platter.Children.Add(record);
        var sheen = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0.1, 0), EndPoint = new Windows.Foundation.Point(0.9, 1) };
        sheen.GradientStops.Add(new GradientStop { Offset = 0, Color = Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF) });
        sheen.GradientStops.Add(new GradientStop { Offset = 0.45, Color = Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF) });
        sheen.GradientStops.Add(new GradientStop { Offset = 0.75, Color = Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF) });
        platter.Children.Add(new Ellipse { Width = Disc, Height = Disc, Fill = sheen, IsHitTestVisible = false });
        var recordButton = ClickArea(platter, "Play or pause");
        recordButton.CornerRadius = new CornerRadius((Disc + 8) / 2);
        Canvas.SetLeft(recordButton, 10);
        Canvas.SetTop(recordButton, 10);
        deck.Children.Add(recordButton);

        var arm = new Canvas();
        var counter = new Border { Width = 12, Height = 9, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(255, 0x8C, 0x8E, 0x96)) };
        Canvas.SetLeft(counter, PivotX - 6);
        Canvas.SetTop(counter, PivotY - 17);
        arm.Children.Add(counter);
        var tube = new SolidColorBrush(Color.FromArgb(255, 0xDC, 0xDE, 0xE4));
        arm.Children.Add(new Line { X1 = PivotX, Y1 = PivotY, X2 = PivotX - 4, Y2 = PivotY + 70, Stroke = tube, StrokeThickness = 2.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        arm.Children.Add(new Line { X1 = PivotX - 4, Y1 = PivotY + 70, X2 = PivotX - 20, Y2 = PivotY + 88, Stroke = tube, StrokeThickness = 2.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        _shadowOffset = new TranslateTransform();
        _shadow = new Ellipse { Width = 12, Height = 8, Fill = new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), RenderTransform = _shadowOffset };
        Canvas.SetLeft(_shadow, PivotX - 29);
        Canvas.SetTop(_shadow, PivotY + 88);
        arm.Children.Add(_shadow);
        var head = new Grid { Width = 10, Height = 16 };
        head.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = tube });
        head.Children.Add(new Border { Width = 2, Height = 4, Background = new SolidColorBrush(Color.FromArgb(255, 0x30, 0x31, 0x36)), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -3) });
        _headLift = new ScaleTransform { CenterX = 5, CenterY = 8 };
        head.RenderTransform = new TransformGroup { Children = { new RotateTransform { Angle = 42, CenterX = 5, CenterY = 8 }, _headLift } };
        Canvas.SetLeft(head, PivotX - 27);
        Canvas.SetTop(head, PivotY + 82);
        arm.Children.Add(head);
        _arm = new RotateTransform { CenterX = PivotX, CenterY = PivotY };
        arm.RenderTransform = _arm;
        deck.Children.Add(arm);
        var pivot = new Ellipse { Width = 20, Height = 20, Fill = new SolidColorBrush(Color.FromArgb(255, 0x55, 0x57, 0x5E)), Stroke = tube, StrokeThickness = 1.5 };
        Canvas.SetLeft(pivot, PivotX - 10);
        Canvas.SetTop(pivot, PivotY - 10);
        deck.Children.Add(pivot);

        _led = new Ellipse { Width = 5, Height = 5 };
        Canvas.SetLeft(_led, 18);
        Canvas.SetTop(_led, CardH - 13);
        deck.Children.Add(_led);
        var rpm = Ui.Text("33", 9, b.Secondary, FontWeights.SemiBold);
        Canvas.SetLeft(rpm, 27);
        Canvas.SetTop(rpm, CardH - 17);
        deck.Children.Add(rpm);
        var skip = new StackPanel { Orientation = Orientation.Horizontal, Children = { SkipButton(false, 10, 24), SkipButton(true, 10, 24) } };
        Canvas.SetLeft(skip, CardW - 56);
        Canvas.SetTop(skip, CardH - 28);
        deck.Children.Add(skip);
        card.Child = deck;

        _title = Ui.Text("", 14, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
        _artist = Ui.Text("", 11, b.Secondary, FontWeights.SemiBold, HorizontalAlignment.Center);
        Apply();
        if (!W.ShowTitle) return card;
        return new StackPanel { Spacing = 1, Children = { card, new Border { Height = 8 }, _title, _artist } };
    }

    protected override void TrackChanged()
    {
        _label.Fill = Cover(Color.FromArgb(255, 0xC9, 0xCB, 0xD2));
        _title.Text = TitleText;
        _artist.Text = Media.Artist;
    }

    protected override void PlayingChanged(bool playing)
    {
        _led.Fill = playing ? new SolidColorBrush(Color.FromArgb(255, 0x5B, 0xE3, 0x7A)) : new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF));
        Animate();
    }

    protected override bool Frame(double dt)
    {
        var playing = Playing;
        if (playing)
        {
            _speed = Approach(_speed, SpinDegPerSec, SpinDegPerSec * dt / 1.6);
            var groove = LeadInAngle + (RunOutAngle - LeadInAngle) * Media.Progress;
            if (_lift < 1 && Math.Abs(groove - _armAngle) > 2) _cueing = true;
            if (_cueing || _lift >= 0.999)
            {
                _lift = Approach(_lift, 1, dt / 0.3);
                if (_lift >= 1) _armAngle = Approach(_armAngle, groove, 32 * dt);
                if (_lift >= 1 && _armAngle == groove) _cueing = false;
            }
            if (!_cueing && _armAngle == groove && _speed > SpinDegPerSec * 0.5) _lift = Approach(_lift, 0, dt / 0.7);
            else if (!_cueing && _lift < 1) _armAngle = Approach(_armAngle, groove, 4 * dt);
        }
        else
        {
            _cueing = false;
            _lift = Approach(_lift, 1, dt / 0.35);
            if (_lift >= 1) _armAngle = Approach(_armAngle, RestAngle, 34 * dt);
            _speed = Approach(_speed, 0, SpinDegPerSec * dt / 2.4);
        }
        _spin.Angle = (_spin.Angle + _speed * dt) % 360;
        Apply();
        return _speed > 0 || _lift != (playing ? 0 : 1) || (!playing && _armAngle != RestAngle);
    }

    private void Apply()
    {
        _arm.Angle = _armAngle;
        var s = 1 + 0.32 * _lift;
        _headLift.ScaleX = _headLift.ScaleY = s;
        _shadowOffset.X = 1 + 6 * _lift;
        _shadowOffset.Y = 1 + 8 * _lift;
        _shadow.Opacity = 0.8 - 0.5 * _lift;
    }
}


internal sealed class ClassicMusicBody(WidgetInstance w, WidgetServices services) : MusicBodyBase(w, services)
{
    private Border _art = null!;
    private TextBlock _title = null!, _artist = null!, _elapsed = null!, _left = null!;
    private Grid _track = null!;
    private Border _fill = null!;

    public override double BaseWidth => 330;
    public override double BaseHeight => 132;
    public override double BasePadding => 14;

    public override UIElement Build(SurfaceBrushes b)
    {
        Reset();
        _art = new Border { Width = 104, Height = 104, CornerRadius = new CornerRadius(14), Background = b.Subtle };
        _title = Ui.Text("", 15, b.Primary, FontWeights.SemiBold);
        _artist = Ui.Text("", 12, b.Secondary);
        (_track, _fill) = Ui.Bar(b, 4);
        _track.Margin = new Thickness(0, 8, 0, 3);
        _elapsed = Ui.Text("", 10, b.Secondary);
        _left = Ui.Text("", 10, b.Secondary, align: HorizontalAlignment.Right);
        var times = new Grid { Children = { _elapsed, _left } };
        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 4, Margin = new Thickness(0, 2, 0, 0),
            Children = { SkipButton(false), PlayButton(16, 36), SkipButton(true) },
        };
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _artist, _track, times, controls } };
        var grid = new Grid { ColumnSpacing = 14 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(_art);
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);
        return grid;
    }

    protected override void TrackChanged()
    {
        _art.Background = Cover(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
        _title.Text = TitleText;
        _artist.Text = Media.Artist;
    }

    protected override void Update(DateTime now)
    {
        var known = Media.Duration > TimeSpan.Zero;
        _track.Opacity = known ? 1 : 0.35;
        Ui.SetBar(_track, _fill, Media.Progress);
        _elapsed.Text = known ? Time(Media.Position) : "";
        _left.Text = known ? "-" + Time(Media.Duration - Media.Position) : "";
    }
}


internal sealed class MiniMusicBody(WidgetInstance w, WidgetServices services) : MusicBodyBase(w, services)
{
    private Ellipse _cover = null!;
    private RotateTransform _spin = null!;
    private TextBlock _title = null!, _artist = null!;
    private double _speed;

    public override double BaseWidth => 280;
    public override double BaseHeight => 60;
    public override double BasePadding => 9;
    public override double? CornerRadius => 30;

    public override UIElement Build(SurfaceBrushes b)
    {
        Reset();
        _cover = new Ellipse { Width = 42, Height = 42 };
        _spin = new RotateTransform { CenterX = 21, CenterY = 21 };
        _cover.RenderTransform = _spin;
        var disc = new Grid { Width = 42, Height = 42, Children = { _cover, new Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush(Color.FromArgb(0xC0, 0x12, 0x12, 0x15)) } } };
        _title = Ui.Text("", 13, b.Primary, FontWeights.SemiBold);
        _artist = Ui.Text("", 11, b.Secondary);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _artist } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { PlayButton(14, 34), SkipButton(true, 11, 30) } };
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(disc);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        Grid.SetColumn(buttons, 2);
        grid.Children.Add(buttons);
        return grid;
    }

    protected override void TrackChanged()
    {
        _cover.Fill = Cover(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        _title.Text = TitleText;
        _artist.Text = Media.Artist;
        _artist.Visibility = string.IsNullOrEmpty(Media.Artist) ? Visibility.Collapsed : Visibility.Visible;
    }

    protected override void PlayingChanged(bool playing) => Animate();

    protected override bool Frame(double dt)
    {
        _speed = Approach(_speed, Playing ? 60 : 0, 60 * dt);
        _spin.Angle = (_spin.Angle + _speed * dt) % 360;
        return _speed > 0 || Playing;
    }
}


internal sealed class CassetteMusicBody(WidgetInstance w, WidgetServices services) : MusicBodyBase(w, services)
{
    private const double ShellW = 244, ShellH = 154, ReelY = 92, ReelGap = 92, HubR = 11, TapeMin = 14, TapeMax = 30;
    private readonly Ellipse[] _tape = new Ellipse[2];
    private readonly RotateTransform[] _hub = new RotateTransform[2];
    private TextBlock _title = null!, _artist = null!;
    private double _speed;

    public override double BaseWidth => ShellW + 8;
    public override double BaseHeight => ShellH + 8;
    public override double BasePadding => 4;
    public override double? CornerRadius => 14;

    public override UIElement Build(SurfaceBrushes b)
    {
        Reset();
        var c = new Canvas { Width = ShellW, Height = ShellH };
        foreach (var (x, y) in new[] { (8.0, 8.0), (ShellW - 16, 8.0), (8.0, ShellH - 16), (ShellW - 16, ShellH - 16) })
        {
            var screw = new Ellipse { Width = 8, Height = 8, Fill = b.Subtle };
            Canvas.SetLeft(screw, x);
            Canvas.SetTop(screw, y);
            c.Children.Add(screw);
        }
        var label = new Grid { Width = ShellW - 40, Height = 112 };
        label.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(0xF2, 0xEC, 0xE6, 0xD8)) });
        var stripes = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 10), Spacing = 2 };
        stripes.Children.Add(new Border { Height = 4, Background = new SolidColorBrush(Color.FromArgb(255, 0xE4, 0x6F, 0x4B)) });
        stripes.Children.Add(new Border { Height = 4, Background = new SolidColorBrush(Color.FromArgb(255, 0xF0, 0xB4, 0x4C)) });
        label.Children.Add(stripes);
        var ink = new SolidColorBrush(Color.FromArgb(255, 0x24, 0x2A, 0x4A));
        _title = new TextBlock { FontFamily = new FontFamily("Ink Free, Segoe Print, Segoe UI"), FontSize = 15, Foreground = ink, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold };
        _artist = new TextBlock { FontFamily = new FontFamily("Ink Free, Segoe Print, Segoe UI"), FontSize = 11, Foreground = ink, Opacity = 0.75, TextTrimming = TextTrimming.CharacterEllipsis };
        label.Children.Add(new StackPanel { Margin = new Thickness(12, 7, 12, 0), Children = { _title, _artist } });
        Canvas.SetLeft(label, 20);
        Canvas.SetTop(label, 12);
        c.Children.Add(label);

        var window = new Border { Width = 150, Height = 50, CornerRadius = new CornerRadius(25), Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x1A, 0x1A, 0x1E)) };
        Canvas.SetLeft(window, (ShellW - 150) / 2);
        Canvas.SetTop(window, ReelY - 25);
        c.Children.Add(window);
        for (var i = 0; i < 2; i++)
        {
            var cx = ShellW / 2 + (i == 0 ? -ReelGap / 2 : ReelGap / 2);
            _tape[i] = new Ellipse { Fill = new SolidColorBrush(Color.FromArgb(255, 0x3A, 0x2A, 0x22)), Tag = cx };
            c.Children.Add(_tape[i]);
            var hub = new Canvas { Width = HubR * 2, Height = HubR * 2 };
            hub.Children.Add(new Ellipse { Width = HubR * 2, Height = HubR * 2, Fill = new SolidColorBrush(Color.FromArgb(255, 0xEE, 0xEF, 0xF2)) });
            hub.Children.Add(new Ellipse { Width = 10, Height = 10, Margin = new Thickness(HubR - 5, HubR - 5, 0, 0), Fill = new SolidColorBrush(Color.FromArgb(255, 0x1A, 0x1A, 0x1E)) });
            for (var t = 0; t < 6; t++)
            {
                var p1 = Ui.OnCircle(HubR, HubR, 5, t / 6.0);
                var p2 = Ui.OnCircle(HubR, HubR, 8, t / 6.0);
                hub.Children.Add(new Line { X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y, Stroke = new SolidColorBrush(Color.FromArgb(255, 0x1A, 0x1A, 0x1E)), StrokeThickness = 2 });
            }
            _hub[i] = new RotateTransform { CenterX = HubR, CenterY = HubR };
            hub.RenderTransform = _hub[i];
            Canvas.SetLeft(hub, cx - HubR);
            Canvas.SetTop(hub, ReelY - HubR);
            c.Children.Add(hub);
        }
        SetTape(0);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { SkipButton(false, 10, 26), PlayButton(11, 26), SkipButton(true, 10, 26) } };
        Canvas.SetLeft(buttons, (ShellW - 82) / 2);
        Canvas.SetTop(buttons, ShellH - 30);
        c.Children.Add(buttons);

        var tape = ClickArea(c, "Play or pause");
        tape.CornerRadius = new CornerRadius(12);
        return tape;
    }

    private void SetTape(double progress)
    {
        for (var i = 0; i < 2; i++)
        {
            var share = i == 0 ? 1 - progress : progress;
            var r = TapeMin + (TapeMax - TapeMin) * Math.Sqrt(share);
            var cx = (double)_tape[i].Tag;
            _tape[i].Width = _tape[i].Height = r * 2;
            Canvas.SetLeft(_tape[i], cx - r);
            Canvas.SetTop(_tape[i], ReelY - r);
        }
    }

    protected override void TrackChanged()
    {
        _title.Text = TitleText;
        _artist.Text = Media.Artist;
    }

    protected override void PlayingChanged(bool playing) => Animate();
    protected override void Update(DateTime now) => SetTape(Media.Progress);

    protected override bool Frame(double dt)
    {
        _speed = Approach(_speed, Playing ? 150 : 0, 300 * dt);
        var p = Media.Progress;
        _hub[0].Angle = (_hub[0].Angle + _speed * dt * (0.7 + 0.6 * p)) % 360;
        _hub[1].Angle = (_hub[1].Angle + _speed * dt * (1.3 - 0.6 * p)) % 360;
        return _speed > 0 || Playing;
    }
}


internal sealed class PulseMusicBody(WidgetInstance w, WidgetServices services) : MusicBodyBase(w, services)
{
    private const int Bars = 48;
    private const double Size = 206, C = Size / 2, Inner = 66, MinBar = 3, MaxBar = 30;
    private readonly Line[] _bars = new Line[Bars];
    private readonly double[] _levels = new double[Bars];
    private readonly double[] _phase = new double[Bars];
    private readonly double[] _freq = new double[Bars];
    private Ellipse _cover = null!, _glow = null!;
    private ScaleTransform _glowScale = null!;
    private TextBlock _title = null!, _artist = null!;
    private double _t, _peak, _ceiling = 0.04;

    public override double BaseWidth => 222;
    public override double BaseHeight => W.ShowTitle ? 262 : 222;
    public override double BasePadding => 8;
    public override bool Frameless => true;

    public override UIElement Build(SurfaceBrushes b)
    {
        Reset();
        var rnd = new Random(7);
        for (var i = 0; i < Bars; i++) { _phase[i] = rnd.NextDouble() * Math.PI * 2; _freq[i] = 2.5 + rnd.NextDouble() * 5; }
        var canvas = new Canvas { Width = Size, Height = Size };
        for (var i = 0; i < Bars; i++)
        {
            _bars[i] = new Line { Stroke = b.Primary, StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Opacity = 0.85 };
            canvas.Children.Add(_bars[i]);
        }
        _glowScale = new ScaleTransform { CenterX = Inner, CenterY = Inner };
        _glow = new Ellipse { Width = Inner * 2, Height = Inner * 2, Stroke = b.Highlight, StrokeThickness = 2, RenderTransform = _glowScale, Opacity = 0.4 };
        Canvas.SetLeft(_glow, C - Inner);
        Canvas.SetTop(_glow, C - Inner);
        canvas.Children.Add(_glow);
        _cover = new Ellipse { Width = Inner * 2 - 12, Height = Inner * 2 - 12 };
        var coverButton = ClickArea(_cover, "Play or pause");
        coverButton.CornerRadius = new CornerRadius(Inner);
        Canvas.SetLeft(coverButton, C - Inner + 6);
        Canvas.SetTop(coverButton, C - Inner + 6);
        canvas.Children.Add(coverButton);
        DrawBars();

        _title = Ui.Text("", 14, b.Primary, FontWeights.SemiBold, HorizontalAlignment.Center);
        _artist = Ui.Text("", 11, b.Secondary, FontWeights.SemiBold, HorizontalAlignment.Center);
        var ring = new Grid { Width = Size, Height = Size, HorizontalAlignment = HorizontalAlignment.Center, Children = { canvas } };
        if (!W.ShowTitle) return ring;
        return new StackPanel { Spacing = 1, Children = { ring, new Border { Height = 4 }, _title, _artist } };
    }

    protected override void TrackChanged()
    {
        _cover.Fill = Cover(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
        _title.Text = TitleText;
        _artist.Text = Media.Artist;
    }

    protected override void PlayingChanged(bool playing) => Animate();

    protected override bool Frame(double dt)
    {
        _t += dt;
        var raw = Playing ? AudioLevel.Peak() : 0;
        _ceiling = Math.Max(Math.Max(raw, 0.04), _ceiling - dt * 0.04);
        var peak = Math.Clamp(raw / _ceiling, 0, 1) * (raw > 0.002 ? 1 : 0);
        _peak = peak > _peak ? peak : Math.Max(peak, _peak - dt * 1.6);
        var settled = true;
        for (var i = 0; i < Bars; i++)
        {
            var shape = 0.45 + 0.55 * (0.5 + 0.5 * Math.Sin(_t * _freq[i] + _phase[i]));
            var target = Math.Pow(_peak, 0.7) * shape;
            _levels[i] = target > _levels[i] ? _levels[i] + (target - _levels[i]) * Math.Min(1, dt * 18) : Math.Max(target, _levels[i] - dt * 1.8);
            if (_levels[i] > 0.002) settled = false;
        }
        DrawBars();
        _glowScale.ScaleX = _glowScale.ScaleY = 1 + _peak * 0.06;
        _glow.Opacity = 0.25 + _peak * 0.6;
        return Playing || !settled;
    }

    private void DrawBars()
    {
        for (var i = 0; i < Bars; i++)
        {
            var f = i / (double)Bars;
            var a = Ui.OnCircle(C, C, Inner + 6, f);
            var e = Ui.OnCircle(C, C, Inner + 6 + MinBar + (MaxBar - MinBar) * _levels[i], f);
            var bar = _bars[i];
            bar.X1 = a.X; bar.Y1 = a.Y; bar.X2 = e.X; bar.Y2 = e.Y;
        }
    }
}
