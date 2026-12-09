using System.Text.Json;
using Deskify.Core.Tweaks;
using Deskify.Core.Tweaks.Windhawk;
using Xunit;

namespace Deskify.Core.Tests;

public sealed class TweakTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskify-tw-" + Guid.NewGuid().ToString("N"));
    private readonly MemoryModStore _store = new();
    private readonly WindhawkInstall _install = new(@"C:\Fake\Windhawk", "1.7.3", false, @"HKLM\SOFTWARE\Windhawk");

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private WindhawkBackend Backend(bool userDeclines = false) => new(
        async (plan, result) =>
        {
            if (userDeclines) return null;
            var p = WindhawkPlan.FromJson(await File.ReadAllTextAsync(plan));
            var undo = p.ApplyTo(_store, DateTimeOffset.FromUnixTimeSeconds(1_800_000_000));
            await File.WriteAllTextAsync(result, JsonSerializer.Serialize(new WindhawkBackend.HelperResult { Ok = true, Undo = undo }, WindhawkBackend.HelperResult.Json));
            return 0;
        },
        Path.Combine(_dir, "work"), Path.Combine(_dir, "backups"), () => _install, _ => _store);

    [Fact]
    public void Catalog_defaults_are_valid_and_keys_unique()
    {
        Assert.Equal(4, TweakCatalog.Tray.Count);
        foreach (var t in TweakCatalog.All)
        {
            Assert.Equal(t.Settings.Count, t.Settings.Select(s => s.Key).Distinct().Count());
            foreach (var s in t.Settings) Assert.Equal(s.Default, s.Normalize(s.Default));
        }
    }

    [Fact]
    public void Ini_is_parsed()
    {
        var i = WindhawkInstall.Parse(@"C:\Program Files\Windhawk",
            ["[Storage]", "Portable=0", @"EnginePath=Engine\1.7.3", @"RegistryKey=HKLM\SOFTWARE\Windhawk"]);
        Assert.False(i.Portable);
        Assert.Equal("1.7.3", i.EngineVersion);
        Assert.Equal(@"HKLM\SOFTWARE\Windhawk", i.RegistryKey);
    }

    [Fact]
    public void Missing_mod_reports_not_installed_with_defaults()
    {
        var s = Backend().GetState(TweakCatalog.TrayShowAll);
        Assert.False(s.Installed);
        Assert.Equal("showAll", s.Settings["mode"]);
    }

    [Fact]
    public void State_reads_stored_values()
    {
        var id = TweakCatalog.TraySystemIcons.Id;
        _store.AddMod(id, "1.3.2", disabled: true);
        _store.SetSetting(id, "hideVolumeIcon", 1);
        _store.SetSetting(id, "hideBellIcon", "always");
        _store.SetSetting(id, "showDesktopButtonWidth", 999);
        var s = Backend().GetState(TweakCatalog.TraySystemIcons);
        Assert.True(s.Installed);
        Assert.False(s.Enabled);
        Assert.Equal("1.3.2", s.Version);
        Assert.Equal("true", s.Settings["hideVolumeIcon"]);
        Assert.Equal("false", s.Settings["hideNetworkIcon"]);
        Assert.Equal("always", s.Settings["hideBellIcon"]);
        Assert.Equal("12", s.Settings["showDesktopButtonWidth"]);
    }

    [Fact]
    public void Plan_rejects_unknown_mods_keys_and_values()
    {
        Assert.Throws<InvalidDataException>(() => new WindhawkPlan { Changes = [new("some-other-mod", true, [])] }.Validate());
        Assert.Throws<InvalidDataException>(() => new WindhawkPlan { Changes = [new(TweakCatalog.TrayShowAll.Id, null, new() { ["evil"] = "1" })] }.Validate());
        Assert.Throws<InvalidDataException>(() => new WindhawkPlan { Changes = [new(TweakCatalog.TrayShowAll.Id, null, new() { ["mode"] = "nope" })] }.Validate());
        Assert.Throws<InvalidDataException>(() => new WindhawkPlan { Changes = [new(TweakCatalog.TrayIconSpacing.Id, null, new() { ["notificationIconWidth"] = "500" })] }.Validate());
    }

    [Fact]
    public async Task Apply_writes_values_bumps_change_time_and_undo_restores()
    {
        var id = TweakCatalog.TrayAutoHide.Id;
        _store.AddMod(id, disabled: true);
        _store.SetSetting(id, "hideDelay", 500);
        var backend = Backend();

        var r = await backend.ApplyAsync([new(id, true, new() { ["hideDelay"] = "1000", ["hiddenOpacity"] = "0" })]);
        Assert.Equal(ApplyOutcome.Applied, r.Outcome);
        Assert.Equal(0, _store.GetModValue(id, "Disabled"));
        Assert.Equal(1000, _store.GetSetting(id, "hideDelay"));
        Assert.Equal(0, _store.GetSetting(id, "hiddenOpacity"));
        Assert.Equal(1_800_000_000, _store.GetModValue(id, "SettingsChangeTime"));
        Assert.True(backend.CanUndo);

        var u = await backend.UndoLastAsync();
        Assert.Equal(ApplyOutcome.Applied, u.Outcome);
        Assert.Equal(1, _store.GetModValue(id, "Disabled"));
        Assert.Equal(500, _store.GetSetting(id, "hideDelay"));
        Assert.Equal(10, _store.GetSetting(id, "hiddenOpacity"));
        Assert.False(backend.CanUndo);
    }

    [Fact]
    public async Task Declined_admin_prompt_changes_nothing()
    {
        var id = TweakCatalog.TrayShowAll.Id;
        _store.AddMod(id, disabled: true);
        var r = await Backend(userDeclines: true).ApplyAsync([new(id, true, [])]);
        Assert.Equal(ApplyOutcome.Cancelled, r.Outcome);
        Assert.Equal(1, _store.GetModValue(id, "Disabled"));
    }

    [Fact]
    public void Applying_to_a_mod_that_is_not_installed_fails()
    {
        var plan = new WindhawkPlan { Changes = [new(TweakCatalog.TrayShowAll.Id, true, [])] };
        Assert.Throws<InvalidOperationException>(() => plan.ApplyTo(_store, DateTimeOffset.UtcNow));
    }
}
