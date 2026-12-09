using Deskify.Core.Seasons;
using Xunit;

namespace Deskify.Core.Tests;

public sealed class SeasonTests
{
    private static ParticleField Field(EffectKind kind, bool settle = true, params Obstacle[] obstacles)
    {
        var f = new ParticleField(kind, seed: 7) { AutoFill = false };
        f.Configure(new SeasonSettings { Gusts = false, Wind = 0, Settle = settle, Melt = false, CursorPlay = true }, 1);
        f.Resize(1000, 800, 760);
        f.SetObstacles(obstacles);
        return f;
    }

    private static void Run(ParticleField f, float seconds)
    {
        for (float t = 0; t < seconds; t += 1 / 120f) f.Step(1 / 120f);
    }

    private static Drift DriftOf(ParticleField f, long id) => f.Drifts.Single(d => d.Id == id);

    [Fact]
    public void Snow_piles_on_the_flat_top_of_a_widget()
    {
        var card = new Obstacle(1, 400, 300, 200, 120, 16);
        var f = Field(EffectKind.Snow, true, card);
        f.Add(500, 100);
        Run(f, 3);
        var d = DriftOf(f, 1);
        Assert.True(d.Material > 10);
        Assert.Equal(0, DriftOf(f, 0).Material);
        Assert.True(d.SurfaceAt(500) < 300);
    }

    [Fact]
    public void Snow_slides_off_a_rounded_corner_and_falls_past_the_side()
    {
        var card = new Obstacle(1, 400, 300, 200, 120, 30);
        var f = Field(EffectKind.Snow, true, card);
        f.Add(407, 100);
        var slid = false;
        for (int i = 0; i < 600; i++)
        {
            f.Step(1 / 120f);
            slid |= f.Items[0].State == ParticleState.Sliding;
            if (f.Items[0].Y > 360) break;
        }
        var p = f.Items[0];
        Assert.True(slid);
        Assert.True(p.X < 400, $"should have slid off to the left, x={p.X}");
        Assert.Equal(ParticleState.Falling, p.State);
    }

    [Fact]
    public void Snow_runs_down_a_card_side_but_falls_in_front_of_a_window()
    {
        var card = new Obstacle(1, 400, 300, 200, 120, 16);
        var f = Field(EffectKind.Snow, true, card);
        f.Add(380, 100);
        Run(f, 4);
        Assert.True(f.Items[0].X < 400 - 2.9f || f.Items[0].Y > 420);

        var win = new Obstacle(2, 300, 200, 400, 300, 8, ObstacleKind.Window);
        var g = Field(EffectKind.Snow, true, win);
        g.Add(500, 250);
        Run(g, 15);
        Assert.Equal(0, DriftOf(g, 2).Material);
        Assert.True(DriftOf(g, 0).Material > 10);
    }

    [Fact]
    public void Snow_falls_to_the_ground_and_drifts_there()
    {
        var f = Field(EffectKind.Snow, true);
        for (int i = 0; i < 40; i++) f.Add(500 + (i % 5), 100 - i * 8);
        Run(f, 20);
        var g = DriftOf(f, 0);
        Assert.True(g.Material > 400);
        var wide = g.Depth.Count(d => d > 0.5f);
        Assert.True(wide >= 6, $"only {wide} columns");
        for (int i = 0; i < g.Columns - 1; i++) Assert.True(Math.Abs(g.Depth[i] - g.Depth[i + 1]) <= g.Cw * 0.7f + 0.01f);
    }

    [Fact]
    public void Snow_on_a_covered_window_top_does_not_land_there()
    {
        var over = new Obstacle(2, 300, 250, 400, 300, 8, ObstacleKind.Window);
        var under = new Obstacle(1, 350, 300, 300, 200, 8, ObstacleKind.Window);
        var f = Field(EffectKind.Snow, true, over, under);
        f.Add(500, 100);
        Run(f, 4);
        Assert.True(DriftOf(f, 2).Material > 0);
        Assert.Equal(0, DriftOf(f, 1).Material);
    }

    [Fact]
    public void Moving_a_window_throws_its_snow_off_in_lumps_that_land_below()
    {
        var win = new Obstacle(1, 400, 300, 200, 150, 8, ObstacleKind.Window);
        var f = Field(EffectKind.Snow, true, win);
        for (int i = 0; i < 30; i++) f.Add(450 + i * 3, 100 - i * 6);
        Run(f, 6);
        var before = DriftOf(f, 1).Material;
        Assert.True(before > 100);
        f.SetObstacles([win with { X = 460 }]);
        Assert.Equal(0, DriftOf(f, 1).Material);
        Assert.True(f.BitsCount > 0);
        Run(f, 4);
        Assert.True(DriftOf(f, 0).Material > before * 0.5f);
    }

    [Fact]
    public void Closing_a_window_drops_its_snow()
    {
        var win = new Obstacle(1, 400, 300, 200, 150, 8, ObstacleKind.Window);
        var f = Field(EffectKind.Snow, true, win);
        for (int i = 0; i < 20; i++) f.Add(450 + i * 4, 100 - i * 6);
        Run(f, 6);
        f.SetObstacles([]);
        Assert.DoesNotContain(f.Drifts, d => d.Id == 1);
        Assert.True(f.BitsCount > 0);
    }

