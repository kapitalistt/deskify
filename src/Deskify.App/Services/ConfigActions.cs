using Deskify.Core.Configs;
using Deskify.Core.Logging;
using Microsoft.UI.Xaml;

namespace Deskify.Services;

public static class ConfigActions
{
    private static ConfigService Configs => App.Current!.Configs;

    public static async Task<bool> ResolveUnsavedAsync(XamlRoot root)
    {
        var n = Configs.ChangeCount;
        if (n == 0) return true;
        switch (await Dialogs.AskUnsavedAsync(root, Configs.Active, n))
        {
            case UnsavedChoice.Save: Configs.Save(); return true;
            case UnsavedChoice.Discard: Configs.Discard(); return true;
            default: return false;
        }
    }

    public static async Task SwitchAsync(XamlRoot root, string name)
    {
        if (string.Equals(name, Configs.Active, StringComparison.OrdinalIgnoreCase)) return;
        if (!await ResolveUnsavedAsync(root)) return;
        await RunAsync(root, () => Configs.Switch(name));
    }

    public static async Task NewAsync(XamlRoot root, bool fromDefaults)
    {
        if (!await ResolveUnsavedAsync(root)) return;
        var name = await Dialogs.AskNameAsync(root, fromDefaults ? "New config from defaults" : "New config from the current look",
            Configs.UniqueName("New config"), "Create");
        if (name is null) return;
        await RunAsync(root, () => Configs.Create(name, fromDefaults));
    }

    public static async Task RunAsync(XamlRoot root, Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or InvalidDataException
                                       or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Log.Warn("Configs", ex.Message, ex);
            await Dialogs.ShowErrorAsync(root, ex.Message);
        }
    }
}
