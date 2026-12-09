using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Deskify.Design;

public static class Pill
{
    public const double DefaultMaxRadius = 24;

    public const double Roundness = 0.36;

    public static double RadiusFor(double height, double maxRadius = DefaultMaxRadius) => Math.Min(height * Roundness, maxRadius);

    public static void Attach(Border border, double maxRadius = DefaultMaxRadius)
    {
        void Update() => border.CornerRadius = new CornerRadius(RadiusFor(border.ActualHeight, maxRadius));
        border.SizeChanged += (_, _) => Update();
        Update();
    }

    public static void Attach(Control control, double maxRadius = DefaultMaxRadius)
    {
        void Update() => control.CornerRadius = new CornerRadius(RadiusFor(control.ActualHeight, maxRadius));
        control.SizeChanged += (_, _) => Update();
        Update();
    }
}