    [Fact]
    public void Drifts_melt_when_asked_and_clear_on_demand()
    {
        var f = Field(EffectKind.Snow, true);
        for (int i = 0; i < 30; i++) f.Add(500, 100 - i * 8);
        Run(f, 12);
        var g = DriftOf(f, 0);
        var m = g.Material;
        Assert.True(m > 0);
        f.Configure(new SeasonSettings { Gusts = false, Melt = true }, 1);
        Run(f, 30);
        Assert.True(g.Material < m * 0.8f);
        f.Clear();
        Assert.Equal(0, g.Material);
    }

    [Fact]
    public void The_cursor_digs_into_a_drift_and_throws_powder()
    {
        var f = Field(EffectKind.Snow, true);
        for (int i = 0; i < 60; i++) f.Add(500 + (i % 9) - 4, 100 - i * 6);
        Run(f, 25);
        var g = DriftOf(f, 0);
        var m = g.Material;
        Assert.True(m > 0);
        for (int i = 0; i < 30; i++)
        {
            f.SetCursor(470 + i * 2, 757, 1 / 120f);
            f.Step(1 / 120f);
        }
        Assert.True(g.Material < m);
        Assert.True(f.BitsCount > 0);
    }

    [Fact]
    public void Leaves_heap_up_and_the_cursor_scatters_them()
    {
        var f = Field(EffectKind.Leaves, true);
        f.Add(500, 600, 14);
        Run(f, 4);
        Assert.Equal(1, f.RestCount);
        f.SetCursor(480, f.Rest[0].Y, 1 / 120f);
        f.Step(1 / 120f);
        for (int i = 1; i < 6; i++) { f.SetCursor(480 + i * 4, f.Rest.Length > 0 ? 755 : 755, 1 / 120f); f.Step(1 / 120f); }
        Assert.Equal(0, f.RestCount);
    }

    [Fact]
    public void Rain_splashes_and_never_piles()
    {
        var f = Field(EffectKind.Rain, true);
        f.Add(500, 600);
        var splashed = false;
        for (int i = 0; i < 60; i++) { f.Step(1 / 120f); splashed |= f.BitsCount > 0; }
        Assert.True(splashed);
        Assert.Equal(0, f.RestCount);
        Assert.Equal(0, DriftOf(f, 0).Material);
    }

    [Fact]
    public void A_landing_flake_is_replaced_at_the_top_so_snowfall_never_thins()
    {
        var f = new ParticleField(EffectKind.Snow, 5);
        f.Resize(1920, 1080, 1040);
        f.Configure(new SeasonSettings { Intensity = 0.5, Gusts = false }, 1);
        var flying = f.Count;
        for (int i = 0; i < 120 * 40; i++) f.Step(1 / 120f);
        Assert.Equal(flying, f.Count);
        Assert.True(f.Drifts.Sum(d => d.Material) > 0);
        var top = 0;
        for (int i = 0; i < f.Count; i++) if (f.Items[i].Y < 200) top++;
        Assert.True(top > flying / 20, $"only {top} of {flying} near the top");
    }

    [Fact]
    public void Auto_fill_scales_with_intensity_and_screen()
    {
        var f = new ParticleField(EffectKind.Snow, 3);
        f.Resize(1920, 1080, 1040);
        f.Configure(new SeasonSettings { Intensity = 0 }, 1);
        var few = f.Count;
        var g = new ParticleField(EffectKind.Snow, 3);
        g.Resize(1920, 1080, 1040);
        g.Configure(new SeasonSettings { Intensity = 1 }, 1);
        Assert.True(g.Count > few * 5);
        Assert.InRange(g.Count, 500, ParticleField.MaxParticles);
    }

    [Theory]
    [InlineData(12, false, EffectKind.Snow)]
    [InlineData(4, false, EffectKind.Blossom)]
    [InlineData(7, false, EffectKind.Rain)]
    [InlineData(10, false, EffectKind.Leaves)]
    [InlineData(1, true, EffectKind.Rain)]
    [InlineData(7, true, EffectKind.Snow)]
    public void Auto_season_follows_the_month_and_hemisphere(int month, bool south, EffectKind expected) =>
        Assert.Equal(expected, SeasonCalendar.ForDate(new DateTime(2026, month, 15), south));

    [Fact]
    public void Settings_are_clamped_and_default_to_over_all_windows()
    {
        Assert.Equal("over", new SeasonSettings().Layer);
        var s = new SeasonSettings { Intensity = 5, Size = 0, Speed = double.NaN, Effect = "lava", Color = "nope", Layer = "x", FrameRate = "999" }.Normalize();
        Assert.Equal(1, s.Intensity);
        Assert.Equal(0.5, s.Size);
        Assert.Equal(1, s.Speed);
        Assert.Equal("auto", s.Effect);
        Assert.Equal("", s.Color);
        Assert.Equal("over", s.Layer);
        Assert.Equal("screen", s.FrameRate);
    }
}
