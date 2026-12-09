using Deskify.Core.Logging;

namespace Deskify.Core.Launcher;

public enum LaunchKind { App, Folder, File }

public sealed record LaunchItem(string Name, string Path, LaunchKind Kind, string Detail);

public sealed class LauncherIndex
{
    private const int MaxFileEntries = 40_000, MaxDepth = 4;
    private volatile IReadOnlyList<LaunchItem> _items = [];

    public int Count => _items.Count;
    public DateTime BuiltAt { get; private set; }

    public static IEnumerable<string> StartMenuFolders() =>
    [
        Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
        Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
    ];

    public static IEnumerable<string> UserFolders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Path.Combine(home, "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    public Task RebuildAsync(LauncherScope scope) => Task.Run(() =>
    {
        var list = new List<LaunchItem>();
        if (scope.Apps)
        {
            foreach (var root in StartMenuFolders().Where(Directory.Exists))
                foreach (var f in SafeFiles(root, "*.*", 8).Where(f => f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".url", StringComparison.OrdinalIgnoreCase)))
                {
                    var name = System.IO.Path.GetFileNameWithoutExtension(f);
                    if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new LaunchItem(name, f, LaunchKind.App, "App"));
                }
            list = list.GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        }
        if (scope.Folders || scope.Files)
        {
            var count = 0;
            foreach (var root in UserFolders())
            {
                if (scope.Folders) list.Add(new LaunchItem(System.IO.Path.GetFileName(root), root, LaunchKind.Folder, root));
                foreach (var (path, isDir) in Walk(root, 0))
                {
                    if (++count > MaxFileEntries) break;
                    if (isDir ? scope.Folders : scope.Files)
                        list.Add(new LaunchItem(System.IO.Path.GetFileName(path), path, isDir ? LaunchKind.Folder : LaunchKind.File,
                            System.IO.Path.GetDirectoryName(path) ?? ""));
                }
            }
        }
        _items = list;
        BuiltAt = DateTime.Now;
        Log.Info("Launcher", $"Indexed {list.Count} items.");
    });

    private static IEnumerable<string> SafeFiles(string root, string pattern, int depth)
    {
        try
        {
            return Directory.EnumerateFiles(root, pattern, new EnumerationOptions
            {
                RecurseSubdirectories = true, MaxRecursionDepth = depth, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System,
            }).ToList();
        }
        catch (Exception ex) { Log.Debug("Launcher", $"Skipped {root}: {ex.Message}"); return []; }
    }

    private static IEnumerable<(string Path, bool IsDir)> Walk(string dir, int depth)
    {
        IEnumerable<FileSystemInfo> entries;
        try
        {
            entries = new DirectoryInfo(dir).EnumerateFileSystemInfos("*", new EnumerationOptions
            {
                IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
            }).ToList();
        }
        catch { yield break; }
        foreach (var e in entries)
        {
            var isDir = e is DirectoryInfo;
            yield return (e.FullName, isDir);
            if (isDir && depth < MaxDepth && !e.Name.StartsWith('.') && e.Name is not "node_modules")
                foreach (var x in Walk(e.FullName, depth + 1)) yield return x;
        }
    }

    public IReadOnlyList<LaunchItem> Search(string query, int max = 8) => Search(_items, query, max);

    public static IReadOnlyList<LaunchItem> Search(IEnumerable<LaunchItem> items, string query, int max = 8)
    {
        var q = query.Trim();
        if (q.Length == 0) return [];
        return items.Select(i => (Item: i, Score: Score(i, q)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Item.Name.Length).ThenBy(x => x.Item.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(max).Select(x => x.Item).ToList();
    }

    public static int Score(LaunchItem item, string q)
    {
        var name = item.Name;
        int s;
        if (name.Equals(q, StringComparison.OrdinalIgnoreCase)) s = 1000;
        else if (name.StartsWith(q, StringComparison.OrdinalIgnoreCase)) s = 800;
        else if (Words(name).Any(w => w.StartsWith(q, StringComparison.OrdinalIgnoreCase))) s = 600;
        else if (q.Length >= 2 && new string(Words(name).Select(w => w[0]).ToArray()).StartsWith(q, StringComparison.OrdinalIgnoreCase)) s = 500;
        else if (name.Contains(q, StringComparison.OrdinalIgnoreCase)) s = 300;
        else return 0;
        return s + item.Kind switch { LaunchKind.App => 150, LaunchKind.Folder => 50, _ => 0 };
    }

    private static string[] Words(string name) =>
        name.Split([' ', '-', '_', '.', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
}

public sealed record LauncherScope(bool Apps, bool Folders, bool Files);
