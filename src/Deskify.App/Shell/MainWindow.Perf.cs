using Deskify.Core.Logging;
using Deskify.Design.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Deskify.Shell;

public sealed partial class MainWindow
{
    private void StartPerfProbeIfAsked()
    {
        if (Environment.GetEnvironmentVariable("DESKIFY_PERFTEST") != "1") return;
        _ = RunPerfProbe();
    }

    private async Task RunPerfProbe()
    {
        await Task.Delay(5000);
        var intervals = new List<double>();
        var last = 0.0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        void OnFrame(object? s, object e)
        {
            var now = watch.Elapsed.TotalMilliseconds;
            if (last > 0) intervals.Add(now - last);
            last = now;
        }

        async Task Measure(string name, Action act, int ms)
        {
            intervals.Clear();
            last = 0;
            CompositionTarget.Rendering += OnFrame;
            var t0 = watch.Elapsed.TotalMilliseconds;
            act();
            await Task.Delay(ms);
            CompositionTarget.Rendering -= OnFrame;
            var took = watch.Elapsed.TotalMilliseconds - t0;
            if (intervals.Count == 0) { Log.Info("Perf", $"{name}: no frames"); return; }
            var sorted = intervals.OrderBy(x => x).ToList();
            Log.Info("Perf", $"{name}: {intervals.Count} frames in {took:0} ms = {intervals.Count * 1000 / took:0} fps · median {sorted[sorted.Count / 2]:0.0} ms · worst {sorted[^1]:0.0} ms · over 20 ms: {intervals.Count(x => x > 20)}");
        }

        Log.Info("Perf", $"Screen refresh {Deskify.Services.RenderPacer.ScreenHz} Hz.");
        await Measure("idle", () => { }, 1000);
        await Measure("sidebar collapse", () => SetSidebarCollapsed(true, animate: true), 600);
        await Measure("sidebar expand", () => SetSidebarCollapsed(false, animate: true), 600);
        await Measure("open Nimbus › Panels", () => Navigate("nimbus/panels"), 900);
        await Measure("open Tweaks", () => Navigate(_app.Modules.All.First(m => m.Id == "tweaks").Pages[0].Id), 900);
        await Measure("open Nimbus › Look", () => Navigate("nimbus/colors"), 900);
        await Measure("open Nimbus › Panels again", () => Navigate("nimbus/panels"), 900);
        var card = Descendants<FoldingCard>((FrameworkElement)ContentFrame.Content).FirstOrDefault();
        if (card is not null)
        {
            await Measure("expand a module card", () => card.SetExpanded(true, true), 600);
            await Measure("collapse it", () => card.SetExpanded(false, true), 600);
        }
        var scroller = Descendants<ScrollViewer>((FrameworkElement)ContentFrame.Content).FirstOrDefault();
        if (scroller is not null)
        {
            await Measure("scroll down", () => scroller.ChangeView(null, scroller.VerticalOffset + 900, null, false), 700);
            await Measure("scroll up", () => scroller.ChangeView(null, 0, null, false), 700);
        }
        await Measure("sidebar section toggle", () => _sidebar.ToggleFirstSectionForProbe(), 600);
        await Measure("sidebar section toggle back", () => _sidebar.ToggleFirstSectionForProbe(), 600);
        if (_app.Nimbus is { Running: true } nimbus)
        {
            var f0 = nimbus.FramesDrawn;
            var ms0 = nimbus.FrameMsTotal;
            var t0 = watch.Elapsed.TotalSeconds;
            nimbus.PlayIntro();
            await Task.Delay(300);
            var fps = (nimbus.FramesDrawn - f0) / (watch.Elapsed.TotalSeconds - t0);
            var frames = nimbus.FramesDrawn - f0;
            Log.Info("Perf", $"Nimbus panels during the intro: {fps:0} frames/s (setting {nimbus.FpsSetting}), {(nimbus.FrameMsTotal - ms0) / Math.Max(1, frames):0.0} ms to draw a frame.");
        }
        Log.Info("Perf", "Done.");
    }
}
