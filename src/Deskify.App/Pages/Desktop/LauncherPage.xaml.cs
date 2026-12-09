using Deskify.Core.Desktop;
using Deskify.Core.Input;
using Deskify.Modules;
using Deskify.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Deskify.Pages.Desktop;

public sealed partial class LauncherPage : Page
{
    private bool _loading = true;

    public LauncherPage()
    {
        InitializeComponent();
        var l = App.Current!.Widgets!.Current.Launcher;
        EnabledToggle.IsOn = l.Enabled;
        AppsToggle.IsOn = l.SearchApps;
        FoldersToggle.IsOn = l.SearchFolders;
        FilesToggle.IsOn = l.SearchFiles;
        IconSizeSlider.Value = Math.Clamp(l.IconSize, LauncherSettings.MinIconSize, LauncherSettings.MaxIconSize);
        IconSizeSlider.ValueChanged += (_, v) => { if (!_loading) Save(x => x.IconSize = (int)Math.Round(v)); };
        HotkeyBox.Value = Hotkey.TryParse(l.Hotkey, out var hk) ? hk : null;
        HotkeyBox.HotkeyChanged += (_, k) =>
        {
            var previous = App.Current.Widgets.Current.Launcher.Hotkey;
            Save(x => x.Hotkey = k?.ToString() ?? "");
            var result = App.Current.Launcher?.Apply(App.Current.Widgets.Current.Launcher);
            if (result is HotkeyResult.InUse or HotkeyResult.Invalid)
            {
                ShowError(result == HotkeyResult.InUse ? $"{k} is already used by another app. Try a different combination." : "That shortcut can't be used.");
                Save(x => x.Hotkey = previous);
                HotkeyBox.Value = Hotkey.TryParse(previous, out var p) ? p : null;
            }
            else ErrorText.Visibility = Visibility.Collapsed;
        };
        UpdateIndexCard();
        _loading = false;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page) Header.Bind(page);
    }

    private static void Save(Action<LauncherSettings> change) => App.Current!.Widgets!.Update(d => change(d.Launcher));

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Save(x =>
        {
            x.Enabled = EnabledToggle.IsOn;
            x.SearchApps = AppsToggle.IsOn;
            x.SearchFolders = FoldersToggle.IsOn;
            x.SearchFiles = FilesToggle.IsOn;
        });
    }

    private void UpdateIndexCard()
    {
        var index = App.Current!.Launcher?.Index;
        IndexCard.Description = index is null || index.Count == 0
            ? "Building…"
            : $"{index.Count:N0} items, updated {index.BuiltAt:t}. Refreshes by itself every 30 minutes of use.";
    }

    private async void Rebuild_Click(object sender, RoutedEventArgs e)
    {
        IndexCard.Description = "Building…";
        if (App.Current!.Launcher is { } l) await l.RebuildAsync(App.Current.Widgets!.Current.Launcher);
        UpdateIndexCard();
    }

    private void Try_Click(object sender, RoutedEventArgs e) => App.Current?.Launcher?.Show();

    private void ShowError(string text) { ErrorText.Text = text; ErrorText.Visibility = Visibility.Visible; }
}
