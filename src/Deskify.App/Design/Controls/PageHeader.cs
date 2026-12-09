using Deskify.Modules;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace Deskify.Design.Controls;

[ContentProperty(Name = nameof(Subtitle))]
public sealed partial class PageHeader : UserControl
{
    private readonly TextBlock _kicker;
    private readonly TextBlock _title;
    private readonly TextBlock _subtitle;
    private readonly Button _putBack;
    private IReadOnlyList<string> _paths = [];

    public PageHeader()
    {
        _kicker = HeadingStyle.Create("", 12, 300, FontWeights.SemiBold);
        _kicker.Opacity = 0.6;
        _kicker.Visibility = Visibility.Collapsed;
        _title = HeadingStyle.Create("", 32, 420, FontWeights.Normal);
        _subtitle = new TextBlock { Style = (Style)Application.Current.Resources["DkPageSubtitle"], Margin = new Thickness(2, 6, 0, 18), Visibility = Visibility.Collapsed };

        _putBack = new Button
        {
            CornerRadius = new CornerRadius(13), Height = 36, Padding = new Thickness(14, 0, 16, 0),
            VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { new FontIcon { Glyph = "", FontSize = 13 }, new TextBlock { Text = "Put back" } },
            },
        };
        ToolTipService.SetToolTip(_putBack, "Return the settings on this page to the saved config");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_putBack, "Put back");
        _putBack.Click += async (_, _) =>
            await Services.ConfigActions.RunAsync(XamlRoot, () => App.Current!.Configs.PutBack(_paths));

        var titles = new StackPanel { Spacing = 2 };
        titles.Children.Add(_kicker);
        titles.Children.Add(_title);
        var grid = new Grid { ColumnSpacing = 16, Margin = new Thickness(4, 22, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(titles);
        Grid.SetColumn(_putBack, 1);
        grid.Children.Add(_putBack);

        var root = new StackPanel();
        root.Children.Add(grid);
        root.Children.Add(_subtitle);
        Content = root;

        Loaded += (_, _) => { App.Current!.Settings.Changed += OnSettingsChanged; Refresh(); };
        Unloaded += (_, _) => App.Current!.Settings.Changed -= OnSettingsChanged;
    }

    public string Title
    {
        get => _title.Text;
        set => _title.Text = value.ToUpperInvariant();
    }

    public string Kicker
    {
        get => _kicker.Text;
        set
        {
            _kicker.Text = value.ToUpperInvariant();
            _kicker.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public string Subtitle
    {
        get => _subtitle.Text;
        set
        {
            _subtitle.Text = value;
            _subtitle.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public IReadOnlyList<string> Paths
    {
        get => _paths;
        set { _paths = value ?? []; Refresh(); }
    }

    public void Bind(ModulePage page)
    {
        Title = page.Title;
        Kicker = page.Section.HasSubsections ? page.Section.Title : "";
        if (string.IsNullOrEmpty(Subtitle)) Subtitle = page.Description;
        if (page.ConfigPaths is { } p) Paths = p;
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => DispatcherQueue.TryEnqueue(Refresh);

    private void Refresh()
    {
        var n = _paths.Count == 0 ? 0 : App.Current!.Configs.ChangesUnder(_paths);
        _putBack.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        ((TextBlock)((StackPanel)_putBack.Content).Children[1]).Text = n > 1 ? $"Put back {n}" : "Put back";
    }
}
