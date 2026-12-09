using System.Text.Json;
using System.Text.Json.Nodes;
using Deskify.Core.Logging;
using Deskify.Core.Settings;

namespace Deskify.Core.Configs;

public sealed class ConfigService
{
    private const string Src = "Configs";
    private static readonly char[] Invalid = [.. Path.GetInvalidFileNameChars(), '.'];

    private readonly SettingsService _settings;
    private readonly string _dir;
    private JsonObject _saved = new();

    public event EventHandler? Applied;

    public ConfigService(SettingsService settings, string directory)
    {
        _settings = settings;
        _dir = directory;
    }

    public string Active => _settings.Current.ActiveConfig;

    public void Initialize()
    {
        Directory.CreateDirectory(_dir);
        if (_settings.LoadedVersion < AppSettings.CurrentVersion)
        {
            foreach (var name in List())
            {
                try
                {
                    if (Read(name) is { } doc && DefaultChange.Apply(doc, _settings.LoadedVersion)) Write(name, doc);
                }
                catch (Exception ex) { Log.Warn(Src, $"Could not upgrade config {name}.", ex); }
            }
        }
        if (!File.Exists(PathOf(Active)))
        {
            Write(Active, Extract(_settings.Current));
        }
        _saved = Read(Active) ?? Extract(_settings.Current);
    }

    public IReadOnlyList<string> List() =>
        Directory.Exists(_dir)
            ? Directory.EnumerateFiles(_dir, "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>()
                .Order(StringComparer.CurrentCultureIgnoreCase).ToList()
            : [];


    public int ChangeCount => JsonTree.CountDifferences(_saved, Extract(_settings.Current));

    public int ChangesUnder(IEnumerable<string> paths)
    {
        var current = Extract(_settings.Current);
        return paths.Sum(p => JsonTree.CountDifferences(JsonTree.Get(_saved, p), JsonTree.Get(current, p)));
    }


    public void Save()
    {
        _saved = Extract(_settings.Current);
        Write(Active, _saved);
        Log.Info(Src, $"Saved config '{Active}'.");
        _settings.Update(_ => { });
    }

    public void Discard() => Load(_saved, Active, "Discarded changes");

    public void PutBack(IEnumerable<string> paths)
    {
        var doc = Extract(_settings.Current);
        foreach (var p in paths) JsonTree.Set(doc, p, JsonTree.Get(_saved, p));
        Load(doc, Active, "Put back " + string.Join(", ", paths), keepSaved: true);
    }

    public void Switch(string name)
    {
        var doc = Read(name) ?? throw new FileNotFoundException($"Config '{name}' was not found.");
        Load(doc, name, "Switched");
    }

    public string Create(string name, bool fromDefaults)
    {
        name = ValidateNew(name);
        var doc = fromDefaults ? Extract(new AppSettings()) : Extract(_settings.Current);
        Write(name, doc);
        Load(doc, name, "Created");
        return name;
    }

    public string Duplicate(string source, string name)
    {
        name = ValidateNew(name);
        var doc = Read(source) ?? throw new FileNotFoundException($"Config '{source}' was not found.");
        Write(name, doc);
        return name;
    }

    public string Rename(string oldName, string newName)
    {
        newName = ValidateNew(newName);
        File.Move(PathOf(oldName), PathOf(newName));
        if (string.Equals(oldName, Active, StringComparison.OrdinalIgnoreCase))
            _settings.Update(s => s.ActiveConfig = newName);
        Log.Info(Src, $"Renamed '{oldName}' to '{newName}'.");
        return newName;
    }

    public void Delete(string name)
    {
        if (string.Equals(name, Active, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Switch to another config before deleting this one.");
        File.Delete(PathOf(name));
        Log.Info(Src, $"Deleted '{name}'.");
    }

    public string Import(string file)
    {
        var node = JsonNode.Parse(File.ReadAllText(file)) as JsonObject
                   ?? throw new InvalidDataException("The file is not a Deskify config.");
        if (node["appearance"] is null && node["modules"] is null)
            throw new InvalidDataException("The file is not a Deskify config.");
        var doc = Normalized(node);
        var name = UniqueName(Path.GetFileNameWithoutExtension(file));
        Write(name, doc);
        Log.Info(Src, $"Imported '{name}' from {file}.");
        return name;
    }

    public void Export(string name, string file)
    {
        var doc = string.Equals(name, Active, StringComparison.OrdinalIgnoreCase) ? _saved : Read(name)
                  ?? throw new FileNotFoundException($"Config '{name}' was not found.");
        File.WriteAllText(file, doc.ToJsonString(SettingsService.JsonOptions));
    }

    public string UniqueName(string baseName)
    {
        var clean = Clean(baseName);
        if (clean.Length == 0) clean = "Config";
        var name = clean;
        for (var i = 2; Exists(name); i++) name = $"{clean} {i}";
        return name;
    }

    public bool Exists(string name) => File.Exists(PathOf(name));


    public static JsonObject Extract(AppSettings s) => new()
    {
        ["appearance"] = JsonSerializer.SerializeToNode(s.Appearance, SettingsService.JsonOptions),
        ["modules"] = JsonSerializer.SerializeToNode(s.Modules, SettingsService.JsonOptions),
    };

    private static JsonObject Normalized(JsonObject doc)
    {
        var tmp = new AppSettings();
        ApplyTo(tmp, doc);
        SettingsService.Normalize(tmp);
        return Extract(tmp);
    }

    private static void ApplyTo(AppSettings target, JsonObject doc)
    {
        if (doc["appearance"] is JsonObject a)
            target.Appearance = a.Deserialize<AppearanceSettings>(SettingsService.JsonOptions) ?? new();
        if (doc["modules"] is JsonObject m)
            target.Modules = m.Deserialize<Dictionary<string, JsonObject>>(SettingsService.JsonOptions) ?? new();
    }

    private void Load(JsonObject doc, string name, string what, bool keepSaved = false)
    {
        var normalized = Normalized(doc);
        _settings.Update(s =>
        {
            ApplyTo(s, normalized);
            s.ActiveConfig = name;
            SettingsService.Normalize(s);
        });
        if (!keepSaved) _saved = Read(name) ?? normalized;
        Log.Info(Src, $"{what}: '{name}'.");
        Applied?.Invoke(this, EventArgs.Empty);
    }

    private string ValidateNew(string name)
    {
        var clean = Clean(name);
        if (clean.Length == 0) throw new ArgumentException("Enter a name.");
        if (Exists(clean)) throw new ArgumentException($"A config named '{clean}' already exists.");
        return clean;
    }

    private static string Clean(string name) =>
        new string(name.Trim().Where(c => !Invalid.Contains(c)).ToArray()).Trim();

    private string PathOf(string name) => Path.Combine(_dir, Clean(name) + ".json");

    private JsonObject? Read(string name)
    {
        try
        {
            var path = PathOf(name);
            return File.Exists(path) ? Normalized((JsonObject)JsonNode.Parse(File.ReadAllText(path))!) : null;
        }
        catch (Exception ex)
        {
            Log.Warn(Src, $"Config '{name}' could not be read.", ex);
            return null;
        }
    }

    private void Write(string name, JsonObject doc)
    {
        Directory.CreateDirectory(_dir);
        var path = PathOf(name);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, doc.ToJsonString(SettingsService.JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }
}
