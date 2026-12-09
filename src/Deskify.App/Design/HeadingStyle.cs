using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Deskify.Design;

public static class HeadingStyle
{
    private static readonly List<WeakReference<TextBlock>> Blocks = [];
    private static FontFamily _font = new(Deskify.Core.Settings.AppearanceSettings.DefaultHeadingFont);

    public static FontFamily Font => _font;

    public static void SetFont(string family)
    {
        if (string.Equals(_font.Source, family, StringComparison.OrdinalIgnoreCase)) return;
        _font = new FontFamily(family);
        Blocks.RemoveAll(w => !w.TryGetTarget(out _));
        foreach (var w in Blocks)
            if (w.TryGetTarget(out var t)) t.FontFamily = _font;
    }

    public static TextBlock Apply(TextBlock block, int characterSpacing)
    {
        block.Text = block.Text.ToUpperInvariant();
        block.CharacterSpacing = characterSpacing;
        block.FontFamily = _font;
        Blocks.RemoveAll(w => !w.TryGetTarget(out _));
        Blocks.Add(new WeakReference<TextBlock>(block));
        return block;
    }

    public static TextBlock Create(string text, double size, int characterSpacing, Windows.UI.Text.FontWeight weight) =>
        Apply(new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextTrimming = Microsoft.UI.Xaml.TextTrimming.CharacterEllipsis }, characterSpacing);
}
