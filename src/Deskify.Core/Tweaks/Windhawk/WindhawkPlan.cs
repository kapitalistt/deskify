using System.Globalization;
using System.Text.Json;

namespace Deskify.Core.Tweaks.Windhawk;

public sealed class WindhawkPlan
{
    public List<TweakChange> Changes { get; set; } = [];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static WindhawkPlan FromJson(string json) =>
        JsonSerializer.Deserialize<WindhawkPlan>(json, Json) ?? throw new InvalidDataException("Empty plan.");

    public void Validate()
    {
        foreach (var c in Changes)
        {
            var def = TweakCatalog.Find(c.TweakId) ?? throw new InvalidDataException($"Unknown tweak '{c.TweakId}'.");
            foreach (var (key, value) in c.Settings ?? [])
            {
                var setting = def.Find(key) ?? throw new InvalidDataException($"Unknown setting '{key}' for {def.Id}.");
                if (setting.Normalize(value) is null) throw new InvalidDataException($"Invalid value '{value}' for {def.Id}/{key}.");
            }
        }
    }

    public static object ToStored(TweakSetting s, string value) => s.Kind switch
    {
        TweakSettingKind.Toggle => s.Normalize(value) == "true" ? 1 : 0,
        TweakSettingKind.Number => int.Parse(s.Normalize(value)!, CultureInfo.InvariantCulture),
        _ => s.Normalize(value)!,
    };

    public static string? FromStored(TweakSetting s, object? stored) => stored switch
    {
        null => null,
        int i when s.Kind == TweakSettingKind.Toggle => i != 0 ? "true" : "false",
        int i => s.Normalize(i.ToString(CultureInfo.InvariantCulture)),
        string str => s.Normalize(str),
        _ => null,
    };

    public WindhawkPlan ApplyTo(IModStore store, DateTimeOffset now)
    {
        Validate();
        var undo = new WindhawkPlan();
        foreach (var c in Changes)
        {
            var def = TweakCatalog.Find(c.TweakId)!;
            if (!store.ModExists(def.Id)) throw new InvalidOperationException($"{def.Title} is not installed in Windhawk.");

            var before = new TweakChange(def.Id, null, []);
            foreach (var (key, value) in c.Settings ?? [])
            {
                var s = def.Find(key)!;
                before.Settings[key] = FromStored(s, store.GetSetting(def.Id, key)) ?? s.Default;
                store.SetSetting(def.Id, key, ToStored(s, value));
            }
            if (c.Enabled is { } enabled)
            {
                before = before with { Enabled = store.GetModValue(def.Id, "Disabled") is int d ? d == 0 : true };
                store.SetModValue(def.Id, "Disabled", enabled ? 0 : 1);
            }
            store.SetModValue(def.Id, "SettingsChangeTime", unchecked((int)(uint)now.ToUnixTimeSeconds()));
            undo.Changes.Add(before);
        }
        return undo;
    }
}
