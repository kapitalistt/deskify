using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace Deskify.Design.Controls;

[ContentProperty(Name = nameof(Action))]
public sealed partial class SettingCard : UserControl
{
    public SettingCard()
    {
        InitializeComponent();
        Pill.Attach(Frame);
        HeadingStyle.Apply(HeaderPart, 150);
    }

    private string _header = "";

    public string Header
    {
        get => _header;
        set
        {
            _header = value ?? "";
            HeaderPart.Text = _header.ToUpperInvariant();
            NameAction();
        }
    }

    public string Description
    {
        get => DescriptionPart.Text;
        set
        {
            DescriptionPart.Text = value;
            DescriptionPart.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public string Glyph
    {
        get => IconPart.Glyph;
        set
        {
            IconPart.Glyph = value;
            IconPart.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public void MakeNested(bool first)
    {
        Frame.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        Frame.BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
        Frame.BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0);
        Frame.CornerRadius = new CornerRadius(0);
        Frame.Margin = new Thickness(0);
        Frame.MinHeight = 54;
        Frame.Padding = new Thickness(22, 9, 18, 9);
    }

    public object? Action
    {
        get => ActionPart.Content;
        set
        {
            ActionPart.Content = value;
            NameAction();
        }
    }

    private void NameAction()
    {
        if (ActionPart.Content is DependencyObject d && string.IsNullOrEmpty(AutomationProperties.GetName(d)))
            AutomationProperties.SetName(d, _header);
    }

    public void Flash()
    {
        StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true, VerticalAlignmentRatio = 0.35 });
        var ring = new Border
        {
            CornerRadius = Frame.CornerRadius, BorderThickness = new Thickness(2), IsHitTestVisible = false, Opacity = 0,
            BorderBrush = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"],
            Margin = Frame.Margin,
        };
        RootGrid.Children.Add(ring);
        var fade = new DoubleAnimationUsingKeyFrames { EnableDependentAnimation = false };
        foreach (var (t, v) in new[] { (0.0, 0.0), (0.18, 1.0), (0.6, 0.35), (0.9, 1.0), (2.2, 0.0) })
            fade.KeyFrames.Add(new EasingDoubleKeyFrame { KeyTime = TimeSpan.FromSeconds(t), Value = v });
        Storyboard.SetTarget(fade, ring);
        Storyboard.SetTargetProperty(fade, "Opacity");
        var sb = new Storyboard { Children = { fade } };
        sb.Completed += (_, _) => RootGrid.Children.Remove(ring);
        sb.Begin();
    }
}
