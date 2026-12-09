using Deskify.Core.Input;
using Deskify.Core.Platform;
using Deskify.Core.Settings;
using Deskify.Modules;
using Deskify.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Deskify.Pages.Settings;

public sealed partial class StartupPage : Page
{
    private readonly SettingsService _settings = App.Current!.Settings;
    private bool _loading = true;

    public StartupPage()
    {
        InitializeComponent();
        var s = _settings.Current;
        OpenHotkeyBox.Value = Hotkey.TryParse(s.Behavior.OpenHotkey, out var hk) ? hk : null;
        OpenHotkeyBox.HotkeyChanged += OpenHotkeyBox_HotkeyChanged;
        AutostartToggle.IsOn = Autostart.IsEnabled();
        StartMinimizedToggle.IsOn = s.Behavior.StartMinimized;
        CloseToTrayToggle.IsOn = s.Behavior.CloseToTray;
        _loading = false;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page) Header.Bind(page);
    }

    private void AutostartToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var want = AutostartToggle.IsOn;
        if (Autostart.SetEnabled(want, AppInfo.ExePath))
        {
            _settings.Update(s => s.Behavior.StartWithWindows = want);
            HideError();
        }
        else
        {
            _loading = true;
            AutostartToggle.IsOn = !want;
            _loading = false;
            ShowError("Could not change the startup setting. Details are in the log.");
        }
    }

    private void OpenHotkeyBox_HotkeyChanged(object? sender, Hotkey? hotkey)
    {
        var previous = Hotkey.TryParse(_settings.Current.Behavior.OpenHotkey, out var p) ? p : (Hotkey?)null;
        switch (App.Current!.SetOpenHotkey(hotkey))
        {
            case HotkeyResult.Ok:
                HideError();
                break;
            case HotkeyResult.InUse:
                ShowError($"{hotkey} is already used by another app. Try a different combination.");
                OpenHotkeyBox.Value = previous;
                App.Current.SetOpenHotkey(previous, save: false);
                break;
            default:
                ShowError("That shortcut can't be used. Combine Ctrl, Alt, Shift or Win with another key.");
                OpenHotkeyBox.Value = previous;
                break;
        }
    }

    private void StartMinimizedToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) _settings.Update(s => s.Behavior.StartMinimized = StartMinimizedToggle.IsOn);
    }

    private void CloseToTrayToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) _settings.Update(s => s.Behavior.CloseToTray = CloseToTrayToggle.IsOn);
    }

    private void ShowError(string text) { ErrorText.Text = text; ErrorText.Visibility = Visibility.Visible; }
    private void HideError() => ErrorText.Visibility = Visibility.Collapsed;
}
