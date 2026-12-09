using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Deskify.Design.Controls;

public sealed partial class PanelButton : Button
{
    public PanelButton()
    {
        var res = Application.Current.Resources;
        Resources["ButtonBackground"] = res["DkPanelBrush"];
        Resources["ButtonBackgroundPointerOver"] = res["DkPanelHoverBrush"];
        Resources["ButtonBackgroundPressed"] = res["DkPanelPressedBrush"];
        Resources["ButtonBorderBrush"] = res["DkPanelBorderBrush"];
        Resources["ButtonBorderBrushPointerOver"] = res["DkPanelBorderBrush"];
        Resources["ButtonBorderBrushPressed"] = res["DkPanelBorderBrush"];
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Padding = new Thickness(22, 14, 22, 14);
        MaxCornerRadius = Pill.DefaultMaxRadius;
        Loaded += (_, _) => Pill.Attach(this, MaxCornerRadius);
    }

    public double MaxCornerRadius { get; set; }
}
