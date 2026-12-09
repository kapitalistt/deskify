using System.Text.Json;
using Deskify.Core.Logging;

namespace Deskify.Core.Tweaks.Windhawk;

public sealed class WindhawkBackend(Func<string, string, Task<int?>> runElevated, string workDir, string backupsDir,
    Func<WindhawkInstall?>? detect = null, Func<WindhawkInstall, IModStore>? openStore = null) : ITweakBackend
{
    private const string Src = "Windhawk";
    private readonly Func<WindhawkInstall?> _detect = detect ?? WindhawkInstall.Detect;
    private readonly Func<WindhawkInstall, IModStore> _openStore = openStore ?? (i => new RegistryModStore(i.RegistryKey, writable: false));

    public string Id => "windhawk";
    public string Name => "Windhawk";

    public static readonly Uri DownloadPage = new("https://windhawk.net/");

    public WindhawkInstall? Install => _detect();

    public BackendStatus GetStatus()
    {
        try
        {
            var install = _detect();
            if (install is null)
                return new(BackendAvailability.NotInstalled, null, false, null, "Windhawk is not installed.");
            if (install.Portable)
                return new(BackendAvailability.Unsupported, install.EngineVersion, WindhawkInstall.IsRunning(), install.Folder,
                    "This is a portable Windhawk. Deskify supports the installed version for now.");
            return new(BackendAvailability.Ready, install.EngineVersion, WindhawkInstall.IsRunning(), install.Folder,
                WindhawkInstall.IsRunning() ? "Windhawk is installed and running." : "Windhawk is installed but not running. Tweaks apply once it runs.");
        }
        catch (Exception ex)
        {
            Log.Warn(Src, "Could not check Windhawk.", ex);
            return new(BackendAvailability.Error, null, false, null, "Could not check Windhawk: " + ex.Message);
        }
    }

    public TweakState GetState(TweakDefinition tweak)
    {
        try
        {
            var install = _detect();
            if (install is null || install.Portable) return TweakState.Missing(tweak);
            var store = _openStore(install);
            if (!store.ModExists(tweak.Id)) return TweakState.Missing(tweak);
            var enabled = store.GetModValue(tweak.Id, "Disabled") is not int d || d == 0;
            var version = store.GetModValue(tweak.Id, "Version") as string;
            var values = tweak.Settings.ToDictionary(s => s.Key, s => WindhawkPlan.FromStored(s, store.GetSetting(tweak.Id, s.Key)) ?? s.Default);
            return new TweakState(true, enabled, version, values);
        }
        catch (Exception ex)
        {
            Log.Warn(Src, $"Could not read {tweak.Id}.", ex);
            return TweakState.Missing(tweak);
        }
    }

    public Uri GetInstallPage(TweakDefinition tweak) => new($"https://windhawk.net/mods/{tweak.Id}");

    public bool CanUndo => LastUndoFile() is not null;

    private string? LastUndoFile() =>
        Directory.Exists(backupsDir)
            ? Directory.EnumerateFiles(backupsDir, "windhawk-*.json").OrderDescending(StringComparer.Ordinal).FirstOrDefault()
            : null;

    public Task<ApplyResult> ApplyAsync(IReadOnlyList<TweakChange> changes, CancellationToken ct = default) =>
        RunPlanAsync(new WindhawkPlan { Changes = [.. changes] }, keepUndo: true, ct);

    public async Task<ApplyResult> UndoLastAsync(CancellationToken ct = default)
    {
        var file = LastUndoFile();
        if (file is null) return new(ApplyOutcome.Failed, "There is nothing to undo.");
        var plan = WindhawkPlan.FromJson(await File.ReadAllTextAsync(file, ct));
        var result = await RunPlanAsync(plan, keepUndo: false, ct);
        if (result.Outcome == ApplyOutcome.Applied)
        {
            try { File.Move(file, Path.ChangeExtension(file, ".undone")); } catch (Exception ex) { Log.Warn(Src, "Could not retire undo file.", ex); }
        }
        return result;
    }

    private async Task<ApplyResult> RunPlanAsync(WindhawkPlan plan, bool keepUndo, CancellationToken ct)
    {
        if (plan.Changes.Count == 0) return new(ApplyOutcome.Applied, "Nothing to change.");
        plan.Validate();
        Directory.CreateDirectory(workDir);
        var id = Guid.NewGuid().ToString("N");
        var planFile = Path.Combine(workDir, $"plan-{id}.json");
        var resultFile = Path.Combine(workDir, $"result-{id}.json");
        try
        {
            await File.WriteAllTextAsync(planFile, plan.ToJson(), ct);
            var code = await runElevated(planFile, resultFile);
            if (code is null) return new(ApplyOutcome.Cancelled, "Administrator permission was not given; nothing changed.");
            var result = File.Exists(resultFile)
                ? JsonSerializer.Deserialize<HelperResult>(await File.ReadAllTextAsync(resultFile, ct), HelperResult.Json)
                : null;
            if (code != 0 || result is null || !result.Ok)
                return new(ApplyOutcome.Failed, result?.Error ?? $"The helper stopped with code {code}.");

            string? undoFile = null;
            if (keepUndo && result.Undo is not null)
            {
                Directory.CreateDirectory(backupsDir);
                undoFile = Path.Combine(backupsDir, $"windhawk-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
                await File.WriteAllTextAsync(undoFile, result.Undo.ToJson(), ct);
            }
            Log.Info(Src, $"Applied {plan.Changes.Count} tweak change(s).");
            return new(ApplyOutcome.Applied, "Applied.", undoFile);
        }
        finally
        {
            TryDelete(planFile);
            TryDelete(resultFile);
        }
    }

    private static void TryDelete(string f) { try { File.Delete(f); } catch { } }

    public sealed class HelperResult
    {
        public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        public bool Ok { get; set; }
        public string? Error { get; set; }
        public WindhawkPlan? Undo { get; set; }
    }

    public static int RunHelper(string planFile, string resultFile)
    {
        var result = new HelperResult();
        try
        {
            var planDir = Path.GetDirectoryName(Path.GetFullPath(planFile));
            if (!string.Equals(planDir, Path.GetDirectoryName(Path.GetFullPath(resultFile)), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Result file must be next to the plan file.");
            var plan = WindhawkPlan.FromJson(File.ReadAllText(planFile));
            plan.Validate();
            var install = WindhawkInstall.Detect() ?? throw new InvalidOperationException("Windhawk is not installed.");
            if (install.Portable) throw new InvalidOperationException("Portable Windhawk is not supported yet.");
            result.Undo = plan.ApplyTo(new RegistryModStore(install.RegistryKey, writable: true), DateTimeOffset.UtcNow);
            result.Ok = true;
        }
        catch (Exception ex)
        {
            result.Error = ex.Message;
        }
        try { File.WriteAllText(resultFile, JsonSerializer.Serialize(result, HelperResult.Json)); } catch { return 3; }
        return result.Ok ? 0 : 2;
    }
}
