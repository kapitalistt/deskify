using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Deskify.Core.Nimbus;

public static class WallpaperEngine
{
    public static string? RunningFolder()
    {
        foreach (var name in new[] { "wallpaper64", "wallpaper32" })
            foreach (var p in Process.GetProcessesByName(name))
                using (p)
                {
                    try
                    {
                        if (p.MainModule?.FileName is { } exe) return Path.GetDirectoryName(exe);
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                }
        return null;
    }

    public static string? CurrentProject(string folder, string? user = null)
    {
        user ??= Environment.UserName;
        if (ReadJson(Path.Combine(folder, "config.json")) is not JsonObject profiles) return null;
        var profile = profiles.FirstOrDefault(kv => string.Equals(kv.Key, user, StringComparison.OrdinalIgnoreCase)).Value as JsonObject
                      ?? profiles.Select(kv => kv.Value).OfType<JsonObject>().FirstOrDefault(o => o["general"] is not null);
        if (profile?["general"]?["wallpaperconfig"]?["selectedwallpapers"] is not JsonObject monitors) return null;
        var selected = (monitors["Monitor0"] ?? monitors.Select(kv => kv.Value).FirstOrDefault()) as JsonObject;
        if (selected?["file"] is not JsonValue v || !v.TryGetValue<string>(out var file) || file.Length == 0) return null;
        return Path.IsPathRooted(file) ? file : Path.Combine(folder, file);
    }

    private static readonly string[] Pictures = [".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp"];

    public static string? Preview(string project)
    {
        if (Pictures.Contains(Path.GetExtension(project).ToLowerInvariant()) && File.Exists(project)) return project;
        var folder = Directory.Exists(project) ? project : Path.GetDirectoryName(project);
        if (folder is null) return null;
        if (ReadJson(Path.Combine(folder, "project.json"))?["preview"] is JsonValue p && p.TryGetValue<string>(out var name)
            && name.Length > 0 && File.Exists(Path.Combine(folder, name)))
            return Path.Combine(folder, name);
        return new[] { "jpg", "png", "gif", "webp" }.Select(e => Path.Combine(folder, "preview." + e)).FirstOrDefault(File.Exists);
    }

    public static string Title(string project)
    {
        var folder = Directory.Exists(project) ? project : Path.GetDirectoryName(project) ?? project;
        return ReadJson(Path.Combine(folder, "project.json"))?["title"] is JsonValue v && v.TryGetValue<string>(out var title) && title.Trim().Length > 0
            ? title.Trim()
            : Path.GetFileName(folder);
    }

    private static JsonNode? ReadJson(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path).TrimStart('﻿');
            return JsonNode.Parse(text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
