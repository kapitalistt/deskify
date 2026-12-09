using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace Deskify.Design.Controls;

public sealed partial class FoldingCard : UserControl, IRevealTarget
{
    private readonly SettingCard _header = new();
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly Button _chevron = new() { Width = 40, Height = 40, Padding = new Thickness(0) };
    private readonly RotateTransform _turn = new() { CenterX = 7, CenterY = 7 };
    private readonly Grid _host = new() { Height = 0, Opacity = 0 };
    private bool _expanded;

    public StackPanel Rows { get; } = new();
    private readonly Border _group = new() { Margin = new Thickness(28, 0, 0, 10), Padding = new Thickness(0, 2, 0, 2) };

    public FoldingCard()
    {
        _chevron.Content = new FontIcon { Glyph = "", FontSize = 14, Width = 14, Height = 14, RenderTransform = _turn };
        _chevron.Click += (_, _) => SetExpanded(!_expanded, true);
        _actions.Children.Add(_chevron);
        _header.Action = _actions;
        if (Application.Current.Resources.TryGetValue("DkCard", out var card) && card is Style style) _group.Style = style;
        _group.Padding = new Thickness(0, 2, 0, 2);
        _group.Margin = new Thickness(28, 0, 0, 10);
        _group.Child = Rows;
        _host.Children.Add(_group);
        Rows.LayoutUpdated += (_, _) => NestRows();
        _host.SizeChanged += (_, e) => _host.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        Content = new StackPanel { Children = { _header, _host } };
    }

    public string Header
    {
        get => _header.Header;
        set
        {
            _header.Header = value;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_chevron, $"{value} settings");
        }
    }

    public string Description { get => _header.Description; set => _header.Description = value; }
    public string Glyph { get => _header.Glyph; set => _header.Glyph = value; }

    public void AddAction(UIElement e) => _actions.Children.Insert(_actions.Children.Count - 1, e);

    private int _nestedCount = -1;

    private void NestRows()
    {
        if (Rows.Children.Count == _nestedCount) return;
        _nestedCount = Rows.Children.Count;
        var first = true;
        foreach (var row in Rows.Children.OfType<SettingCard>()) { row.MakeNested(first); first = false; }
    }

    public bool IsExpanded => _expanded;

    public void SetExpanded(bool expanded, bool animate)
    {
        _expanded = expanded;
        NestRows();
        _group.Measure(new Windows.Foundation.Size(Math.Max(ActualWidth, 400), double.PositiveInfinity));
        Rows.Measure(new Windows.Foundation.Size(Math.Max(ActualWidth, 400), double.PositiveInfinity));
        if (double.IsNaN(_host.Height)) _host.Height = _host.ActualHeight;
        var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
        var ms = TimeSpan.FromMilliseconds(animate ? 320 : 0);
        DoubleAnimation A(DependencyObject t, string p, double to, bool dep = false)
        {
            var a = new DoubleAnimation { To = to, Duration = ms, EasingFunction = ease, EnableDependentAnimation = dep };
            Storyboard.SetTarget(a, t);
            Storyboard.SetTargetProperty(a, p);
            return a;
        }
        var sb = new Storyboard { Children = { A(_host, "Height", expanded ? _group.DesiredSize.Height : 0, true), A(_host, "Opacity", expanded ? 1 : 0), A(_turn, "Angle", expanded ? 180 : 0) } };
        sb.Completed += (_, _) => { if (_expanded) { sb.Stop(); _host.Height = double.NaN; _host.Opacity = 1; _turn.Angle = 180; } };
        sb.Begin();
    }

    public bool TryReveal(string anchor)
    {
        if (anchor == Header) { _header.Flash(); return true; }
        var row = Rows.Children.OfType<SettingCard>().FirstOrDefault(c => c.Header == anchor);
        if (row is null) return false;
        if (!_expanded) SetExpanded(true, false);
        DispatcherQueue.TryEnqueue(row.Flash);
        return true;
    }
}
