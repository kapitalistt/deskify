using System.Globalization;
using Deskify.Design.Surfaces;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Deskify.Pages.Settings;

internal static class StylePreviewContent
{
    public static UIElement Clock(SurfaceBrushes b, DateTime now)
    {
        var panel = new Grid();
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        stack.Children.Add(new TextBlock
        {
            Text = now.ToString("t", CultureInfo.CurrentCulture),
            FontSize = 44, FontWeight = FontWeights.SemiLight, HorizontalAlignment = HorizontalAlignment.Center,
        });
        stack.Children.Add(new TextBlock
        {
            Text = now.ToString("dddd, d MMMM", CultureInfo.CurrentCulture),
            FontSize = 13, Foreground = b.Secondary, HorizontalAlignment = HorizontalAlignment.Center,
        });
        panel.Children.Add(stack);

        var track = new Grid { Height = 4, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 8, 4) };
        track.Children.Add(new Border { Background = b.Subtle, CornerRadius = new CornerRadius(2) });
        track.Children.Add(new Border
        {
            Background = b.Highlight, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left,
            Width = Math.Max(4, (200 - 32 - 16) * now.Second / 59.0),
        });
        panel.Children.Add(track);
        return panel;
    }

    public static UIElement Calendar(SurfaceBrushes b, DateTime today)
    {
        var root = new StackPanel { Spacing = 8 };
        var header = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold };
        header.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = today.ToString("MMMM", CultureInfo.CurrentCulture) + " " });
        header.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = today.Year.ToString(), FontSize = 12, Foreground = b.Secondary });
        root.Children.Add(header);

        var grid = new Grid { RowSpacing = 2 };
        for (var c = 0; c < 7; c++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        var firstDay = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        var names = CultureInfo.CurrentCulture.DateTimeFormat.ShortestDayNames;
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var c = 0; c < 7; c++)
            Put(grid, new TextBlock { Text = names[((int)firstDay + c) % 7][..1].ToUpper(), FontSize = 10, Foreground = b.Secondary, HorizontalAlignment = HorizontalAlignment.Center }, 0, c);

        var first = new DateTime(today.Year, today.Month, 1);
        var offset = ((int)first.DayOfWeek - (int)firstDay + 7) % 7;
        var days = DateTime.DaysInMonth(today.Year, today.Month);
        for (var d = 1; d <= days; d++)
        {
            var idx = offset + d - 1;
            var row = idx / 7 + 1;
            while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
            var isToday = d == today.Day;
            var cell = new Grid { Width = 22, Height = 22 };
            if (isToday) cell.Children.Add(new Border { Background = b.Highlight, CornerRadius = new CornerRadius(11) });
            cell.Children.Add(new TextBlock
            {
                Text = d.ToString(), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Foreground = isToday ? Contrasting(b.Highlight) : b.Primary,
                FontWeight = isToday ? FontWeights.SemiBold : FontWeights.Normal,
            });
            Put(grid, cell, row, idx % 7);
        }
        root.Children.Add(grid);
        return root;
    }

    public static UIElement Note(SurfaceBrushes b) => new Grid
    {
        Children =
        {
            new TextBlock { Text = "Click to write", FontSize = 14, Foreground = b.Secondary, VerticalAlignment = VerticalAlignment.Center },
        },
    };

    private static void Put(Grid g, FrameworkElement e, int row, int col)
    {
        Grid.SetRow(e, row);
        Grid.SetColumn(e, col);
        g.Children.Add(e);
    }

    private static Brush Contrasting(SolidColorBrush bg)
    {
        var c = bg.Color;
        var lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
        return new SolidColorBrush(lum > 0.6 ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White);
    }
}
