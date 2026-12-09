using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Deskify.Design.Controls;

public sealed partial class TabStrip : UserControl
{
    private readonly WrapRow _row = new() { Spacing = 8, LineSpacing = 8 };
    private readonly List<Button> _tabs = [];
    private int _selected;

    public TabStrip()
    {
        Margin = new Thickness(0, 4, 0, 18);
        Content = _row;
    }

    public event EventHandler<int>? SelectionChanged;

    public int SelectedIndex
    {
        get => _selected;
        set { _selected = Math.Clamp(value, 0, Math.Max(0, _tabs.Count - 1)); Restyle(); }
    }

    public int Add(string text, string? glyph = null, string? tooltip = null, bool dimmed = false)
    {
        var index = _tabs.Count;
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (glyph is not null) content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 14 });
        content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button
        {
            Content = content, Padding = new Thickness(16, 8, 16, 8), MinHeight = 38,
            CornerRadius = new CornerRadius(19), Opacity = dimmed ? 0.55 : 1,
        };
        if (tooltip is not null) ToolTipService.SetToolTip(b, tooltip);
        b.Click += (_, _) =>
        {
            if (_selected == index) return;
            _selected = index;
            Restyle();
            SelectionChanged?.Invoke(this, index);
        };
        _tabs.Add(b);
        _row.Children.Insert(_tabs.Count - 1, b);
        Restyle();
        return index;
    }

    public void AddTrailing(FrameworkElement e) => _row.Children.Add(e);

    private void Restyle()
    {
        var res = Application.Current.Resources;
        for (int i = 0; i < _tabs.Count; i++)
        {
            var b = _tabs[i];
            var on = i == _selected;
            b.Resources["ButtonBackground"] = on ? res["AccentFillColorDefaultBrush"] : res["DkPanelBrush"];
            b.Resources["ButtonBackgroundPointerOver"] = on ? res["AccentFillColorSecondaryBrush"] : res["DkPanelHoverBrush"];
            b.Resources["ButtonBackgroundPressed"] = on ? res["AccentFillColorTertiaryBrush"] : res["DkPanelPressedBrush"];
            b.Resources["ButtonForeground"] = on ? res["TextOnAccentFillColorPrimaryBrush"] : res["TextFillColorPrimaryBrush"];
            b.Resources["ButtonForegroundPointerOver"] = b.Resources["ButtonForeground"];
            b.Resources["ButtonForegroundPressed"] = b.Resources["ButtonForeground"];
            b.Resources["ButtonBorderBrush"] = on ? new SolidColorBrush(Microsoft.UI.Colors.Transparent) : res["DkPanelBorderBrush"];
            b.Resources["ButtonBorderBrushPointerOver"] = b.Resources["ButtonBorderBrush"];
            b.Resources["ButtonBorderBrushPressed"] = b.Resources["ButtonBorderBrush"];
            b.Background = (Brush)b.Resources["ButtonBackground"];
            b.Foreground = (Brush)b.Resources["ButtonForeground"];
            b.BorderBrush = (Brush)b.Resources["ButtonBorderBrush"];
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(b, on ? "Selected" : "");
        }
    }
}

public sealed partial class WrapRow : Panel
{
    public double Spacing { get; set; }
    public double LineSpacing { get; set; }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size available)
    {
        double x = 0, y = 0, line = 0, width = 0;
        foreach (var c in Children)
        {
            c.Measure(new Windows.Foundation.Size(available.Width, double.PositiveInfinity));
            var s = c.DesiredSize;
            if (x > 0 && x + s.Width > available.Width) { y += line + LineSpacing; x = 0; line = 0; }
            x += s.Width + Spacing;
            line = Math.Max(line, s.Height);
            width = Math.Max(width, x - Spacing);
        }
        return new(double.IsInfinity(available.Width) ? width : Math.Min(width, available.Width), y + line);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size final)
    {
        double x = 0, y = 0, line = 0;
        foreach (var c in Children)
        {
            var s = c.DesiredSize;
            if (x > 0 && x + s.Width > final.Width) { y += line + LineSpacing; x = 0; line = 0; }
            c.Arrange(new Windows.Foundation.Rect(x, y, s.Width, s.Height));
            x += s.Width + Spacing;
            line = Math.Max(line, s.Height);
        }
        return final;
    }
}
