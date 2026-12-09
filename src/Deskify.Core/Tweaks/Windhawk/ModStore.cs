using Microsoft.Win32;

namespace Deskify.Core.Tweaks.Windhawk;

public interface IModStore
{
    bool ModExists(string modId);
    object? GetModValue(string modId, string name);
    object? GetSetting(string modId, string key);
    void SetModValue(string modId, string name, object value);
    void SetSetting(string modId, string key, object value);
}

public sealed class RegistryModStore(string registryKey, bool writable) : IModStore
{
    private readonly (RegistryKey Hive, string Path) _base = Split(registryKey);

    private static (RegistryKey, string) Split(string key)
    {
        var i = key.IndexOf('\\');
        var hive = i < 0 ? key : key[..i];
        var path = i < 0 ? "" : key[(i + 1)..];
        var root = hive.ToUpperInvariant() switch
        {
            "HKLM" or "HKEY_LOCAL_MACHINE" => Registry.LocalMachine,
            "HKCU" or "HKEY_CURRENT_USER" => Registry.CurrentUser,
            _ => throw new InvalidDataException($"Unsupported registry hive in '{key}'."),
        };
        return (root, path);
    }

    private string ModPath(string modId) => $@"{_base.Path}\Engine\Mods\{modId}";

    private RegistryKey? Open(string path) => _base.Hive.OpenSubKey(path, writable);

    public bool ModExists(string modId)
    {
        using var k = Open(ModPath(modId));
        return k is not null;
    }

    public object? GetModValue(string modId, string name)
    {
        using var k = Open(ModPath(modId));
        return k?.GetValue(name);
    }

    public object? GetSetting(string modId, string key)
    {
        using var k = Open(ModPath(modId) + @"\Settings");
        return k?.GetValue(key);
    }

    public void SetModValue(string modId, string name, object value)
    {
        using var k = _base.Hive.OpenSubKey(ModPath(modId), true) ?? throw new InvalidOperationException($"Mod {modId} is not installed in Windhawk.");
        Write(k, name, value);
    }

    public void SetSetting(string modId, string key, object value)
    {
        using var k = _base.Hive.CreateSubKey(ModPath(modId) + @"\Settings", true);
        Write(k, key, value);
    }

    private static void Write(RegistryKey k, string name, object value)
    {
        switch (value)
        {
            case int i: k.SetValue(name, i, RegistryValueKind.DWord); break;
            case string s: k.SetValue(name, s, RegistryValueKind.String); break;
            default: throw new ArgumentException($"Unsupported value type {value.GetType().Name}.");
        }
    }
}

public sealed class MemoryModStore : IModStore
{
    public Dictionary<string, Dictionary<string, object>> Mods { get; } = [];
    public Dictionary<string, Dictionary<string, object>> Settings { get; } = [];

    public void AddMod(string id, string version = "1.0", bool disabled = false)
    {
        Mods[id] = new() { ["Version"] = version, ["Disabled"] = disabled ? 1 : 0 };
        Settings[id] = [];
    }

    public bool ModExists(string modId) => Mods.ContainsKey(modId);
    public object? GetModValue(string modId, string name) => Mods.GetValueOrDefault(modId)?.GetValueOrDefault(name);
    public object? GetSetting(string modId, string key) => Settings.GetValueOrDefault(modId)?.GetValueOrDefault(key);

    public void SetModValue(string modId, string name, object value)
    {
        if (!Mods.TryGetValue(modId, out var m)) throw new InvalidOperationException($"Mod {modId} is not installed.");
        m[name] = value;
    }

    public void SetSetting(string modId, string key, object value)
    {
        if (!Settings.TryGetValue(modId, out var s)) Settings[modId] = s = [];
        s[key] = value;
    }
}
