using Deskify.Core.Design;
using Deskify.Core.Input;
using Deskify.Core.Settings;
using Xunit;

namespace Deskify.Core.Tests;

public class ColorUtilTests
{
    [Theory]
    [InlineData("#FFF", 255, 255, 255, 255)]
    [InlineData("1E1F25", 255, 0x1E, 0x1F, 0x25)]
    [InlineData("#801E1F25", 0x80, 0x1E, 0x1F, 0x25)]
    public void Parses_hex_forms(string text, int a, int r, int g, int b)
    {
        Assert.True(ColorUtil.TryParse(text, out var c));
        Assert.Equal(new Argb((byte)a, (byte)r, (byte)g, (byte)b), c);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    public void Rejects_invalid(string? text) => Assert.False(ColorUtil.TryParse(text, out _));

    [Fact]
    public void Hex_roundtrip()
    {
        Assert.Equal("#7CA0FF", ColorUtil.ToHex(ColorUtil.Parse("#7ca0ff", default)));
        Assert.Equal("#407CA0FF", ColorUtil.ToHex(ColorUtil.Parse("#7CA0FF", default).WithAlpha(0.25)));
    }

    [Fact]
    public void Hsl_roundtrip_is_stable()
    {
        var c = new Argb(255, 124, 160, 255);
        var (h, s, l) = ColorUtil.ToHsl(c);
        var back = ColorUtil.FromHsl(h, s, l);
        Assert.InRange(Math.Abs(back.R - c.R), 0, 1);
        Assert.InRange(Math.Abs(back.G - c.G), 0, 1);
        Assert.InRange(Math.Abs(back.B - c.B), 0, 1);
    }

    [Fact]
    public void Accent_shades_get_lighter_in_order()
    {
        var shades = ColorUtil.AccentShades(new Argb(255, 0, 120, 212));
        double L(string k) => ColorUtil.RelativeLuminance(shades[k]);
        Assert.True(L("SystemAccentColorDark3") < L("SystemAccentColorDark1"));
        Assert.True(L("SystemAccentColorDark1") < L("SystemAccentColor"));
        Assert.True(L("SystemAccentColor") < L("SystemAccentColorLight1"));
        Assert.True(L("SystemAccentColorLight1") < L("SystemAccentColorLight3"));
    }

    [Fact]
    public void Contrast_black_white_is_21() =>
        Assert.Equal(21, ColorUtil.Contrast(new Argb(255, 0, 0, 0), new Argb(255, 255, 255, 255)), 1);
}

public class SurfaceStyleTests
{
    [Theory]
    [InlineData(SurfacePreset.Standard, SurfaceMaterial.Tinted)]
    [InlineData(SurfacePreset.Transparent, SurfaceMaterial.None)]
    [InlineData(SurfacePreset.Acrylic, SurfaceMaterial.Blurred)]
    [InlineData(SurfacePreset.Outline, SurfaceMaterial.None)]
    [InlineData(SurfacePreset.Solid, SurfaceMaterial.Tinted)]
    public void Presets_have_expected_material(SurfacePreset preset, SurfaceMaterial material)
    {
        var s = SurfaceStyle.FromPreset(preset);
        Assert.Equal(preset, s.Preset);
        Assert.Equal(material, s.Material);
    }

    [Fact]
    public void Presets_keep_text_readable_in_both_themes()
    {
        foreach (var dark in new[] { true, false })
        foreach (var p in new[] { SurfacePreset.Standard, SurfacePreset.Solid })
        {
            var s = SurfaceStyle.FromPreset(p, dark);
            var contrast = ColorUtil.Contrast(ColorUtil.Parse(s.Foreground, default), ColorUtil.Parse(s.Background, default));
            Assert.True(contrast >= 7, $"{p} dark={dark}: contrast {contrast:F1}");
        }
    }

    [Fact]
    public void Switching_preset_keeps_personal_choices()
    {
        var mine = SurfaceStyle.FromPreset(SurfacePreset.Standard);
        mine.FontFamily = "Bahnschrift"; mine.Scale = 1.25; mine.UseAccent = true;
        var next = SurfaceStyle.FromPreset(SurfacePreset.Outline, keep: mine);
        Assert.Equal("Bahnschrift", next.FontFamily);
        Assert.Equal(1.25, next.Scale);
        Assert.True(next.UseAccent);
    }

    [Fact]
    public void Normalize_clamps_bad_values()
    {
        var s = new SurfaceStyle { BackgroundOpacity = 3, Scale = 9, CornerRadius = -5, Background = "nope" }.Normalize();
        Assert.Equal(1, s.BackgroundOpacity);
        Assert.Equal(SurfaceStyle.MaxScale, s.Scale);
        Assert.Equal(0, s.CornerRadius);
        Assert.True(ColorUtil.TryParse(s.Background, out _));
    }

    [Fact]
    public void Normalize_rounds_float_noise()
    {
        var s = new SurfaceStyle { BackgroundOpacity = 0.30000001192092896, Scale = 1.2000000476837158 }.Normalize();
        Assert.Equal(0.3, s.BackgroundOpacity);
        Assert.Equal(1.2, s.Scale);
    }

    [Fact]
    public void Clone_is_independent()
    {
        var a = new SurfaceStyle();
        var b = a.Clone();
        b.Background = "#000000";
        Assert.NotEqual(a.Background, b.Background);
    }

    [Fact]
    public void Widget_style_survives_settings_roundtrip()
    {
        var dir = Path.Combine(Path.GetTempPath(), "deskify-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "settings.json");
            using (var s = new SettingsService(file))
            {
                s.Load();
                s.Update(x => x.Appearance.WidgetStyle = SurfaceStyle.FromPreset(SurfacePreset.Acrylic));
                s.Flush();
            }
            using var s2 = new SettingsService(file);
            s2.Load();
            Assert.Equal(SurfacePreset.Acrylic, s2.Current.Appearance.WidgetStyle.Preset);
            Assert.Equal(SurfaceMaterial.Blurred, s2.Current.Appearance.WidgetStyle.Material);
        }
        finally { Directory.Delete(dir, true); }
    }
}

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+D", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x44)]
    [InlineData("win+shift+F12", HotkeyModifiers.Win | HotkeyModifiers.Shift, 0x7B)]
    [InlineData("Alt+Space", HotkeyModifiers.Alt, 0x20)]
    [InlineData("Ctrl+Num5", HotkeyModifiers.Ctrl, 0x65)]
    public void Parses(string text, HotkeyModifiers mods, int key)
    {
        Assert.True(Hotkey.TryParse(text, out var h));
        Assert.Equal(new Hotkey(mods, key), h);
    }

    [Theory]
    [InlineData("")]
    [InlineData("D")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+Banana")]
    public void Rejects(string text) => Assert.False(Hotkey.TryParse(text, out _));

    [Fact]
    public void Text_roundtrip_uses_canonical_order()
    {
        Assert.True(Hotkey.TryParse("alt+ctrl+d", out var h));
        Assert.Equal("Ctrl+Alt+D", h.ToString());
        Assert.True(Hotkey.TryParse(h.ToString(), out var again));
        Assert.Equal(h, again);
    }
}
