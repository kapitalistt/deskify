using Deskify.Core.Desktop;
using Deskify.Design.Surfaces;
using Microsoft.UI.Xaml;

namespace Deskify.Desktop;

public abstract class WidgetBody
{
    public abstract double BaseWidth { get; }
    public abstract double BaseHeight { get; }
    public virtual double BasePadding => 16;
    public virtual bool Frameless => false;
    public virtual double? CornerRadius => null;
    public SurfaceBrushes? Card { get; set; }

    public abstract UIElement Build(SurfaceBrushes brushes);

    public virtual void Tick(DateTime now) { }

    public virtual void Dispose() { }

    public static WidgetBody Create(WidgetInstance w, WidgetServices services) => WidgetDesigns.Create(w, services) ?? w.Kind switch
    {
        WidgetKind.Clock => new ClockBody(w),
        WidgetKind.AnalogClock => new AnalogClockBody(w),
        WidgetKind.Calendar => new CalendarBody(w),
        WidgetKind.Note => new NoteBody(w, services),
        WidgetKind.Countdown => new CountdownBody(w),
        WidgetKind.Pomodoro => new PomodoroBody(w),
        WidgetKind.SystemMonitor => new SystemMonitorBody(services),
        WidgetKind.Music => MusicBodies.Create(w, services),
        WidgetKind.RingClock => new RingClockBody(w),
        WidgetKind.Apps => new AppsBody(w),
        _ => new ClockBody(w),
    };

    public static string TitleOf(WidgetKind k) => k switch
    {
        WidgetKind.Clock => "Clock",
        WidgetKind.AnalogClock => "Analog clock",
        WidgetKind.Calendar => "Calendar",
        WidgetKind.Note => "Note",
        WidgetKind.Countdown => "Countdown",
        WidgetKind.Pomodoro => "Focus timer",
        WidgetKind.SystemMonitor => "System monitor",
        WidgetKind.Music => "Music",
        WidgetKind.RingClock => "Ring clock",
        WidgetKind.Apps => "App tiles",
        WidgetKind.Weather => "Weather",
        _ => k.ToString(),
    };

    public static string GlyphOf(WidgetKind k) => k switch
    {
        WidgetKind.Clock => "",
        WidgetKind.AnalogClock => "",
        WidgetKind.Calendar => "",
        WidgetKind.Note => "",
        WidgetKind.Countdown => "",
        WidgetKind.Pomodoro => "",
        WidgetKind.SystemMonitor => "",
        WidgetKind.Music => "",
        WidgetKind.RingClock => "",
        WidgetKind.Apps => "",
        WidgetKind.Weather => "",
        _ => "",
    };

    public static string DescriptionOf(WidgetKind k) => k switch
    {
        WidgetKind.Clock => "Time and date, optional seconds.",
        WidgetKind.AnalogClock => "A round clock face with hands.",
        WidgetKind.Calendar => "This month, today highlighted.",
        WidgetKind.Note => "A one-line note you click and type into.",
        WidgetKind.Countdown => "Days, hours, minutes to New Year or any date.",
        WidgetKind.Pomodoro => "Focus and break timer.",
        WidgetKind.SystemMonitor => "CPU and memory use.",
        WidgetKind.Music => "What's playing: turntable, card, mini bar, cassette or visualizer.",
        WidgetKind.RingClock => "Time inside a ring of second ticks.",
        WidgetKind.Apps => "Up to four apps on one tile.",
        WidgetKind.Weather => "Now, the next hours or the week, from Open-Meteo.",
        _ => "",
    };
}

public sealed class WidgetServices
{
    public SystemStats Stats { get; } = new();
    public MediaWatcher Media { get; } = new();
    public WeatherService Weather { get; } = new();
    public required Action<WidgetInstance> Save { get; init; }
}
