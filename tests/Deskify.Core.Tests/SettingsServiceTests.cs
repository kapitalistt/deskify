using Deskify.Core.Settings;
using Xunit;

namespace Deskify.Core.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskify-tests-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public SettingsServiceTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        using var s = new SettingsService(FilePath);
        s.Load();
        Assert.Equal(AppTheme.Dark, s.Current.Appearance.Theme);
        Assert.True(s.Current.Behavior.CloseToTray);
    }

    [Fact]
    public void Roundtrip_persists_values_and_enums_as_strings()
    {
        using (var s = new SettingsService(FilePath))
        {
            s.Load();
            s.Update(x => { x.Appearance.Theme = AppTheme.Light; x.Appearance.Backdrop = BackdropKind.Acrylic; });
            s.Flush();
        }
        Assert.Contains("\"acrylic\"", File.ReadAllText(FilePath), StringComparison.OrdinalIgnoreCase);

        using var s2 = new SettingsService(FilePath);
        s2.Load();
        Assert.Equal(AppTheme.Light, s2.Current.Appearance.Theme);
        Assert.Equal(BackdropKind.Acrylic, s2.Current.Appearance.Backdrop);
    }

    [Fact]
    public void Corrupt_file_falls_back_to_backup()
    {
        using (var s = new SettingsService(FilePath))
        {
            s.Load();
            s.Update(x => x.Behavior.StartMinimized = true);
            s.Flush();
            s.Update(x => x.Behavior.CloseToTray = false);
            s.Flush();
        }
        File.WriteAllText(FilePath, "{ not json");

        using var s2 = new SettingsService(FilePath);
        s2.Load();
        Assert.True(s2.Current.Behavior.StartMinimized);
        Assert.Single(Directory.GetFiles(_dir, "settings.json.corrupt-*"));
    }

    [Fact]
    public void Version1_mica_is_migrated_to_acrylic()
    {
        File.WriteAllText(FilePath, "{ \"version\": 1, \"appearance\": { \"backdrop\": \"Mica\" } }");
        using var s = new SettingsService(FilePath);
        s.Load();
        Assert.Equal(BackdropKind.Acrylic, s.Current.Appearance.Backdrop);
        Assert.Equal(AppSettings.CurrentVersion, s.Current.Version);
    }

    [Fact]
    public void Version2_old_glass_defaults_move_to_new_defaults_but_user_values_stay()
    {
        File.WriteAllText(FilePath, "{ \"version\": 2, \"appearance\": { \"windowTransparency\": 0.75, \"panelOpacity\": 0.6 } }");
        using var s = new SettingsService(FilePath);
        s.Load();
        Assert.Equal(2, s.LoadedVersion);
        Assert.Equal(0.9, s.Current.Appearance.WindowTransparency);
        Assert.Equal(0.6, s.Current.Appearance.PanelOpacity);
    }

    [Fact]
    public void Version2_keeps_users_mica_choice()
    {
        File.WriteAllText(FilePath, "{ \"version\": 2, \"appearance\": { \"backdrop\": \"Mica\" } }");
        using var s = new SettingsService(FilePath);
        s.Load();
        Assert.Equal(BackdropKind.Mica, s.Current.Appearance.Backdrop);
    }

    private sealed class DemoModule { public int Count { get; set; } = 3; public string Name { get; set; } = "x"; }

    [Fact]
    public void Module_sections_roundtrip_and_default()
    {
        using var s = new SettingsService(FilePath);
        s.Load();
        Assert.Equal(3, s.GetModule<DemoModule>("demo").Count);
        s.SetModule("demo", new DemoModule { Count = 9, Name = "y" });
        s.Flush();

        using var s2 = new SettingsService(FilePath);
        s2.Load();
        var m = s2.GetModule<DemoModule>("demo");
        Assert.Equal(9, m.Count);
        Assert.Equal("y", m.Name);
    }
}
