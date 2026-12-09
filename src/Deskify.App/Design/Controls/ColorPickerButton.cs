using Deskify.Core.Design;
using Deskify.Design.Surfaces;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Deskify.Design.Controls;

public sealed partial class ColorPickerButton : Button
{
    private static readonly string[] Swatches =
    [
        "#FFFFFF", "#F3F4F7", "#C9CDD6", "#8A8F9C", "#3A3C44", "#1E1F25", "#000000",
        "#7CA0FF", "#A78BFA", "#F472B6", "#FB7185", "#FBBF24", "#4ADE80", "#22D3EE",
    ];

    private readonly Border _swatch = new() { Width = 22, Height = 22, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1) };
    private readonly TextBlock _label = new() { VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Cascadia Mono, Consolas") , FontSize = 13 };
    private readonly ColorPicker _picker = new()
    {
        IsAlphaEnabled = false,
        IsMoreButtonVisible = false,
        IsColorSliderVisible = true,
        IsColorChannelTextInputVisible = false,
        IsHexInputVisible = true,
        ColorSpectrumShape = ColorSpectrumShape.Ring,
    };
    private string _value = "#FFFFFF";
    private bool _syncing;

    public ColorPickerButton()
    {
        _swatch.BorderBrush = (Brush)Application.Current.Resources["ControlStrokeColorDefaultBrush"];
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _swatch, _label } };
        Padding = new Thickness(8, 5, 12, 5);

        var grid = new GridView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true, Margin = new Thickness(0, 8, 0, 0), MaxWidth = 300 };
        foreach (var hex in Swatches)
        {
            grid.Items.Add(new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(SurfaceBrushes.ToColor(hex)),
                BorderBrush = (Brush)Application.Current.Resources["ControlStrokeColorDefaultBrush"],
                BorderThickness = new Thickness(1), Tag = hex,
            });
        }
        grid.ItemClick += (_, e) => { if (e.ClickedItem is Border { Tag: string hex }) Value = hex; };

        _picker.ColorChanged += (_, e) =>
        {
            if (_syncing) return;
            SetValue(ColorUtil.ToHex(new Argb(255, e.NewColor.R, e.NewColor.G, e.NewColor.B)), fromPicker: true);
        };

        Flyout = new Flyout
        {
            Placement = FlyoutPlacementMode.BottomEdgeAlignedRight,
            Content = new StackPanel { Children = { _picker, grid } },
        };
        Render();
    }

    public string Value
    {
        get => _value;
        set => SetValue(value, fromPicker: false);
    }

    public event EventHandler<string>? ValueChanged;

    private void SetValue(string hex, bool fromPicker)
    {
        if (!ColorUtil.TryParse(hex, out var c)) return;
        var normalized = ColorUtil.ToHex(c with { A = 255 });
        if (normalized == _value) return;
        _value = normalized;
        Render();
        if (!fromPicker)
        {
            _syncing = true;
            _picker.Color = Color.FromArgb(255, c.R, c.G, c.B);
            _syncing = false;
        }
        ValueChanged?.Invoke(this, _value);
    }

    private void Render()
    {
        _swatch.Background = new SolidColorBrush(SurfaceBrushes.ToColor(_value));
        _label.Text = _value;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(this, _value);
    }
}
