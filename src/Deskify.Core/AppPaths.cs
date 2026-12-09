namespace Deskify.Core;

public static class AppPaths
{
    private static string? _root;

    public static string Root
    {
        get => _root ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Deskify");
        set => _root = value;
    }

    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string LogsDir => Path.Combine(Root, "logs");
    public static string BackupsDir => Path.Combine(Root, "backups");
    public static string ConfigsDir => Path.Combine(Root, "configs");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(BackupsDir);
    }
}
