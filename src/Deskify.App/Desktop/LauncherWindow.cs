using System.Diagnostics;
using Deskify.Core.Launcher;
using Deskify.Core.Logging;
using Deskify.Shell;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;

namespace Deskify.Desktop;

public sealed partial class LauncherWindow : Window
{
    private const int WidthDip = 520, BoxHeight = 52, MaxRows = 6;
    public int IconSize { get; set; } = 20;
    private int RowHeight => Math.Max(38, IconSize + 20);
    private readonly LauncherIndex _index;
    private readonly TextBox _box = new()
    {
        PlaceholderText = "Search apps, folders and files", FontSize = 16, BorderThickness = new Thickness(0),
        VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Colors.Transparent),
    };
    private readonly ListView _list = new() { SelectionMode = ListViewSelectionMode.Single, IsItemClickEnabled = true };
    private readonly IntPtr _hwnd;

    public LauncherWindow(LauncherIndex index)
    {
        _index = index;
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Title = "Deskify Quick Launcher";
        foreach (var key in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
                                    "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused" })
            _box.Resources[key] = new SolidColorBrush(Colors.Transparent);

        var search = new Grid { Height = BoxHeight, ColumnSpacing = 10, Padding = new Thickness(18, 0, 14, 0) };
        search.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        search.ColumnDefinitions.Add(new ColumnDefinition());
        search.Children.Add(new FontIcon { Glyph = "", FontSize = 15, Opacity = 0.7 });
        Grid.SetColumn(_box, 1);
        search.Children.Add(_box);

        _list.ItemTemplate = null;
        _list.Padding = new Thickness(6, 0, 6, 6);
        var root = new Grid { RequestedTheme = ElementTheme.Dark };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.Children.Add(search);
        Grid.SetRow(_list, 1);
        root.Children.Add(_list);
        Content = root;

        SystemBackdrop = new GlassBackdrop { IsDark = true, Transparency = 0.55 };
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.SetBorderAndTitleBar(true, false);
            p.IsResizable = p.IsMaximizable = p.IsMinimizable = false;
            p.IsAlwaysOnTop = true;
        }
        AppWindow.IsShownInSwitchers = false;
        ExtendsContentIntoTitleBar = true;

        _box.TextChanged += (_, _) => UpdateResults();
        _box.KeyDown += OnKey;
        _list.ItemClick += (_, e) => Open((LaunchItem)((FrameworkElement)e.ClickedItem).Tag);
        Activated += (_, e) => { if (e.WindowActivationState == WindowActivationState.Deactivated) Hide(); };
        AppWindow.Closing += (_, e) => { e.Cancel = true; Hide(); };
    }

    public void ShowCentered()
    {
        _box.Text = "";
        UpdateResults();
        var area = DisplayArea.GetFromPoint(CursorPos(), DisplayAreaFallback.Primary).WorkArea;
        var scale = Native.GetDpiForWindow(_hwnd) / 96.0;
        var w = (int)(WidthDip * scale);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + area.Height / 4, w, (int)(BoxHeight * scale)));
        AppWindow.Show();
        Activate();
        Native.ForceForeground(_hwnd);
        _box.Focus(FocusState.Programmatic);
    }

    private static PointInt32 CursorPos() => GetCursorPos(out var p) ? new PointInt32(p.X, p.Y) : default;

    private void Hide() => AppWindow.Hide();

    private void UpdateResults()
    {
        var results = _index.Search(_box.Text, MaxRows);
        _list.Items.Clear();
        foreach (var r in results) _list.Items.Add(Row(r));
        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        var scale = Native.GetDpiForWindow(_hwnd) / 96.0;
        var h = BoxHeight + (results.Count > 0 ? results.Count * RowHeight + 10 : 0);
        AppWindow.ResizeClient(new SizeInt32(AppWindow.ClientSize.Width, (int)(h * scale)));
    }

    private FrameworkElement Row(LaunchItem item)
    {
        var glyph = item.Kind switch { LaunchKind.App => "", LaunchKind.Folder => "", _ => "" };
        var g = new Grid { ColumnSpacing = 12, Height = RowHeight - 6, Tag = item };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var icon = new Grid { Width = IconSize, Height = IconSize, VerticalAlignment = VerticalAlignment.Center };
        icon.Children.Add(new FontIcon { Glyph = glyph, FontSize = IconSize * 0.75 });
        g.Children.Add(icon);
        _ = LoadIconAsync(icon, item, IconSize);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = item.Name, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = item.Kind == LaunchKind.App ? "App" : item.Detail, FontSize = 10.5, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(g, item.Name);
        return g;
    }

    private static async Task LoadIconAsync(Grid host, LaunchItem item, int size)
    {
        var source = await ShellIcons.GetAsync(item.Path, item.Kind == LaunchKind.Folder);
        if (source is null) return;
        host.Children.Clear();
        host.Children.Add(new Image { Source = source, Width = size, Height = size, Stretch = Stretch.Uniform });
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Escape: Hide(); e.Handled = true; break;
            case VirtualKey.Down: Move(1); e.Handled = true; break;
            case VirtualKey.Up: Move(-1); e.Handled = true; break;
            case VirtualKey.Enter:
                if (_list.SelectedItem is FrameworkElement { Tag: LaunchItem item }) Open(item);
                e.Handled = true;
                break;
        }
    }

    private void Move(int delta)
    {
        if (_list.Items.Count == 0) return;
        _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + delta, 0, _list.Items.Count - 1);
        _list.ScrollIntoView(_list.SelectedItem);
    }

    private void Open(LaunchItem item)
    {
        Hide();
        try { Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn("Launcher", $"Could not open {item.Path}.", ex); }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Pt { public int X, Y; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Pt p);
}
