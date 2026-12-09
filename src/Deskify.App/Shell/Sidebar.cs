using Deskify.Modules;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI;

namespace Deskify.Shell;

public sealed partial class Sidebar : UserControl
{
    public const double ExpandedWidth = 258, CollapsedWidth = 52;

    private readonly StackPanel _top = new() { Spacing = 2 };
    private readonly StackPanel _footer = new() { Spacing = 2 };
    private readonly List<SectionView> _sections = [];
    private ModulePage? _selected;

    public event EventHandler<ModulePage>? PageRequested;

    public bool IsCollapsed { get; private set; }

    public Sidebar(ModuleRegistry modules, FrameworkElement? footerAccessory)
    {
        foreach (var m in modules.All)
        {
            var isFooter = m.Placement == NavPlacement.Footer;
            var view = new SectionView(m, isFooter ? footerAccessory : null);
            view.HeaderClicked += OnHeaderClicked;
            view.PageClicked += (_, p) => PageRequested?.Invoke(this, p);
            _sections.Add(view);
            (isFooter ? _footer : _top).Children.Add(view);
        }

        var grid = new Grid { RowDefinitions = { new RowDefinition(), new RowDefinition { Height = GridLength.Auto } } };
        var scroll = new ScrollViewer
        {
            Content = _top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 6, 0),
        };
        grid.Children.Add(scroll);
        Grid.SetRow(_footer, 1);
        _footer.Margin = new Thickness(0, 8, 6, 0);
        grid.Children.Add(_footer);
        Content = grid;
    }

    private void OnHeaderClicked(object? sender, EventArgs e)
    {
        var view = (SectionView)sender!;
        var m = view.Module;
        if (!m.HasSubsections)
        {
            PageRequested?.Invoke(this, m.Pages[0]);
            return;
        }
        if (IsCollapsed)
        {
            view.ShowPagesFlyout(_selected);
            return;
        }
        if (view.IsExpanded)
        {
            view.SetExpanded(false, animate: true);
            return;
        }
        foreach (var other in _sections.Where(s => s != view)) other.SetExpanded(false, animate: true);
        view.SetExpanded(true, animate: true);
        var target = view.SelectedPage ?? m.Pages.FirstOrDefault(p => !p.IsPlanned) ?? m.Pages[0];
        PageRequested?.Invoke(this, target);
    }

    public void Select(ModulePage page, bool animate = true)
    {
        _selected = page;
        foreach (var s in _sections)
        {
            var mine = s.Module == page.Section;
            if (mine && s.Module.HasSubsections && !s.IsExpanded) s.SetExpanded(true, animate);
            if (!mine && s.IsExpanded) s.SetExpanded(false, animate);
            s.SetSelected(mine ? page : null, animate);
        }
    }

    internal void ToggleFirstSectionForProbe()
    {
        var s = _sections.FirstOrDefault(x => x.Module.HasSubsections && x.Module.Id == "tweaks") ?? _sections.First(x => x.Module.HasSubsections);
        s.SetExpanded(!s.IsExpanded, animate: true);
    }

    public void SetCollapsed(bool collapsed, bool animate)
    {
        IsCollapsed = collapsed;
        foreach (var s in _sections) s.SetCompact(collapsed, animate);
    }
}

