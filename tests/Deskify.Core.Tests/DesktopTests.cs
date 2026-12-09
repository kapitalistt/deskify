using Deskify.Core.Desktop;
using Deskify.Core.Launcher;
using Xunit;

namespace Deskify.Core.Tests;

public sealed class DesktopTests
{
    [Fact]
    public void Countdown_formats_and_defaults_to_new_year()
    {
        var now = new DateTime(2026, 12, 9, 10, 0, 0);
        Assert.Equal(new DateTime(2027, 1, 1), Countdown.TargetFor(new WidgetInstance(), now));
        Assert.Equal("22d 14:00:00", Countdown.Format(new DateTime(2027, 1, 1) - now));
        Assert.Equal("01:02:03", Countdown.Format(new TimeSpan(1, 2, 3)));
        Assert.Equal("Now", Countdown.Format(TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public void Pomodoro_runs_pauses_and_switches_phases()
    {
        var t0 = new DateTime(2026, 1, 1, 9, 0, 0);
        var p = new PomodoroTimer(25, 5);
        p.Start(t0);
        Assert.Equal(TimeSpan.FromMinutes(15), p.Remaining(t0.AddMinutes(10)));
        p.Pause(t0.AddMinutes(10));
        Assert.Equal(TimeSpan.FromMinutes(15), p.Remaining(t0.AddMinutes(30)));
        p.Start(t0.AddMinutes(30));
        Assert.True(p.Tick(t0.AddMinutes(46)));
        Assert.Equal(PomodoroPhase.Break, p.Phase);
        Assert.Equal(1, p.CompletedFocus);
        Assert.Equal(TimeSpan.FromMinutes(4), p.Remaining(t0.AddMinutes(46)));
        p.Reset();
        Assert.Equal(PomodoroPhase.Focus, p.Phase);
        Assert.False(p.Running);
    }

    [Fact]
    public void System_stats_sample_reasonable_values()
    {
        var s = new SystemStats();
        s.Sample();
        Thread.Sleep(50);
        s.Sample();
        Assert.InRange(s.CpuPercent, 0, 100);
        Assert.InRange(s.MemoryPercent, 1, 100);
        Assert.True(s.MemoryTotalBytes > 0);
    }

    [Fact]
    public void Launcher_ranks_exact_prefix_initials_and_apps_first()
    {
        LaunchItem[] items =
        [
            new("Visual Studio Code", "a", LaunchKind.App, ""),
            new("Notepad", "b", LaunchKind.App, ""),
            new("notes.txt", "c", LaunchKind.File, ""),
            new("Steam", "d", LaunchKind.App, ""),
            new("Photos from summer", "e", LaunchKind.Folder, ""),
        ];
        Assert.Equal("Visual Studio Code", LauncherIndex.Search(items, "vsc")[0].Name);
        Assert.Equal("Notepad", LauncherIndex.Search(items, "note")[0].Name);
        Assert.Equal("notes.txt", LauncherIndex.Search(items, "note")[1].Name);
        Assert.Equal("Photos from summer", LauncherIndex.Search(items, "summer")[0].Name);
        Assert.Empty(LauncherIndex.Search(items, "zzz"));
        Assert.Empty(LauncherIndex.Search(items, "  "));
    }

    [Fact]
    public void Widget_size_is_clamped()
    {
        Assert.Equal(0.6, DesktopSettings.ClampSize(0.1));
        Assert.Equal(2.0, DesktopSettings.ClampSize(9));
        Assert.Equal(1.25, DesktopSettings.ClampSize(1.249));
    }

    [Fact]
    public void V4_moves_old_widget_style_defaults_but_keeps_picked_values()
    {
        var doc = System.Text.Json.Nodes.JsonNode.Parse("""
            {"appearance":{"widgetStyle":{"background":"#1e1f25","backgroundOpacity":0.72,"borderOpacity":0.3,"cornerRadius":20}}}
            """)!.AsObject();
        Assert.True(Deskify.Core.Settings.DefaultChange.Apply(doc, 3));
        var w = doc["appearance"]!["widgetStyle"]!;
        Assert.Equal("#26272C", (string)w["background"]!);
        Assert.Equal(0.4, (double)w["backgroundOpacity"]!);
        Assert.Equal(0.3, (double)w["borderOpacity"]!);
        Assert.Equal(18, (double)w["cornerRadius"]!);
        Assert.False(Deskify.Core.Settings.DefaultChange.Apply(doc, 4));
    }
}
