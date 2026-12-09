using Deskify.Core.Tweaks;
using Deskify.Modules;
using Deskify.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Deskify.Pages.Tweaks;

public sealed partial class TrayTweaksPage : Page
{
    private readonly ITweakBackend _backend = App.Current!.Tweaks;
    private readonly List<TweakCard> _cards = [];

    public TrayTweaksPage()
    {
        InitializeComponent();
        foreach (var t in TweakCatalog.Tray)
        {
            var card = new TweakCard(t, _backend.GetInstallPage(t)) { Margin = new Thickness(0, 0, 0, 4) };
            card.Changed += (_, _) => UpdateApplyBar();
            _cards.Add(card);
            Cards.Children.Add(card);
        }
        Refresh();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page) Header.Bind(page);
    }

    private void Refresh()
    {
        var status = _backend.GetStatus();
        EngineCard.Header = _backend.Name + (status.Version is { } v ? $" {v}" : "");
        var installed = _cards.Count(c => _backend.GetState(c.Tweak).Installed);
        EngineCard.Description = status.IsReady
            ? $"{status.Message} {installed} of {_cards.Count} tray mods are installed in it."
            : status.Message + " Open Details for how to get it.";
        foreach (var c in _cards) c.Load(_backend.GetState(c.Tweak), status.IsReady);
        UndoButton.Visibility = status.IsReady && _backend.CanUndo ? Visibility.Visible : Visibility.Collapsed;
        UpdateApplyBar();
    }

    private void UpdateApplyBar()
    {
        var n = _cards.Sum(c => c.PendingCount);
        ApplyBar.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        PendingText.Text = n == 1 ? "1 change ready to apply" : $"{n} changes ready to apply";
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var changes = _cards.Select(c => c.GetChange()).OfType<TweakChange>().ToList();
        ApplyButton.IsEnabled = false;
        try
        {
            var result = await _backend.ApplyAsync(changes);
            if (result.Outcome == ApplyOutcome.Failed) await Dialogs.ShowErrorAsync(XamlRoot, "The tweaks were not applied. " + result.Message);
            if (result.Outcome == ApplyOutcome.Applied) Refresh();
        }
        catch (Exception ex)
        {
            await Dialogs.ShowErrorAsync(XamlRoot, "The tweaks were not applied. " + ex.Message);
        }
        finally { ApplyButton.IsEnabled = true; }
    }

    private void Discard_Click(object sender, RoutedEventArgs e)
    {
        foreach (var c in _cards) c.Discard();
        UpdateApplyBar();
    }

    private async void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (!await Dialogs.ConfirmAsync(XamlRoot, "Undo the last apply?", "The tray tweaks go back to how they were before your last Apply.", "Undo")) return;
        var result = await _backend.UndoLastAsync();
        if (result.Outcome == ApplyOutcome.Failed) await Dialogs.ShowErrorAsync(XamlRoot, result.Message);
        Refresh();
    }

    private void Engine_Click(object sender, RoutedEventArgs e) => App.Current?.Window?.Navigate("tweaks/windhawk");
}