internal sealed partial class SectionView : StackPanel
{
    private const double SubHeight = 38, SubGap = 2, AnimMs = 280, HeaderHeight = 46;
    private static readonly EasingFunctionBase Ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };

    private readonly Button _header;
    private readonly TextBlock _title;
    private readonly FontIcon _icon;
    private readonly FontIcon? _chevron;
    private readonly RotateTransform _chevronRotation = new() { CenterX = 6, CenterY = 6 };
    private readonly Grid? _host;
    private readonly Border? _marker;
    private readonly TranslateTransform _markerMove = new();
    private readonly List<(ModulePage Page, Button Button)> _subs = [];
    private readonly Grid? _headerRow;
    private readonly FrameworkElement? _accessory;
    private double _expandedHeight;
    private bool _compact;

    public IModule Module { get; }
    public bool IsExpanded { get; private set; }
    public ModulePage? SelectedPage { get; private set; }

    public event EventHandler? HeaderClicked;
    public event EventHandler<ModulePage>? PageClicked;

    public SectionView(IModule module, FrameworkElement? accessory)
    {
        Module = module;
        _icon = new FontIcon { Glyph = module.Glyph, FontSize = 18, Width = 18 };
        _title = new TextBlock { Text = module.Title, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
        var row = new Grid { ColumnSpacing = 14 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(_icon);
        Grid.SetColumn(_title, 1);
        row.Children.Add(_title);
        if (module.HasSubsections)
        {
            _chevron = new FontIcon { Glyph = "", FontSize = 11, Width = 12, Height = 12, Opacity = 0.7, RenderTransform = _chevronRotation };
            Grid.SetColumn(_chevron, 2);
            row.Children.Add(_chevron);
        }
        _header = MakeRowButton(row, HeaderHeight);
        _header.Padding = new Thickness((HeaderHeight - 18) / 2, 0, 14, 0);
        _header.Click += (_, _) => HeaderClicked?.Invoke(this, EventArgs.Empty);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_header, module.Title);

        if (accessory is not null)
        {
            _accessory = accessory;
            _headerRow = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
            _headerRow.ColumnDefinitions.Add(new ColumnDefinition());
            _headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _headerRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _headerRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _headerRow.Children.Add(_header);
            _headerRow.Children.Add(accessory);
            PlaceAccessory();
            Children.Add(_headerRow);
        }
        else Children.Add(_header);

        if (!module.HasSubsections) return;

        var list = new StackPanel { Spacing = SubGap, Margin = new Thickness(38, 2, 0, 6) };
        foreach (var page in module.Pages)
        {
            var text = new TextBlock { Text = page.Title, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var content = new Grid { ColumnSpacing = 8 };
            content.ColumnDefinitions.Add(new ColumnDefinition());
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.Children.Add(text);
            if (page.IsPlanned)
            {
                var badge = new Border
                {
                    Background = (Brush)Application.Current.Resources["DkBadgePlannedBackground"],
                    CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 2), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = "Soon", FontSize = 10, Opacity = 0.8 },
                };
                Grid.SetColumn(badge, 1);
                content.Children.Add(badge);
            }
            var b = MakeRowButton(content, SubHeight);
            b.Padding = new Thickness(14, 0, 10, 0);
            b.Click += (_, _) => PageClicked?.Invoke(this, page);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, page.IsPlanned ? $"{page.Title} (coming soon)" : page.Title);
            _subs.Add((page, b));
            list.Children.Add(b);
        }
        _expandedHeight = list.Margin.Top + list.Margin.Bottom + _subs.Count * SubHeight + (_subs.Count - 1) * SubGap;

        var guide = new Border
        {
            Width = 1, Margin = new Thickness(23, 6, 0, 10), HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)),
        };
        _marker = new Border
        {
            Width = 3, Height = 20, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(22, 0, 0, 0), Opacity = 0,
            Background = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"],
            RenderTransform = _markerMove,
        };
        _host = new Grid { Height = 0, Opacity = 0, Children = { guide, list, _marker } };
        _host.SizeChanged += (_, e) => _host.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        Children.Add(_host);
    }

    private static Button MakeRowButton(UIElement content, double height)
    {
        var b = new Button
        {
            Content = content, Height = height, Padding = new Thickness(16, 0, 14, 0),
            CornerRadius = new CornerRadius(Deskify.Design.Pill.RadiusFor(height)), BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = new SolidColorBrush(Colors.Transparent),
        };
        b.Resources["ButtonBackground"] = new SolidColorBrush(Colors.Transparent);
        b.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Color.FromArgb(0x16, 0x80, 0x80, 0x80));
        b.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Color.FromArgb(0x0E, 0x80, 0x80, 0x80));
        b.Resources["ButtonBorderBrush"] = new SolidColorBrush(Colors.Transparent);
        b.Resources["ButtonBorderBrushPointerOver"] = new SolidColorBrush(Colors.Transparent);
        b.Resources["ButtonBorderBrushPressed"] = new SolidColorBrush(Colors.Transparent);
        return b;
    }

    private void PlaceAccessory()
    {
        if (_accessory is null) return;
        Grid.SetColumn(_accessory, _compact ? 0 : 1);
        Grid.SetRow(_accessory, _compact ? 1 : 0);
        _accessory.HorizontalAlignment = _compact ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        Grid.SetColumnSpan(_header, _compact ? 2 : 1);
        if (_headerRow is not null) _headerRow.ColumnSpacing = _compact ? 0 : 6;
    }

    public void SetExpanded(bool expanded, bool animate)
    {
        if (_host is null || IsExpanded == expanded) return;
        IsExpanded = expanded;
        ShowSubsections(animate);
        Animate(_chevronRotation, "Angle", expanded ? 90 : 0, animate);
    }

    private void ShowSubsections(bool animate)
    {
        if (_host is null) return;
        var open = IsExpanded && !_compact;
        Animate(_host, "Height", open ? _expandedHeight : 0, animate, dependent: true);
        Animate(_host, "Opacity", open ? 1 : 0, animate);
    }

    public void SetCompact(bool compact, bool animate)
    {
        if (_compact == compact) return;
        _compact = compact;
        ToolTipService.SetToolTip(_header, compact ? Module.Title : null);
        var fade = animate ? 140 : 0;
        if (compact)
        {
            Fade(_title, 0, fade, () => { if (_compact) _title.Visibility = Visibility.Collapsed; });
            if (_chevron is not null) Fade(_chevron, 0, fade, () => { if (_compact) _chevron.Visibility = Visibility.Collapsed; });
        }
        else
        {
            _title.Visibility = Visibility.Visible;
            Fade(_title, 1, animate ? AnimMs : 0, null);
            if (_chevron is not null) { _chevron.Visibility = Visibility.Visible; Fade(_chevron, 0.7, animate ? AnimMs : 0, null); }
        }
        PlaceAccessory();
        ShowSubsections(animate);
        UpdateHeaderHighlight();
    }

    public void ShowPagesFlyout(ModulePage? current)
    {
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.RightEdgeAlignedTop };
        foreach (var page in Module.Pages)
        {
            var item = new ToggleMenuFlyoutItem
            {
                Text = page.IsPlanned ? $"{page.Title} · soon" : page.Title,
                IsChecked = page == current,
            };
            item.Click += (_, _) => PageClicked?.Invoke(this, page);
            menu.Items.Add(item);
        }
        menu.ShowAt(_header);
    }

    public void SetSelected(ModulePage? page, bool animate)
    {
        SelectedPage = page?.Section == Module ? page : null;
        var inSection = SelectedPage is not null;
        var selectedBrush = (Brush)Application.Current.Resources["DkSelectedBrush"];

        UpdateHeaderHighlight();
        _title.FontWeight = inSection ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        _icon.Opacity = inSection ? 1 : 0.85;

        for (var i = 0; i < _subs.Count; i++)
        {
            var on = _subs[i].Page == SelectedPage;
            _subs[i].Button.Background = on ? selectedBrush : new SolidColorBrush(Colors.Transparent);
            if (on && _marker is not null)
            {
                var y = 2 + i * (SubHeight + SubGap) + (SubHeight - _marker.Height) / 2;
                Animate(_markerMove, "Y", y, animate && _marker.Opacity > 0);
            }
        }
        if (_marker is not null) Animate(_marker, "Opacity", SelectedPage is null ? 0 : 1, animate);
    }

    private void UpdateHeaderHighlight()
    {
        var on = SelectedPage is not null && (!Module.HasSubsections || _compact);
        _header.Background = on ? (Brush)Application.Current.Resources["DkSelectedBrush"] : new SolidColorBrush(Colors.Transparent);
    }

    private static void Fade(UIElement target, double to, double ms, Action? done)
    {
        var anim = new DoubleAnimation { To = to, Duration = TimeSpan.FromMilliseconds(ms), EasingFunction = Ease };
        Storyboard.SetTarget(anim, target);
        Storyboard.SetTargetProperty(anim, "Opacity");
        var sb = new Storyboard { Children = { anim } };
        if (done is not null) sb.Completed += (_, _) => done();
        sb.Begin();
    }

    private static void Animate(DependencyObject target, string property, double to, bool animate, bool dependent = false)
    {
        var anim = new DoubleAnimation
        {
            To = to,
            Duration = TimeSpan.FromMilliseconds(animate ? AnimMs : 0),
            EasingFunction = Ease,
            EnableDependentAnimation = dependent,
        };
        Storyboard.SetTarget(anim, target);
        Storyboard.SetTargetProperty(anim, property);
        var sb = new Storyboard();
        sb.Children.Add(anim);
        sb.Begin();
    }
}
