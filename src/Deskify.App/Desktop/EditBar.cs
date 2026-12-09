using Deskify.Shell;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace Deskify.Desktop;

public sealed partial class EditBar : Window
{
    private const int WidthDip = 520, HeightDip = 52;

    public EditBar(Action done, Action addMore)
    {
        Title = "Deskify edit widgets";
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.SetBorderAndTitleBar(false, false);
            p.IsResizable = p.IsMaximizable = p.IsMinimizable = false;
            p.IsAlwaysOnTop = true;
        }
        AppWindow.IsShownInSwitchers = false;
        ExtendsContentIntoTitleBar = true;
        DesktopNative.MakeBorderlessTransparent(hwnd);
        SystemBackdrop = new TransparentBackdrop();

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 0 };
        text.Children.Add(new TextBlock { Text = "EDITING WIDGETS", FontSize = 11, FontWeight = FontWeights.SemiBold, CharacterSpacing = 140, Opacity = 0.7 });
        text.Children.Add(new TextBlock { Text = "Drag to move · drag the corner to resize", FontSize = 13 });

        var add = new Button { Content = "Add widgets", Height = 34, CornerRadius = new CornerRadius(17), Padding = new Thickness(14, 0, 14, 0) };
        add.Click += (_, _) => addMore();
        var ok = new Button { Content = "Done", Height = 34, CornerRadius = new CornerRadius(17), Padding = new Thickness(20, 0, 20, 0), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        ok.Click += (_, _) => done();

        var grid = new Grid { ColumnSpacing = 8, Padding = new Thickness(20, 0, 9, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(text);
        Grid.SetColumn(add, 1);
        grid.Children.Add(add);
        Grid.SetColumn(ok, 2);
        grid.Children.Add(ok);

        Content = new Border
        {
            RequestedTheme = ElementTheme.Dark,
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xEE, 0x20, 0x21, 0x26)),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(HeightDip / 2), Child = grid,
        };

        var scale = Native.GetDpiForWindow(hwnd) / 96.0;
        var area = DisplayArea.Primary.WorkArea;
        var w = (int)(WidthDip * scale);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (int)(16 * scale), w, (int)(HeightDip * scale)));
    }
}
