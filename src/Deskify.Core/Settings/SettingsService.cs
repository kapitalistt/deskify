using System.Text.Json;
using System.Text.Json.Nodes;
using Deskify.Core.Logging;

namespace Deskify.Core.Settings;

public sealed class SettingsService : IDisposable
{
    private const string Src = "Settings";
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _path;
    private readonly object _gate = new();
    private readonly Timer _debounce;
    private bool _dirty;

    public AppSettings Current { get; private set; } = new();

    public event EventHandler? Changed;

    public SettingsService(string path)
    {
        _path = path;
        _debounce = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        _settle = new Timer(OnSettle, null, Timeout.Infinite, Timeout.Infinite);
    }

    public int LoadedVersion { get; private set; } = AppSettings.CurrentVersion;

    public void Load()
    {
        Current = TryRead(_path) ?? TryRead(_path + ".bak") ?? new AppSettings();
        LoadedVersion = Current.Version;
        Current = Migrate(Current);
    }

    private static AppSettings? TryRead(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions);
        }
        catch (Exception ex)
        {
            Log.Warn(Src, $"Could not read {Path.GetFileName(path)}; ignoring it.", ex);
            try { File.Copy(path, path + $".corrupt-{DateTime.Now:yyyyMMddHHmmss}", true); } catch { }
            return null;
        }
    }

    private static AppSettings Migrate(AppSettings s)
    {
        if (s.Version < 2 && s.Appearance.Backdrop is BackdropKind.Mica or BackdropKind.MicaAlt)
            s.Appearance.Backdrop = BackdropKind.Acrylic;
        if (s.Version < AppSettings.CurrentVersion && JsonSerializer.SerializeToNode(s, JsonOptions) is JsonObject doc
            && DefaultChange.Apply(doc, s.Version))
            s = doc.Deserialize<AppSettings>(JsonOptions) ?? s;
        s.Version = AppSettings.CurrentVersion;
        Normalize(s);
        return s;
    }


    public static void Normalize(AppSettings s)
    {
        s.Appearance ??= new();
        s.Modules ??= new();
        s.Behavior ??= new();
        s.Window ??= new();
        if (string.IsNullOrWhiteSpace(s.ActiveConfig)) s.ActiveConfig = "Main";
        if (string.IsNullOrWhiteSpace(s.Appearance.HeadingFont)) s.Appearance.HeadingFont = AppearanceSettings.DefaultHeadingFont;
        s.Appearance.WindowTransparency = Math.Round(Math.Clamp(s.Appearance.WindowTransparency, 0, 1), 3);
        s.Appearance.PanelOpacity = Math.Round(Math.Clamp(s.Appearance.PanelOpacity, 0, 1), 3);
        s.Appearance.WidgetStyle = (s.Appearance.WidgetStyle ?? new()).Normalize();
        s.Behavior.OpenHotkey ??= "";
    }

    public void Update(Action<AppSettings> mutate, bool notify = true)
    {
        lock (_gate)
        {
            mutate(Current);
            _dirty = true;
            _debounce.Change(400, Timeout.Infinite);
        }
        if (!notify) return;
        Changed?.Invoke(this, EventArgs.Empty);
        if (Interlocked.Exchange(ref _settlePending, 1) == 0) _settle.Change(SettleMs, Timeout.Infinite);
    }

    public event EventHandler? Settled;

    public const int SettleMs = 60;
    private int _settlePending;
    private readonly Timer _settle;

    private void OnSettle(object? _)
    {
        Interlocked.Exchange(ref _settlePending, 0);
        Settled?.Invoke(this, EventArgs.Empty);
    }

    public T GetModule<T>(string moduleId) where T : new()
    {
        lock (_gate)
        {
            if (Current.Modules.TryGetValue(moduleId, out var node))
            {
                try { return node.Deserialize<T>(JsonOptions) ?? new T(); }
                catch (Exception ex) { Log.Warn(Src, $"Settings for module '{moduleId}' are invalid; using defaults.", ex); }
            }
            return new T();
        }
    }

    public void SetModule<T>(string moduleId, T value) =>
        Update(s => s.Modules[moduleId] = (JsonObject)JsonSerializer.SerializeToNode(value, JsonOptions)!);

    public void Flush()
    {
        string json;
        lock (_gate)
        {
            if (!_dirty) return;
            json = JsonSerializer.Serialize(Current, JsonOptions);
            _dirty = false;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, json);
            if (File.Exists(_path)) File.Replace(tmp, _path, _path + ".bak", ignoreMetadataErrors: true);
            else File.Move(tmp, _path);
        }
        catch (Exception ex)
        {
            Log.Error(Src, "Failed to save settings.", ex);
            lock (_gate) _dirty = true;
        }
    }

    public void Dispose()
    {
        _debounce.Dispose();
        Flush();
    }
}
