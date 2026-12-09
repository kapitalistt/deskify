using System.Globalization;

namespace Deskify.Core.Desktop;

public static class Countdown
{
    public static DateTime NextNewYear(DateTime now) => new(now.Year + 1, 1, 1);

    public static DateTime TargetFor(WidgetInstance w, DateTime now) => w.CountdownTarget ?? NextNewYear(now);

    public static string Format(TimeSpan left)
    {
        if (left <= TimeSpan.Zero) return "Now";
        return left.TotalDays >= 1
            ? $"{(int)left.TotalDays}d {left.Hours:00}:{left.Minutes:00}:{left.Seconds:00}"
            : $"{left.Hours:00}:{left.Minutes:00}:{left.Seconds:00}";
    }
}

public enum PomodoroPhase { Focus, Break }

public sealed class PomodoroTimer(int focusMinutes, int breakMinutes)
{
    private DateTime? _startedAt;
    private TimeSpan _elapsedBefore;

    public PomodoroPhase Phase { get; private set; } = PomodoroPhase.Focus;
    public int CompletedFocus { get; private set; }
    public bool Running => _startedAt is not null;
    public TimeSpan Length => TimeSpan.FromMinutes(Phase == PomodoroPhase.Focus ? focusMinutes : breakMinutes);

    public void Start(DateTime now) { if (!Running) _startedAt = now; }

    public void Pause(DateTime now)
    {
        if (_startedAt is { } s) { _elapsedBefore += now - s; _startedAt = null; }
    }

    public void Reset() { _startedAt = null; _elapsedBefore = TimeSpan.Zero; Phase = PomodoroPhase.Focus; }

    public TimeSpan Elapsed(DateTime now) => _elapsedBefore + (_startedAt is { } s ? now - s : TimeSpan.Zero);

    public bool Tick(DateTime now)
    {
        var changed = false;
        while (Elapsed(now) >= Length)
        {
            var over = Elapsed(now) - Length;
            if (Phase == PomodoroPhase.Focus) CompletedFocus++;
            Phase = Phase == PomodoroPhase.Focus ? PomodoroPhase.Break : PomodoroPhase.Focus;
            _elapsedBefore = over;
            if (_startedAt is not null) _startedAt = now;
            changed = true;
        }
        return changed;
    }

    public TimeSpan Remaining(DateTime now) => Length - Elapsed(now) is var r && r > TimeSpan.Zero ? r : TimeSpan.Zero;

    public double Progress(DateTime now) => Math.Clamp(Elapsed(now) / Length, 0, 1);

    public static string Format(TimeSpan t) => t.ToString(t.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss", CultureInfo.InvariantCulture);
}
