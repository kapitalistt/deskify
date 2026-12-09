using System.Diagnostics;
using Deskify.Core;
using Deskify.Core.Platform;
using Deskify.Modules;
using Deskify.Services;
using Deskify.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Deskify.Pages.Settings;

public sealed partial class AboutPage : Page
{
    public AboutPage()
    {
        InitializeComponent();
        VersionCard.Description = $"Deskify {AppInfo.Version} · {WindowsVersion.FriendlyName}";
        DataCard.Description = AppPaths.Root;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page) Header.Bind(page);
    }

    private async void GitHub_Click(object sender, RoutedEventArgs e) =>
        await Windows.System.Launcher.LaunchUriAsync(new Uri(MainWindow.RepositoryUrl));

    private void OpenData_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.Root);
    private void OpenLogs_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.LogsDir);

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Deskify.Core.Logging.Log.Error("Settings", $"Could not open {path}.", ex);
            ErrorText.Text = $"Could not open {path}.";
            ErrorText.Visibility = Visibility.Visible;
        }
    }
}
