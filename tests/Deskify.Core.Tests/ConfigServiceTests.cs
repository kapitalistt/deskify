using System.Text.Json.Nodes;
using Deskify.Core.Configs;
using Deskify.Core.Design;
using Deskify.Core.Settings;
using Xunit;

namespace Deskify.Core.Tests;

public sealed class ConfigServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskify-cfg-" + Guid.NewGuid().ToString("N"));
    private readonly SettingsService _settings;
    private readonly ConfigService _configs;

    public ConfigServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _settings = new SettingsService(Path.Combine(_dir, "settings.json"));
        _settings.Load();
        _configs = new ConfigService(_settings, Path.Combine(_dir, "configs"));
        _configs.Initialize();
    }

    public void Dispose()
    {
        _settings.Dispose();
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void First_run_creates_main_with_no_changes()
    {
        Assert.Equal(["Main"], _configs.List());
        Assert.Equal(0, _configs.ChangeCount);
    }

    [Fact]
    public void Edits_count_as_changes_until_saved()
    {
        _settings.Update(s => { s.Appearance.Theme = AppTheme.Light; s.Appearance.PanelOpacity = 0.9; });
        Assert.Equal(2, _configs.ChangeCount);
        _configs.Save();
        Assert.Equal(0, _configs.ChangeCount);
    }

    [Fact]
    public void Behavior_settings_are_not_part_of_configs()
    {
        _settings.Update(s => { s.Behavior.CloseToTray = false; s.Behavior.OpenHotkey = "Ctrl+Alt+K"; });
        Assert.Equal(0, _configs.ChangeCount);
    }

    [Fact]
    public void Discard_restores_saved_values()
    {
        _settings.Update(s => s.Appearance.Theme = AppTheme.Light);
        var applied = 0;
        _configs.Applied += (_, _) => applied++;
        _configs.Discard();
        Assert.Equal(AppTheme.Dark, _settings.Current.Appearance.Theme);
        Assert.Equal(0, _configs.ChangeCount);
        Assert.Equal(1, applied);
    }

    [Fact]
    public void Put_back_only_touches_given_paths()
    {
        _settings.Update(s =>
        {
            s.Appearance.Theme = AppTheme.Light;
            s.Appearance.WidgetStyle = SurfaceStyle.FromPreset(SurfacePreset.Outline);
        });
        Assert.True(_configs.ChangesUnder(["appearance.widgetStyle"]) > 0);
        _configs.PutBack(["appearance.widgetStyle"]);
        Assert.Equal(SurfacePreset.Standard, _settings.Current.Appearance.WidgetStyle.Preset);
        Assert.Equal(AppTheme.Light, _settings.Current.Appearance.Theme);
        Assert.Equal(1, _configs.ChangeCount);
    }

    [Fact]
    public void Create_switch_and_keep_separate_looks()
    {
        _configs.Create("Gaming", fromDefaults: false);
        _settings.Update(s => s.Appearance.Theme = AppTheme.Light);
        _configs.Save();
        Assert.Equal("Gaming", _settings.Current.ActiveConfig);

        _configs.Switch("Main");
        Assert.Equal(AppTheme.Dark, _settings.Current.Appearance.Theme);
        _configs.Switch("Gaming");
        Assert.Equal(AppTheme.Light, _settings.Current.Appearance.Theme);
        Assert.Equal(0, _configs.ChangeCount);
    }

    [Fact]
    public void Names_are_validated_and_unique()
    {
        Assert.Throws<ArgumentException>(() => _configs.Create("Main", false));
        Assert.Throws<ArgumentException>(() => _configs.Create("  ", false));
        Assert.Equal("Main 2", _configs.UniqueName("Main"));
        Assert.Equal("Bad name", _configs.UniqueName("Bad:name<>".Replace(":", " ").Replace("<>", "")));
    }

    [Fact]
    public void Rename_active_updates_settings_and_delete_active_is_refused()
    {
        _configs.Rename("Main", "Daily");
        Assert.Equal("Daily", _settings.Current.ActiveConfig);
        Assert.Throws<InvalidOperationException>(() => _configs.Delete("Daily"));
        _configs.Duplicate("Daily", "Copy");
        _configs.Delete("Copy");
        Assert.Equal(["Daily"], _configs.List());
    }

    [Fact]
    public void Export_import_roundtrip()
    {
        _settings.Update(s => s.Appearance.CustomAccent = "#FF0000");
        _configs.Save();
        var file = Path.Combine(_dir, "shared.json");
        _configs.Export("Main", file);
        var name = _configs.Import(file);
        Assert.Equal("shared", name);
        _configs.Switch(name);
        Assert.Equal("#FF0000", _settings.Current.Appearance.CustomAccent);
    }

    [Fact]
    public void Import_rejects_non_configs()
    {
        var file = Path.Combine(_dir, "random.json");
        File.WriteAllText(file, "{ \"hello\": 1 }");
        Assert.Throws<InvalidDataException>(() => _configs.Import(file));
    }

    [Fact]
    public void Json_diff_counts_leaves()
    {
        var a = JsonNode.Parse("""{ "x": 1, "o": { "y": 2, "z": [1,2] } }""");
        var b = JsonNode.Parse("""{ "x": 1, "o": { "y": 3, "z": [1,2,3] }, "n": { "p": 1, "q": 2 } }""");
        Assert.Equal(1 + 1 + 2, JsonTree.CountDifferences(a, b));
        Assert.Equal(0, JsonTree.CountDifferences(a, a!.DeepClone()));
    }

    [Fact]
    public void Upgrading_settings_upgrades_saved_configs_so_no_changes_appear()
    {
        var dir = Path.Combine(_dir, "upgrade");
        Directory.CreateDirectory(Path.Combine(dir, "configs"));
        File.WriteAllText(Path.Combine(dir, "settings.json"),
            "{ \"version\": 2, \"activeConfig\": \"Main\", \"appearance\": { \"windowTransparency\": 0.75, \"panelOpacity\": 0.45 } }");
        File.WriteAllText(Path.Combine(dir, "configs", "Main.json"),
            "{ \"appearance\": { \"windowTransparency\": 0.75, \"panelOpacity\": 0.45 }, \"modules\": {} }");
        File.WriteAllText(Path.Combine(dir, "configs", "Mine.json"),
            "{ \"appearance\": { \"windowTransparency\": 0.5, \"panelOpacity\": 0.45 }, \"modules\": {} }");

        using var settings = new SettingsService(Path.Combine(dir, "settings.json"));
        settings.Load();
        var configs = new ConfigService(settings, Path.Combine(dir, "configs"));
        configs.Initialize();

        Assert.Equal(0, configs.ChangeCount);
        var mine = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "configs", "Mine.json")))!;
        Assert.Equal(0.5, mine["appearance"]!["windowTransparency"]!.GetValue<double>());
        Assert.Equal(0.28, mine["appearance"]!["panelOpacity"]!.GetValue<double>());
    }
}
