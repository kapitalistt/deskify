using Deskify.Core.Logging;
using Deskify.Pages;
using Deskify.Pages.Settings;

namespace Deskify.Modules;

public sealed class ModuleRegistry
{
    private readonly List<IModule> _modules = [];
    public IReadOnlyList<IModule> All => _modules;

    public void Register(IModule module)
    {
        if (_modules.Any(m => m.Id == module.Id))
            throw new InvalidOperationException($"Module '{module.Id}' is already registered.");
        foreach (var p in module.Pages) p.Section = module;
        _modules.Add(module);
    }

    public IModule? Find(string? id) => _modules.FirstOrDefault(m => m.Id == id);

    public IEnumerable<ModulePage> AllPages => _modules.SelectMany(m => m.Pages);

    public ModulePage? FindPage(string? id) =>
        AllPages.FirstOrDefault(p => p.Id == id) ?? Find(id)?.Pages.FirstOrDefault();

    public void StartAll()
    {
        foreach (var m in _modules)
        {
            try { m.Start(); }
            catch (Exception ex) { Log.Error("Modules", $"Module '{m.Id}' failed to start.", ex); }
        }
    }

    public void StopAll()
    {
        foreach (var m in _modules)
        {
            try { m.Stop(); }
            catch (Exception ex) { Log.Error("Modules", $"Module '{m.Id}' failed to stop.", ex); }
        }
    }

    private static ModulePage Planned(string id, string title, string description, int stage, params string[] features) =>
        new(id, title, typeof(PlannedSectionPage), description, stage, features);

    public static ModuleRegistry CreateDefault()
    {
        var r = new ModuleRegistry();
        r.Register(new Section("home", "Home", "Overview and documentation.", "", NavPlacement.Top,
            new ModulePage("home", "Home", typeof(HomePage))));

        r.Register(new Section("tweaks", "Tweaks", "Taskbar, tray, Start menu and Explorer tweaks, powered by Windhawk.", "", NavPlacement.Top,
            new ModulePage("tweaks/tray", "Tray", typeof(Deskify.Pages.Tweaks.TrayTweaksPage),
                "Tray icon spacing, system icons, show all icons and auto-hide."),
            Planned("tweaks/taskbar", "Taskbar", "Taskbar layout and behavior tweaks.", 8, "Chosen together from the Windhawk mods catalog"),
            Planned("tweaks/start", "Start menu", "Start menu styling and layout.", 8, "Chosen together from the Windhawk mods catalog"),
            Planned("tweaks/explorer", "Explorer", "File Explorer tweaks.", 8, "Chosen together from the Windhawk mods catalog"),
            new ModulePage("tweaks/windhawk", "Windhawk", typeof(Deskify.Pages.Tweaks.WindhawkPage), "Windhawk status and install help.")));

        r.Register(new Section("desktop", "Desktop", "Desktop widgets and a quick app launcher.", "", NavPlacement.Top,
            new ModulePage("desktop/widgets", "Widgets", typeof(Deskify.Pages.Desktop.WidgetsPage),
                "Clocks, calendar, notes, countdown, focus timer, system monitor and music."),
            new ModulePage("desktop/launcher", "Quick Launcher", typeof(Deskify.Pages.Desktop.LauncherPage),
                "Search apps, folders and files with a shortcut.")));

        r.Register(new Section("personalization", "Personalization", "Seasonal desktop effects.", "", NavPlacement.Top,
            new ModulePage("personalization/seasons", "Seasonal effects", typeof(Deskify.Pages.Personalization.SeasonsPage),
                "Snow, rain, leaves and blossom on the desktop.")));

        r.Register(new Section("nimbus", "Nimbus", "Live panels: chips, bar, island and game overlay.", "", NavPlacement.Top,
            new ModulePage("nimbus/panels", "Panels", typeof(Deskify.Pages.Nimbus.NimbusPanelsPage),
                "Turn panels on, pick a layout, and set each panel and its modules."),
            new ModulePage("nimbus/colors", "Look", typeof(Deskify.Pages.Nimbus.NimbusLookPage),
                "Colors from your wallpaper or a palette, shape, font and motion."),
            new ModulePage("nimbus/configs", "Configs", typeof(Deskify.Pages.Nimbus.NimbusConfigsPage),
                "Your layouts: switch, create from templates, copy, rename, import and export; bring configs over from the Nimbus app."),
            new ModulePage("nimbus/general", "General", typeof(Deskify.Pages.Nimbus.NimbusGeneralPage),
                "Shortcuts, ping server, weather place, warning levels and what the sensors found.")));

        r.Register(new Section("battery", "Battery Hub", "Battery levels of wireless devices.", "", NavPlacement.Top,
            new ModulePage("battery/devices", "Devices", typeof(Deskify.Pages.Battery.BatteryDevicesPage),
                "Headsets, mice, keyboards, controllers: levels, names, which ones show."),
            new ModulePage("battery/widget", "Taskbar widget", typeof(Deskify.Pages.Battery.BatteryWidgetPage),
                "The battery pill by the tray: placement, how it opens, colors and low-battery alerts.")));

        r.Register(new Section("settings", "Settings", "Appearance, configs, startup and app data.", "", NavPlacement.Footer,
            new ModulePage("settings/appearance", "Appearance", typeof(AppearancePage), "Theme, glass, accent color and heading font.",
                ConfigPaths: AppearancePage.Paths),
            new ModulePage("settings/widget-style", "Widget style", typeof(WidgetStylePage), "Default look of widgets, panels and Battery Hub.",
                ConfigPaths: WidgetStylePage.Paths),
            new ModulePage("settings/configs", "Configs", typeof(ConfigsPage), "Save, switch, import and export setups."),
            new ModulePage("settings/startup", "Startup & behavior", typeof(StartupPage), "Start with Windows, tray and shortcut."),
            new ModulePage("settings/about", "About & data", typeof(AboutPage), "Version, data folder, logs and links.")));
        return r;
    }
}
