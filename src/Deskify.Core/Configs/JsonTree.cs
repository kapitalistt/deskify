using System.Text.Json.Nodes;

namespace Deskify.Core.Configs;

public static class JsonTree
{
    public static int CountDifferences(JsonNode? a, JsonNode? b)
    {
        if (a is JsonObject oa && b is JsonObject ob)
        {
            var count = 0;
            foreach (var key in oa.Select(p => p.Key).Union(ob.Select(p => p.Key)))
                count += CountDifferences(oa[key], ob[key]);
            return count;
        }
        if (a is JsonArray aa && b is JsonArray ab)
        {
            var count = 0;
            for (var i = 0; i < Math.Max(aa.Count, ab.Count); i++)
                count += CountDifferences(i < aa.Count ? aa[i] : null, i < ab.Count ? ab[i] : null);
            return count;
        }
        if (a is null && b is null) return 0;
        if (a is null || b is null) return Math.Max(1, Leaves(a ?? b));
        return JsonNode.DeepEquals(a, b) ? 0 : 1;
    }

    private static int Leaves(JsonNode? n) => n switch
    {
        JsonObject o => o.Sum(p => Leaves(p.Value)),
        JsonArray a => a.Sum(Leaves),
        null => 0,
        _ => 1,
    };

    public static JsonNode? Get(JsonNode? root, string path)
    {
        var node = root;
        foreach (var part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (node is not JsonObject o || !o.TryGetPropertyValue(part, out node)) return null;
        }
        return node;
    }

    public static void Set(JsonObject root, string path, JsonNode? value)
    {
        var parts = path.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var node = root;
        foreach (var part in parts[..^1])
        {
            if (node[part] is not JsonObject child)
            {
                child = new JsonObject();
                node[part] = child;
            }
            node = child;
        }
        if (value is null) node.Remove(parts[^1]);
        else node[parts[^1]] = value.DeepClone();
    }
}
