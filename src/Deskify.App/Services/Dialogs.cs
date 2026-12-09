using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Deskify.Services;

public enum UnsavedChoice { Save, Discard, Cancel }

public static class Dialogs
{
    public static async Task<UnsavedChoice> AskUnsavedAsync(XamlRoot root, string config, int changes)
    {
        var d = new ContentDialog
        {
            XamlRoot = root,
            Title = $"Save changes to “{config}”?",
            Content = $"You have {changes} unsaved change{(changes == 1 ? "" : "s")}. If you don't save, they will be lost.",
            PrimaryButtonText = "Save",
            SecondaryButtonText = "Don't save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
        };
        return await d.ShowAsync() switch
        {
            ContentDialogResult.Primary => UnsavedChoice.Save,
            ContentDialogResult.Secondary => UnsavedChoice.Discard,
            _ => UnsavedChoice.Cancel,
        };
    }

    public static async Task<string?> AskNameAsync(XamlRoot root, string title, string initial, string primary = "OK")
    {
        var box = new TextBox { Text = initial, SelectionStart = 0, SelectionLength = initial.Length, MinWidth = 300 };
        var d = new ContentDialog
        {
            XamlRoot = root,
            Title = title,
            Content = box,
            PrimaryButtonText = primary,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
        };
        d.Opened += (_, _) => box.Focus(FocusState.Programmatic);
        return await d.ShowAsync() == ContentDialogResult.Primary ? box.Text.Trim() : null;
    }

    public static async Task<bool> ConfirmAsync(XamlRoot root, string title, string text, string primary)
    {
        var d = new ContentDialog
        {
            XamlRoot = root, Title = title, Content = text,
            PrimaryButtonText = primary, CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close,
            RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
        };
        return await d.ShowAsync() == ContentDialogResult.Primary;
    }

    public static async Task ShowErrorAsync(XamlRoot root, string text)
    {
        var d = new ContentDialog
        {
            XamlRoot = root, Title = "Something went wrong", Content = text, CloseButtonText = "OK",
            RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
        };
        await d.ShowAsync();
    }
}
