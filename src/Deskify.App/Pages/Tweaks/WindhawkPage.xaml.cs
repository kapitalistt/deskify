using Deskify.Core.Tweaks;
using Deskify.Core.Tweaks.Windhawk;
using Deskify.Design.Controls;
using Deskify.Modules;
using Deskify.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Deskify.Pages.Tweaks;

public sealed partial class WindhawkPage : Page
{
    private readonly ITweakBackend _backend = App.Current!.Tweaks;

    public WindhawkPage()
    {
        InitializeComponent();
        Refresh();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page) Header.Bind(page);
    }

    private void Refresh()
    {
        var status = _backend.GetStatus();
        StatusCard.Header = status.Version is { } v ? $"Windhawk {v}" : "Windhawk";
        StatusCard.Description = status.Location is { } loc ? $"{status.Message} {loc}" : status.Message;
        var installed = status.Availability is not BackendAvailability.NotInstalled;
        OpenButton.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        DownloadButton.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;

        ModList.Children.Clear();
        var missing = 0;
        foreach (var t in TweakCatalog.All)
        {
            var state = _backend.GetState(t);
            if (!state.Installed) missing++;
            var action = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (!state.Installed)
            {
                var get = new Button { Content = "Get in Windhawk" };
                var page = _backend.GetInstallPage(t);
                get.Click += async (_, _) => await Windows.System.Launcher.LaunchUriAsync(page);
                action.Children.Add(get);
            }
            var open = new Button { Content = "Set up" };
            open.Click += (_, _) => App.Current?.Window?.Navigate(App.Current.Modules.FindPage("tweaks/tray")!, t.Title);
            action.Children.Add(open);
            ModList.Children.Add(new SettingCard
            {
                Glyph = t.Glyph,
                Header = t.Title,
                Description = state.Installed
                    ? $"Installed · v{state.Version} · {(state.Enabled ? "on" : "off")}"
                    : t.Windows11Only && !Deskify.Core.Platform.WindowsVersion.IsWindows11 ? "Not installed · needs Windows 11" : "Not installed",
                Action = action,
            });
        }
        StepsCard.Visibility = !installed || missing > 0 ? Visibility.Visible : Visibility.Collapsed;
        DownloadStep.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        ModsStepNumber.Text = installed ? "1." : "2.";
        BackStepNumber.Text = installed ? "2." : "3.";
        StepsTitle.Text = installed ? $"{missing} of {TweakCatalog.All.Count} supported mods are not installed yet" : "Get Windhawk";
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();
    private void Open_Click(object sender, RoutedEventArgs e) => TweakHost.OpenWindhawk();
    private async void Download_Click(object sender, RoutedEventArgs e) => await Windows.System.Launcher.LaunchUriAsync(WindhawkBackend.DownloadPage);
}
