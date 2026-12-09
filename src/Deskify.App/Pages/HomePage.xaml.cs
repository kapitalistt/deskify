using Deskify.Core.Platform;
using Deskify.Modules;
using Deskify.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Deskify.Pages;

public sealed partial class HomePage : Page
{
    public HomePage()
    {
        InitializeComponent();
        VersionText.Text = $"Version {AppInfo.Version}";
        OsText.Text = WindowsVersion.FriendlyName;
        OsNote.Text = !WindowsVersion.IsSupported
            ? "This Windows version is older than Windows 10 1809 and is not supported."
            : WindowsVersion.IsWindows11
                ? "All Deskify features are available on this version."
                : "Windows 10: some taskbar tweaks and the Mica material are Windows 11 only. Deskify marks them where they apply.";

        Deskify.Design.HeadingStyle.Apply(WelcomeText, 300);
        Deskify.Design.Pill.Attach(PcCard);
        var app = App.Current!;
        SectionsRepeater.ItemsSource = app.Modules.All.Where(m => m.Id is not "home").Select(BuildCard).ToList();
    }

    private UIElement BuildCard(IModule m)
    {
        var badge = new Border
        {
            Style = (Style)Application.Current.Resources["DkBadge"],
            Background = (Brush)Application.Current.Resources[m.IsAvailable ? "DkBadgeReadyBackground" : "DkBadgePlannedBackground"],
            Child = new TextBlock
            {
                FontSize = 11,
                Text = m.IsAvailable ? "Ready" : $"Planned · stage {m.Pages.Min(p => p.PlannedStage)}",
            },
            HorizontalAlignment = HorizontalAlignment.Right,
        };

        var header = new Grid { ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new FontIcon { Glyph = m.Glyph, FontSize = 18, VerticalAlignment = VerticalAlignment.Center });
        var title = Deskify.Design.HeadingStyle.Create(m.Title, 13, 220, Microsoft.UI.Text.FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(title, 1);
        Grid.SetColumn(badge, 2);
        header.Children.Add(title);
        header.Children.Add(badge);

        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(header);
        body.Children.Add(new TextBlock
        {
            Text = m.Description,
            Style = (Style)Application.Current.Resources["DkCaption"],
        });

        var button = new Deskify.Design.Controls.PanelButton
        {
            Content = body,
            VerticalAlignment = VerticalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(26, 16, 22, 16),
            MaxCornerRadius = 24,
        };
        AutomationProperties_SetName(button, m.Title);
        button.Click += (_, _) => App.Current?.Window?.Navigate(m.Id);
        return button;
    }

    private static void AutomationProperties_SetName(DependencyObject o, string name) =>
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(o, name);
}
