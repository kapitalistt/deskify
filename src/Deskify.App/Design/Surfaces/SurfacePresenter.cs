using System.Numerics;
using Deskify.Core.Design;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Deskify.Design.Surfaces;

public sealed partial class SurfacePresenter : UserControl
{
    private readonly Border _frame = new();
    private readonly Viewbox _viewbox = new() { Stretch = Stretch.Uniform };
    private readonly Border _inner = new();
    private SurfaceStyle _style = SurfaceStyle.FromPreset(SurfacePreset.Standard);
    private double _baseWidth = 200, _baseHeight = 200, _basePadding = 16;

    public SurfacePresenter()
    {
        _viewbox.Child = _inner;
        _frame.Child = _viewbox;
        Content = _frame;
        Apply();
    }

    public double BaseWidth { get => _baseWidth; set { _baseWidth = value; Apply(); } }
    public double BaseHeight { get => _baseHeight; set { _baseHeight = value; Apply(); } }
    public double BasePadding { get => _basePadding; set { _basePadding = value; Apply(); } }

    public UIElement? ShadowReceiver { get; set; }

    public SurfaceStyle SurfaceStyle
    {
        get => _style;
        set { _style = value; Apply(); }
    }

    public SurfaceBrushes Brushes { get; private set; } = null!;

    public UIElement? Body
    {
        get => _inner.Child;
        set => _inner.Child = value;
    }

    public event EventHandler? StyleApplied;

    public static FontFamily DefaultFont { get; } = new("Bahnschrift, Segoe UI Variable Display, Segoe UI");

    public void Apply()
    {
        var s = _style;
        Brushes = SurfaceBrushes.From(s);

        _frame.Background = Brushes.Background;
        _frame.BorderBrush = Brushes.Border;
        _frame.BorderThickness = new Thickness(s.BorderWidth);
        _frame.CornerRadius = new CornerRadius(s.CornerRadius * s.Scale);

        _inner.Width = _baseWidth;
        _inner.Height = _baseHeight;
        _inner.Padding = new Thickness(_basePadding * s.Spacing);
        _viewbox.Width = _baseWidth * s.Scale;
        _viewbox.Height = _baseHeight * s.Scale;

        FontFamily = string.IsNullOrWhiteSpace(s.FontFamily) ? DefaultFont : new FontFamily(s.FontFamily);
        Resources["ContentControlThemeFontFamily"] = FontFamily;
        Foreground = Brushes.Primary;

        _frame.Shadow = null;
        _frame.Translation = Vector3.Zero;
        if (s.Shadow && (s.BackgroundOpacity > 0.05 || s.BorderOpacity > 0.05))
        {
            var shadow = new ThemeShadow();
            if (ShadowReceiver is not null) shadow.Receivers.Add(ShadowReceiver);
            _frame.Shadow = shadow;
            _frame.Translation = new Vector3(0, 0, 20);
        }
        StyleApplied?.Invoke(this, EventArgs.Empty);
    }
}
