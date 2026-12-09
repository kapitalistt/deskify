using Deskify.Core.Logging;
using Deskify.Design.Controls;
using Deskify.Modules;
using Deskify.Services;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;
using Windows.System;

namespace Deskify.Shell;

public sealed partial class MainWindow : Window
{
    public const string RepositoryUrl = "https://github.com/kapitalistt/deskify";

    private readonly App _app;
    private readonly AppearanceService _appearance;
    private readonly Sidebar _sidebar;
    private readonly SearchIndex _search;
    private ModulePage? _current;

    public MainWindow(App app)
    {
        _app = app;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(AppInfo.IconPath);
        AppWindow.Title = "Deskify";
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = Scale(900);
            p.PreferredMinimumHeight = Scale(560);
        }

        Native.RemoveAccentBorder(WinRT.Interop.WindowNative.GetWindowHandle(this));
        _appearance = new AppearanceService(this, Root);
        _appearance.Apply(app.Settings.Current.Appearance);
        app.Settings.Changed += (_, _) => DispatcherQueue.TryEnqueue(() => _appearance.Apply(app.Settings.Current.Appearance));
        app.Settings.Settled += (_, _) => DispatcherQueue.TryEnqueue(UpdateConfigButton);
        app.Configs.Applied += (_, _) => DispatcherQueue.TryEnqueue(ReloadPage);

        _search = new SearchIndex(app.Modules);
        _sidebar = new Sidebar(app.Modules, CreateGitHubButton());
        _sidebar.PageRequested += (_, page) => Navigate(page);
        SidebarHost.Child = _sidebar;
        SetSidebarCollapsed(app.Settings.Current.Window.SidebarCollapsed, animate: false);

        var ctrlB = new KeyboardAccelerator { Key = VirtualKey.B, Modifiers = VirtualKeyModifiers.Control };
        ctrlB.Invoked += (_, e) => { SidebarToggle_Click(this, new RoutedEventArgs()); e.Handled = true; };
        Root.KeyboardAccelerators.Add(ctrlB);

        var ctrlK = new KeyboardAccelerator { Key = VirtualKey.K, Modifiers = VirtualKeyModifiers.Control };
        ctrlK.Invoked += (_, e) => { SearchBox.Focus(FocusState.Keyboard); e.Handled = true; };
        Root.KeyboardAccelerators.Add(ctrlK);
        Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;

        SearchHost.SizeChanged += (_, _) => UpdateDragRegions();
        ConfigButton.SizeChanged += (_, _) => UpdateDragRegions();
        SidebarToggle.SizeChanged += (_, _) => UpdateDragRegions();
        SearchHost.LayoutUpdated += (_, _) => { if (_regionsDirty) { _regionsDirty = false; UpdateDragRegions(); } };
        Root.SizeChanged += (_, _) => UpdateDragRegions();

