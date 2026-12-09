using System.Diagnostics;
using System.Runtime.InteropServices;
using Deskify.Core.Logging;

namespace Deskify.Core.Nimbus.Sensors;

public sealed class FpsSensor : IDisposable
{
    private Process? _process;
    private readonly Dictionary<uint, Queue<(long At, double Ms)>> _frames = [];
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;

    public string? Status { get; private set; }

    public static IEnumerable<string> Folders =>
    [
        Path.Combine(AppPaths.Root, "tools"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nimbus", "tools"),
    ];

    public static string? FindPresentMon() =>
        Folders.Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "PresentMon*.exe"))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).LastOrDefault();

    public void Start()
    {
        if (_cts is not null) return;
        var exe = FindPresentMon();
        if (exe is null) { Status = "Needs PresentMon"; return; }
        _cts = new CancellationTokenSource();
        try
        {
            _process = Process.Start(new ProcessStartInfo(exe,
                "--output_stdout --stop_existing_session --session_name DeskifyFPS --no_console_stats --v1_metrics")
            {
                UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
            });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Status = "PresentMon could not start";
            Log.Warn("Nimbus", "PresentMon could not start.", ex);
            return;
        }
        if (_process is null) return;
        Status = null;
        var token = _cts.Token;
        _ = Task.Run(() => ReadLoop(_process, token), token);
    }

    private void ReadLoop(Process p, CancellationToken ct)
    {
        int pidCol = -1, msCol = -1;
        try
        {
            string? line;
            while (!ct.IsCancellationRequested && (line = p.StandardOutput.ReadLine()) is not null)
            {
                var cells = line.Split(',');
                if (pidCol < 0)
                {
                    pidCol = Array.IndexOf(cells, "ProcessID");
                    foreach (var name in new[] { "MsBetweenPresents", "FrameTime", "msBetweenPresents" })
                        if ((msCol = Array.IndexOf(cells, name)) >= 0) break;
                    if (msCol < 0) pidCol = -1;
                    continue;
                }
                if (cells.Length <= Math.Max(pidCol, msCol)
                    || !uint.TryParse(cells[pidCol], out var pid)
                    || !double.TryParse(cells[msCol], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ms))
                    continue;
                var now = Environment.TickCount64;
                lock (_gate)
                {
                    if (!_frames.TryGetValue(pid, out var q)) _frames[pid] = q = new();
                    q.Enqueue((now, ms));
                    while (q.Count > 0 && now - q.Peek().At > 1000) q.Dequeue();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException) { }
        if (!ct.IsCancellationRequested) Status = "PresentMon stopped (may need admin rights)";
    }

    public double? Read()
    {
        var now = Environment.TickCount64;
        GetWindowThreadProcessId(GetForegroundWindow(), out var fg);
        lock (_gate)
        {
            foreach (var pid in _frames.Where(f => f.Value.Count == 0 || now - f.Value.Last().At > 5000).Select(f => f.Key).ToList())
                _frames.Remove(pid);
            if (!_frames.TryGetValue(fg, out var q)) return null;
            while (q.Count > 0 && now - q.Peek().At > 1000) q.Dequeue();
            if (q.Count < 3) return null;
            var avg = q.Average(f => f.Ms);
            return avg > 0 ? 1000 / avg : null;
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts = null;
        try { if (_process is { HasExited: false }) _process.Kill(); } catch (Exception) {  }
        _process?.Dispose();
        _process = null;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
