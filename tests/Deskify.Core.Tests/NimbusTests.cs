using Deskify.Core.Nimbus;
using Xunit;

namespace Deskify.Core.Tests;

public sealed class NimbusTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "deskify-nimbus-" + Guid.NewGuid().ToString("N")[..8]);

    private const string Island = """
    {"version":1,
     "theme":{"mode":"wallpaper","preset":"ocean","font_size":14,"colored_values":false},
     "animations":{"physics":"bouncy","intro":"scale","hover_reveal":false},
     "general":{"ping_host":"8.8.8.8","temp_warn":70,"weather_city":"Berlin"},
     "panels":[
       {"id":"a1","name":"Island","style":"island","anchor":"top-center","y":6,"surface":"gradient",
        "island_face":"modules","island_badge":"bolt","island_caption":"Nimbus v1.0","island_left":"ram","island_right":"cpu",
        "widgets":[{"type":"clock","options":{"seconds":true,"date":false}},
                   {"type":"cpu","options":{"temp":true,"decimals":0,"island_tile":false}},
                   {"type":""},
                   {"type":"media","options":{"max_width":220,"cover":true}}]},
       {"name":"Old","style":"island","island_face":"icon","island_icon":"note","widgets":[{"type":"media"}]}]}
    """;

    public NimbusTests() => Directory.CreateDirectory(Path.Combine(_dir, "configs"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private void Write(string name, string json) => File.WriteAllText(Path.Combine(_dir, "configs", name + ".json"), json);

    [Fact]
    public void Reads_a_nimbus_config_with_its_snake_case_names()
    {
        var l = NimbusImporter.Parse(Island, "1");
        Assert.Equal("1", l.Name);
        Assert.Equal("ocean", l.Theme.Preset);
        Assert.Equal(14, l.Theme.FontSize);
        Assert.False(l.Theme.ColoredValues);
        Assert.Equal("bouncy", l.Animations.Physics);
        Assert.False(l.Animations.HoverReveal);
        Assert.Equal("8.8.8.8", l.General.PingHost);
        Assert.Equal(70, l.General.TempWarn);
        Assert.Equal(90, l.General.TempCrit);
        Assert.Equal("Berlin", l.General.WeatherCity);

        var p = l.Panels[0];
        Assert.Equal("a1", p.Id);
        Assert.Equal("gradient", p.Surface);
        Assert.Equal("bolt", p.IslandBadge);
        Assert.Equal("Nimbus v1.0", p.IslandCaption);
        Assert.Equal("ram", p.IslandLeft);
        Assert.Equal(3, p.Widgets.Count);
        Assert.True(p.Widgets[0].Bool("seconds"));
        Assert.True(p.Widgets[1].Bool("temp"));
        Assert.False(p.Widgets[1].Bool("island_tile", true));
        Assert.Equal(0, p.Widgets[1].Number("decimals", 1));
        Assert.Equal(220, p.Widgets[2].Number("max_width"));
    }

    [Fact]
    public void Old_icon_island_face_becomes_a_badge_and_ids_are_filled()
    {
        var p = NimbusImporter.Parse(Island, "1").Panels[1];
        Assert.Equal("modules", p.IslandFace);
        Assert.Equal("note", p.IslandBadge);
        Assert.Equal("", p.IslandLeft);
        Assert.False(string.IsNullOrEmpty(p.Id));
        Assert.Null(p.IslandIcon);
        Assert.Equal("top-center", p.Anchor);
    }

    [Fact]
    public void Imports_every_config_with_the_active_one_and_skips_broken_files()
    {
        Write("1", Island);
        Write("Минимал", """{"panels":[{"name":"Clock","style":"bar","anchor":"top-right","widgets":[{"type":"lang"},{"type":"clock","options":{"date":true}}]}]}""");
        Write("Broken", "{ not json");
        File.WriteAllText(Path.Combine(_dir, "state.json"), """{"active":"1","first_run":false}""");

        var read = NimbusImporter.Read(_dir);
        Assert.Equal(["Минимал", "1"], read.Layouts.Select(l => l.Name));
        Assert.Equal(["Broken"], read.Skipped);
        Assert.Equal("1", read.Active);

        var s = new NimbusSettings { Layouts = [new NimbusLayout { Name = "1" }, new NimbusLayout { Name = "Mine" }] };
        NimbusImporter.Merge(s, read);
        Assert.Equal(["1", "Mine", "Минимал"], s.Layouts.Select(l => l.Name));
        Assert.Equal(2, s.Layouts[0].Panels.Count);
        Assert.Equal("1", s.Active);
        Assert.Same(s.Layouts[0], s.Current);
    }

    [Fact]
    public void Missing_folder_reads_as_nothing()
    {
        var read = NimbusImporter.Read(Path.Combine(_dir, "nope"));
        Assert.Empty(read.Layouts);
        Assert.Null(read.Active);
        Assert.False(NimbusImporter.Available(Path.Combine(_dir, "nope")));
    }

    [Fact]
    public void Built_in_layouts_survive_a_settings_round_trip()
    {
        var s = new NimbusSettings();
        s.EnsureLayouts();
        Assert.Equal("Segments", s.Active);
        var json = System.Text.Json.JsonSerializer.Serialize(s, Settings.SettingsService.JsonOptions);
        var back = System.Text.Json.JsonSerializer.Deserialize<NimbusSettings>(json, Settings.SettingsService.JsonOptions)!;
        Assert.Equal(4, back.Layouts.Count);
        var gamer = back.Layouts.Single(l => l.Name == "Gamer");
        Assert.True(gamer.Panels[0].ClickThrough);
        Assert.Equal("DESKIFY", gamer.Panels[0].Widgets[0].Text("text"));
        Assert.True(gamer.Panels[0].Widgets[4].Bool("temp"));
        Assert.All(back.Layouts.SelectMany(l => l.Panels).SelectMany(p => p.Widgets), m => Assert.True(NimbusNames.IsKnownModule(m.Type)));
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(1.0, 1.0)]
    public void Spring_settles_on_its_target(double from, double to)
    {
        foreach (var physics in new[] { "smooth", "spring", "snappy", "bouncy" })
        {
            var s = new Spring(from, physics);
            s.Set(to == 0 ? 1 : 0);
            var steps = 0;
            while (s.Step(1 / 60.0) && steps < 600) steps++;
            Assert.True(steps < 600, physics + " never settled");
            Assert.Equal(s.Target, s.Value);
        }
    }

    [Fact]
    public void Palettes_resolve_presets_custom_and_wallpaper()
    {
        Assert.Equal(18, NimbusPalettes.Presets.Count);
        Assert.Equal("#0B0B12", NimbusPalettes.Resolve(new NimbusTheme { Mode = "preset", Preset = "neon" }, null).Bg.ToString());
        Assert.True(NimbusPalettes.Preset("porcelain").Light);
        Assert.Equal("obsidian", NimbusPalettes.Presets[0].Key);
        Assert.Equal("#121316", NimbusPalettes.Preset("nope").Bg.ToString());
        Assert.Equal("#112233", NimbusPalettes.Resolve(new NimbusTheme { Mode = "custom", Bg = "#112233" }, null).Bg.ToString());
        Assert.Equal("#0E1A2B", NimbusPalettes.Resolve(new NimbusTheme { Mode = "wallpaper", Preset = "ocean" }, null).Bg.ToString());

        var pixels = Enumerable.Repeat(new Design.Argb(255, 70, 130, 200), 900)
            .Concat(Enumerable.Repeat(new Design.Argb(255, 240, 140, 30), 100)).ToList();
        var groups = NimbusPalettes.Clusters(pixels);
        Assert.Equal(2, groups.Count);
        Assert.Equal(0.9, groups[0].Share, 3);
        var pal = NimbusPalettes.FromWallpaper(groups);
        Assert.False(pal.Light);
        var (bgHue, _, bgL) = Design.ColorUtil.ToHsl(pal.Bg);
        Assert.InRange(bgHue, 0.55, 0.65);
        Assert.True(bgL < 0.2);
        Assert.InRange(Design.ColorUtil.ToHsl(pal.Accent).H, 0.55, 0.65);
        Assert.Equal(0.70, Design.ColorUtil.ToHsl(pal.Accent).L, 1);
    }

    [Fact]
    public void Wallpaper_tint_changes_the_panel_background_in_both_tones()
    {
        var red = new[] { (new Design.Argb(255, 230, 35, 35), 1.0) };
        var blue = new[] { (new Design.Argb(255, 35, 35, 230), 1.0) };

        foreach (var tone in new[] { "dark", "light" })
        {
            var theme = new NimbusTheme { WallTone = tone };
            var warm = NimbusPalettes.Resolve(theme, red);
            var cool = NimbusPalettes.Resolve(theme, blue);
            Assert.True(warm.Bg.R - warm.Bg.B >= 20);
            Assert.True(cool.Bg.B - cool.Bg.R >= 20);
            Assert.True(Design.ColorUtil.Contrast(warm.Bg, warm.Fg) >= 4.5);
            Assert.True(Design.ColorUtil.Contrast(cool.Bg, cool.Fg) >= 4.5);

            theme.WallStrength = 0;
            Assert.Equal(NimbusPalettes.Resolve(theme, red).Bg, NimbusPalettes.Resolve(theme, blue).Bg);
        }
    }

    [Fact]
    public void Bouncy_spring_overshoots_and_smooth_does_not()
    {
        double Peak(string physics)
        {
            var s = new Spring(0, physics);
            s.Set(1);
            double max = 0;
            for (int i = 0; i < 300; i++) { s.Step(1 / 60.0); max = Math.Max(max, s.Value); }
            return max;
        }
        Assert.True(Peak("bouncy") > 1.05);
        Assert.True(Peak("smooth") <= 1.0005);
    }

    [Fact]
    public void Export_writes_a_nimbus_file_that_reads_back_the_same()
    {
        var layout = NimbusDefaults.Layouts()[1];
        layout.Panels[0].Widgets[0].Options["caption"] = "Время";
        var json = NimbusImporter.Export(layout);
        Assert.Contains("\"island_face\"", json);
        Assert.Contains("Время", json);
        Assert.Null(System.Text.Json.Nodes.JsonNode.Parse(json)!["name"]);
        var back = NimbusImporter.Parse(json, layout.Name);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(layout, Deskify.Core.Settings.SettingsService.JsonOptions),
                     System.Text.Json.JsonSerializer.Serialize(back, Deskify.Core.Settings.SettingsService.JsonOptions));
    }
}