        UpdateConfigButton();
        var start = app.Modules.FindPage(app.Settings.Current.Window.LastPage) ?? app.Modules.All[0].Pages[0];
        Navigate(start, animateSidebar: false);
        RestoreWindowState();
        AppWindow.Closing += OnClosing;
        StartPerfProbeIfAsked();
    }


    public void Navigate(string id)
    {
        if (_app.Modules.FindPage(id) is { } page) Navigate(page);
    }

    public void Navigate(ModulePage page, string? anchor = null, bool animateSidebar = true)
    {
        _sidebar.Select(page, animateSidebar);
        if (_current != page)
        {
            try
            {
                ContentFrame.Navigate(page.PageType, page, new EntranceNavigationTransitionInfo());
            }
            catch (Exception ex)
            {
                Log.Error("Window", $"Could not open page '{page.Id}'.", ex);
                if (_current is not null) _sidebar.Select(_current, animateSidebar);
                else if (page.Id != "home" && _app.Modules.FindPage("home") is { } home) Navigate(home, null, animateSidebar);
                return;
            }
            _current = page;
            ContentFrame.BackStack.Clear();
            _app.Settings.Update(s => s.Window.LastPage = page.Id, notify: false);
        }
        if (anchor is not null) RevealWhenLoaded(anchor);
    }

    private void ReloadPage()
    {
        if (_current is null) return;
        ContentFrame.Navigate(_current.PageType, _current, new SuppressNavigationTransitionInfo());
        ContentFrame.BackStack.Clear();
        UpdateConfigButton();
    }

    private void RevealWhenLoaded(string anchor)
    {
        void Try()
        {
            if (ContentFrame.Content is not FrameworkElement page) return;
            foreach (var target in Descendants<FrameworkElement>(page).OfType<Deskify.Design.IRevealTarget>())
                if (target.TryReveal(anchor)) return;
            var card = Descendants<SettingCard>(page).FirstOrDefault(c => c.Header == anchor);
            if (card is not null) card.Flash();
        }
        if (ContentFrame.Content is FrameworkElement { IsLoaded: true }) Try();
        else if (ContentFrame.Content is FrameworkElement fe)
        {
            void OnLoaded(object s, RoutedEventArgs e) { fe.Loaded -= OnLoaded; DispatcherQueue.TryEnqueue(Try); }
            fe.Loaded += OnLoaded;
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) yield return t;
            foreach (var d in Descendants<T>(c)) yield return d;
        }
    }


    private bool _regionsDirty;

    private void SidebarToggle_Click(object sender, RoutedEventArgs e)
    {
        var collapse = !_sidebar.IsCollapsed;
        SetSidebarCollapsed(collapse, animate: true);
        _app.Settings.Update(s => s.Window.SidebarCollapsed = collapse, notify: false);
    }

    private void SetSidebarCollapsed(bool collapsed, bool animate)
    {
        _sidebar.SetCollapsed(collapsed, animate);
        var tip = collapsed ? "Expand sidebar (Ctrl+B)" : "Collapse sidebar (Ctrl+B)";
        ToolTipService.SetToolTip(SidebarToggle, tip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(SidebarToggle, collapsed ? "Expand sidebar" : "Collapse sidebar");
        SidebarToggleIcon.Glyph = collapsed ? "" : "";

        var sidebarTo = collapsed ? Sidebar.CollapsedWidth : Sidebar.ExpandedWidth;
        var brandTo = Math.Max(0, sidebarTo + SidebarHost.Margin.Left + SidebarHost.Margin.Right - AppTitleBar.Padding.Left
                                   - SidebarToggle.Width - 2 * AppTitleBar.ColumnSpacing);
        var ms = animate ? 300 : 0;
        var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
        var sb = new Storyboard();
        void Add(DependencyObject target, string property, double to, bool dependent)
        {
            var a = new DoubleAnimation { To = to, Duration = TimeSpan.FromMilliseconds(ms), EasingFunction = ease, EnableDependentAnimation = dependent };
            Storyboard.SetTarget(a, target);
            Storyboard.SetTargetProperty(a, property);
            sb.Children.Add(a);
        }
        if (double.IsNaN(SidebarHost.Width)) SidebarHost.Width = sidebarTo;
        if (double.IsNaN(BrandHost.Width)) BrandHost.Width = brandTo;
        Add(SidebarHost, "Width", sidebarTo, true);
        Add(BrandHost, "Width", brandTo, true);
        Add(BrandContent, "Opacity", collapsed ? 0 : 1, false);
        sb.Completed += (_, _) => UpdateDragRegions();
        _regionsDirty = true;
        sb.Begin();
    }


    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            sender.ItemsSource = _search.Search(sender.Text);
        ShortcutHint.Visibility = sender.Text.Length == 0 && !_searchFocused ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var entry = args.ChosenSuggestion as SearchEntry ?? _search.Search(args.QueryText, 1).FirstOrDefault();
        if (entry is null || _app.Modules.FindPage(entry.PageId) is not { } page) return;
        sender.Text = "";
        sender.ItemsSource = null;
        Navigate(page, entry.Anchor);
        ContentFrame.Focus(FocusState.Programmatic);
    }

    private bool _searchFocused;

    private void SearchBox_GotFocus(object sender, RoutedEventArgs e)
    {
        _searchFocused = true;
        ShortcutHint.Visibility = Visibility.Collapsed;
    }

    private void SearchBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _searchFocused = false;
        ShortcutHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }


    private void UpdateConfigButton()
    {
        var changes = _app.Configs.ChangeCount;
        ConfigName.Text = _app.Configs.Active;
        ChangesDot.Visibility = ChangesText.Visibility = changes > 0 ? Visibility.Visible : Visibility.Collapsed;
        ChangesText.Text = changes == 1 ? "1 change" : $"{changes} changes";
        ToolTipService.SetToolTip(ConfigButton, changes > 0 ? $"Config “{_app.Configs.Active}” has unsaved changes" : $"Config “{_app.Configs.Active}”");
    }

    private void ConfigMenu_Opening(object sender, object e)
    {
        var root = Root.XamlRoot;
        ConfigMenu.Items.Clear();
        foreach (var name in _app.Configs.List())
        {
            var item = new RadioMenuFlyoutItem { Text = name, GroupName = "configs", IsChecked = name.Equals(_app.Configs.Active, StringComparison.OrdinalIgnoreCase) };
            item.Click += async (_, _) => await ConfigActions.SwitchAsync(root, name);
            ConfigMenu.Items.Add(item);
        }
        ConfigMenu.Items.Add(new MenuFlyoutSeparator());
        var changes = _app.Configs.ChangeCount;
        var save = new MenuFlyoutItem { Text = changes > 0 ? $"Save changes ({changes})" : "Save changes", IsEnabled = changes > 0, Icon = new FontIcon { Glyph = "" } };
        save.Click += async (_, _) => await ConfigActions.RunAsync(root, _app.Configs.Save);
        var discard = new MenuFlyoutItem { Text = "Discard changes", IsEnabled = changes > 0, Icon = new FontIcon { Glyph = "" } };
        discard.Click += async (_, _) => await ConfigActions.RunAsync(root, _app.Configs.Discard);
        ConfigMenu.Items.Add(save);
        ConfigMenu.Items.Add(discard);
        ConfigMenu.Items.Add(new MenuFlyoutSeparator());
        var create = new MenuFlyoutItem { Text = "New config…", Icon = new FontIcon { Glyph = "" } };
        create.Click += async (_, _) => await ConfigActions.NewAsync(root, fromDefaults: false);
        var manage = new MenuFlyoutItem { Text = "Manage configs", Icon = new FontIcon { Glyph = "" } };
        manage.Click += (_, _) => Navigate("settings/configs");
        ConfigMenu.Items.Add(create);
        ConfigMenu.Items.Add(manage);
    }


    private Button CreateGitHubButton()
    {
        var b = new Button
        {
            Width = 46, Height = 46, CornerRadius = new CornerRadius(16), Padding = new Thickness(0),
            Background = (Brush)Application.Current.Resources["DkPanelBrush"],
            BorderBrush = (Brush)Application.Current.Resources["DkPanelBorderBrush"],
            Content = new PathIcon
            {
                Width = 18, Height = 18,
                Data = (Geometry)Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(typeof(Geometry),
                    "M8 0C3.58 0 0 3.58 0 8c0 3.54 2.29 6.53 5.47 7.59.4.07.55-.17.55-.38 0-.19-.01-.82-.01-1.49-2.01.37-2.53-.49-2.69-.94-.09-.23-.48-.94-.82-1.13-.28-.15-.68-.52-.01-.53.63-.01 1.08.58 1.23.82.72 1.21 1.87.87 2.33.66.07-.52.28-.87.51-1.07-1.78-.2-3.64-.89-3.64-3.95 0-.87.31-1.59.82-2.15-.08-.2-.36-1.02.08-2.12 0 0 .67-.21 2.2.82.64-.18 1.32-.27 2-.27.68 0 1.36.09 2 .27 1.53-1.04 2.2-.82 2.2-.82.44 1.1.16 1.92.08 2.12.51.56.82 1.27.82 2.15 0 3.07-1.87 3.75-3.65 3.95.29.25.54.73.54 1.48 0 1.07-.01 1.93-.01 2.2 0 .21.15.46.55.38A8.013 8.013 0 0016 8c0-4.42-3.58-8-8-8z"),
            },
        };
        ToolTipService.SetToolTip(b, "Deskify on GitHub");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, "Deskify on GitHub");
        b.Click += async (_, _) => await Launcher.LaunchUriAsync(new Uri(RepositoryUrl));
        return b;
    }

    private void UpdateDragRegions()
    {
        if (Root.XamlRoot is null) return;
        var scale = Root.XamlRoot.RasterizationScale;
        RectInt32 RectOf(FrameworkElement e)
        {
            var r = e.TransformToVisual(null).TransformBounds(new Windows.Foundation.Rect(0, 0, e.ActualWidth, e.ActualHeight));
            return new RectInt32((int)(r.X * scale), (int)(r.Y * scale), (int)(r.Width * scale), (int)(r.Height * scale));
        }
        try
        {
            InputNonClientPointerSource.GetForWindowId(AppWindow.Id)
                .SetRegionRects(NonClientRegionKind.Passthrough, [RectOf(SidebarToggle), RectOf(SearchHost), RectOf(ConfigButton)]);
        }
        catch (Exception ex) { Log.Debug("Window", "Could not set title bar regions: " + ex.Message); }
    }

    public void ShowAndActivate()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        AppWindow.Show();
        Activate();
        Native.ForceForeground(WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        SaveWindowState();
        args.Cancel = true;
        if (_app.ShouldHideOnClose)
        {
            sender.Hide();
            Log.Info("Window", "Hidden to tray.");
        }
        else _app.Exit();
    }


    private int Scale(int dip) => (int)Math.Round(dip * Native.GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0);

    public void SaveWindowState()
    {
        try
        {
            var maximized = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized };
            var minimized = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized };
            if (minimized || AppWindow.Size.Width == 0) return;
            _app.Settings.Update(s =>
            {
                s.Window.Maximized = maximized;
                if (!maximized)
                {
                    s.Window.Width = AppWindow.Size.Width;
                    s.Window.Height = AppWindow.Size.Height;
                    s.Window.X = AppWindow.Position.X;
                    s.Window.Y = AppWindow.Position.Y;
                }
            });
        }
        catch (Exception ex) { Log.Warn("Window", "Could not save window state.", ex); }
    }

    private void RestoreWindowState()
    {
        var w = _app.Settings.Current.Window;
        var firstRun = w.X is null;
        var size = firstRun ? new SizeInt32(Scale(w.Width), Scale(w.Height)) : new SizeInt32(w.Width, w.Height);
        var min = new SizeInt32(Scale(900), Scale(560));
        size.Width = Math.Max(size.Width, min.Width);
        size.Height = Math.Max(size.Height, min.Height);

        RectInt32 rect;
        if (!firstRun)
        {
            rect = new RectInt32(w.X!.Value, w.Y!.Value, size.Width, size.Height);
            var area = DisplayArea.GetFromRect(rect, DisplayAreaFallback.Nearest).WorkArea;
            size.Width = Math.Min(size.Width, area.Width);
            size.Height = Math.Min(size.Height, area.Height);
            rect.X = Math.Clamp(rect.X, area.X, area.X + area.Width - size.Width);
            rect.Y = Math.Clamp(rect.Y, area.Y, area.Y + area.Height - size.Height);
        }
        else
        {
            var area = DisplayArea.Primary.WorkArea;
            size.Width = Math.Min(size.Width, area.Width);
            size.Height = Math.Min(size.Height, area.Height);
            rect = new RectInt32(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2, size.Width, size.Height);
        }
        rect.Width = size.Width;
        rect.Height = size.Height;
        AppWindow.MoveAndResize(rect);
        if (w.Maximized && AppWindow.Presenter is OverlappedPresenter p) p.Maximize();
    }
}
