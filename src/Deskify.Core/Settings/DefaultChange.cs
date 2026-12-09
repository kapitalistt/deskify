using System.Text.Json.Nodes;
using Deskify.Core.Configs;

namespace Deskify.Core.Settings;

public sealed record DefaultChange(int Version, string Path, object Old, object New)
{
    public static readonly DefaultChange[] All =
    [
        new(3, "appearance.windowTransparency", 0.75, 0.85),
        new(3, "appearance.panelOpacity", 0.45, 0.35),
        new(4, "appearance.widgetStyle.background", "#1E1F25", "#26272C"),
        new(4, "appearance.widgetStyle.backgroundOpacity", 0.72, 0.6),
        new(4, "appearance.widgetStyle.borderOpacity", 0.08, 0.12),
        new(4, "appearance.widgetStyle.cornerRadius", 20.0, 18.0),
        new(5, "appearance.widgetStyle.backgroundOpacity", 0.6, 0.4),
        new(5, "appearance.windowTransparency", 0.85, 0.9),
        new(5, "appearance.panelOpacity", 0.35, 0.28),
    ];

    public static bool Apply(JsonObject doc, int fromVersion)
    {
        var changed = false;
        foreach (var c in All.Where(c => fromVersion < c.Version))
        {
            if (JsonTree.Get(doc, c.Path) is not JsonValue v || !Matches(v, c.Old)) continue;
            JsonTree.Set(doc, c.Path, c.New switch
            {
                string s => JsonValue.Create(s),
                _ => JsonValue.Create(Convert.ToDouble(c.New)),
            });
            changed = true;
        }
        return changed;
    }

    private static bool Matches(JsonValue v, object old) => old switch
    {
        string s => v.TryGetValue<string>(out var text) && string.Equals(text, s, StringComparison.OrdinalIgnoreCase),
        _ => v.TryGetValue<double>(out var d) && Math.Abs(d - Convert.ToDouble(old)) < 0.0005,
    };
}
