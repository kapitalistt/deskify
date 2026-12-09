using Deskify.Core.Configs;
using Deskify.Design.Controls;
using Deskify.Modules;
using Deskify.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;

namespace Deskify.Pages.Settings;

public sealed partial class ConfigsPage : Page
{
    private readonly ConfigService _configs = App.Current!.Configs;

    public ConfigsPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            App.Current!.Settings.Changed += OnChanged;
            _configs.Applied += OnChanged;
            Rebuild();
        };
        Unloaded += (_, _) =>
        {
            App.Current!.Settings.Changed -= OnChanged;
            _configs.Applied -= OnChanged;
        };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is ModulePage page) Header.Bind(page);
    }

    private void OnChanged(object? sender, EventArgs e) => DispatcherQueue.TryEnqueue(Rebuild);

    private void Rebuild()
    {
        var n = _configs.ChangeCount;
        ActiveCard.Header = _configs.Active;
        ActiveCard.Description = n switch
        {
            0 => "Everything is saved.",
            1 => "1 unsaved change.",
            _ => $"{n} unsaved changes.",
        };
        SaveButton.IsEnabled = DiscardButton.IsEnabled = n > 0;

        ConfigList.Children.Clear();
        foreach (var name in _configs.List())
            ConfigList.Children.Add(BuildRow(name));
    }

    private SettingCard BuildRow(string name)
    {
        var active = name.Equals(_configs.Active, StringComparison.OrdinalIgnoreCase);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (active)
        {
            actions.Children.Add(new Border
            {
                Style = (Style)Application.Current.Resources["DkBadge"],
                Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["DkBadgeReadyBackground"],
                Child = new TextBlock { Text = "Active", FontSize = 11 },
            });
        }
        else
        {
            var use = new Button { Content = "Switch" };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(use, $"Switch to {name}");
            use.Click += async (_, _) => await ConfigActions.SwitchAsync(XamlRoot, name);
            actions.Children.Add(use);
        }

        var menu = new MenuFlyout();
        void Add(string text, string glyph, Func<Task> run, bool enabled = true)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
            item.Click += async (_, _) => await run();
            menu.Items.Add(item);
        }
        Add("Rename…", "", () => RenameAsync(name));
        Add("Duplicate…", "", () => DuplicateAsync(name));
        Add("Export…", "", () => ExportAsync(name));
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Delete", "", () => DeleteAsync(name), enabled: !active);

        var more = new Button { Content = new FontIcon { Glyph = "", FontSize = 14 }, Width = 40, Padding = new Thickness(0), Flyout = menu };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(more, $"More actions for {name}");
        actions.Children.Add(more);

        return new SettingCard
        {
            Glyph = active ? "" : "",
            Header = name,
            Description = active ? "In use now" : "",
            Action = actions,
        };
    }

    private async Task RenameAsync(string name)
    {
        var to = await Dialogs.AskNameAsync(XamlRoot, $"Rename “{name}”", name, "Rename");
        if (to is not null && to != name) await ConfigActions.RunAsync(XamlRoot, () => _configs.Rename(name, to));
        Rebuild();
    }

    private async Task DuplicateAsync(string name)
    {
        var to = await Dialogs.AskNameAsync(XamlRoot, $"Duplicate “{name}”", _configs.UniqueName(name + " copy"), "Duplicate");
        if (to is not null) await ConfigActions.RunAsync(XamlRoot, () => _configs.Duplicate(name, to));
        Rebuild();
    }

    private async Task DeleteAsync(string name)
    {
        if (!await Dialogs.ConfirmAsync(XamlRoot, $"Delete “{name}”?", "The config file is removed. This can't be undone unless you exported it.", "Delete")) return;
        await ConfigActions.RunAsync(XamlRoot, () => _configs.Delete(name));
        Rebuild();
    }

    private async Task ExportAsync(string name)
    {
        var picker = new FileSavePicker { SuggestedFileName = name, SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeChoices.Add("Deskify config", [".json"]);
        InitPicker(picker);
        var file = await picker.PickSaveFileAsync();
        if (file is not null) await ConfigActions.RunAsync(XamlRoot, () => _configs.Export(name, file.Path));
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".json");
        InitPicker(picker);
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        await ConfigActions.RunAsync(XamlRoot, () => _configs.Import(file.Path));
        Rebuild();
    }

    private static void InitPicker(object picker) =>
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.Current!.Window!));

    private async void Save_Click(object sender, RoutedEventArgs e) => await ConfigActions.RunAsync(XamlRoot, _configs.Save);
    private async void Discard_Click(object sender, RoutedEventArgs e) => await ConfigActions.RunAsync(XamlRoot, _configs.Discard);
    private async void NewCurrent_Click(object sender, RoutedEventArgs e) => await ConfigActions.NewAsync(XamlRoot, fromDefaults: false);
    private async void NewDefaults_Click(object sender, RoutedEventArgs e) => await ConfigActions.NewAsync(XamlRoot, fromDefaults: true);
}
