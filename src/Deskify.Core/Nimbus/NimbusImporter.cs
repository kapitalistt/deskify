using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Deskify.Core.Logging;

namespace Deskify.Core.Nimbus;

public static class NimbusImporter
{
    private const string Src = "Nimbus";

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nimbus");

    private static readonly JsonSerializerOptions NimbusJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public sealed record Result(IReadOnlyList<NimbusLayout> Layouts, string? Active, IReadOnlyList<string> Skipped);

    public static bool Available(string? folder = null) =>
        Directory.Exists(Path.Combine(folder ?? DefaultFolder, "configs"));

    public static Result Read(string? folder = null)
    {
        folder ??= DefaultFolder;
        var dir = Path.Combine(folder, "configs");
        var layouts = new List<NimbusLayout>();
        var skipped = new List<string>();
        if (!Directory.Exists(dir)) return new(layouts, null, skipped);

        foreach (var file in Directory.EnumerateFiles(dir, "*.json").OrderBy(Order).ThenBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            try
            {
                var layout = Parse(File.ReadAllText(file), name);
                layouts.Add(layout);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                skipped.Add(name);
                Log.Warn(Src, $"Skipped Nimbus config '{name}': it could not be read.", ex);
            }
        }
        return new(layouts, ReadActive(folder), skipped);
    }

    public static NimbusLayout Parse(string json, string name)
    {
        var node = JsonNode.Parse(json) as JsonObject ?? throw new JsonException("Not a JSON object.");
        var options = new List<List<JsonObject?>>();
        if (node["panels"] is JsonArray panels)
            foreach (var p in panels.OfType<JsonObject>())
            {
                var list = new List<JsonObject?>();
                if (p["widgets"] is JsonArray ws)
                    foreach (var w in ws)
                    {
                        var o = (w as JsonObject)?["options"] as JsonObject;
                        list.Add(o?.DeepClone() as JsonObject);
                        if (w is JsonObject wo) wo.Remove("options");
                    }
                options.Add(list);
            }

        var layout = node.Deserialize<NimbusLayout>(NimbusJson) ?? throw new JsonException("Empty config.");
        layout.Name = name;
        for (int i = 0; i < layout.Panels.Count && i < options.Count; i++)
            for (int j = 0; j < layout.Panels[i].Widgets.Count && j < options[i].Count; j++)
                if (layout.Panels[i].Widgets[j] is { } w) w.Options = options[i][j] ?? [];
        return layout.Normalize();
    }

    public static string Export(NimbusLayout layout)
    {
        var node = JsonSerializer.SerializeToNode(layout, new JsonSerializerOptions(NimbusJson) { WriteIndented = true })!.AsObject();
        node.Remove("name");
        if (node["panels"] is JsonArray panels)
            for (int i = 0; i < panels.Count && i < layout.Panels.Count; i++)
                if (panels[i]?["widgets"] is JsonArray ws)
                    for (int j = 0; j < ws.Count && j < layout.Panels[i].Widgets.Count; j++)
                        if (ws[j] is JsonObject w) w["options"] = layout.Panels[i].Widgets[j].Options.DeepClone();
        return node.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    public static NimbusLayout ReadFile(string path) => Parse(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path));

    public static void Merge(NimbusSettings target, Result read)
    {
        foreach (var layout in read.Layouts)
        {
            var i = target.Layouts.FindIndex(l => l.Name == layout.Name);
            if (i >= 0) target.Layouts[i] = layout;
            else target.Layouts.Add(layout);
        }
        if (read.Active is { } active && target.Layouts.Any(l => l.Name == active)) target.Active = active;
        target.EnsureLayouts();
    }

    private static string? ReadActive(string folder)
    {
        try
        {
            var state = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "state.json")));
            return state?["active"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static readonly string[] Starters = ["Сегменты", "Остров", "Геймер", "Минимал"];

    private static int Order(string file)
    {
        var i = Array.IndexOf(Starters, Path.GetFileNameWithoutExtension(file));
        return i < 0 ? 99 : i;
    }
}
