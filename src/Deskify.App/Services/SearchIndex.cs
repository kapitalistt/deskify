using Deskify.Modules;

namespace Deskify.Services;

public sealed record SearchEntry(string Title, string PageId, string Breadcrumb, string? Anchor, string Keywords)
{
    public override string ToString() => Title;
}

public sealed class SearchIndex
{
    private readonly List<SearchEntry> _entries = [];

    public SearchIndex(ModuleRegistry modules)
    {
        foreach (var p in modules.AllPages)
        {
            var crumb = p.Section.HasSubsections ? p.Section.Title : "";
            _entries.Add(new SearchEntry(p.Title, p.Id, crumb, null,
                $"{p.Section.Title} {p.Description} {string.Join(' ', p.Features ?? [])}"));
        }

        Add("settings/appearance", "App theme", "dark light mode system");
        Add("settings/appearance", "Window material", "glass mica solid acrylic background backdrop");
        Add("settings/appearance", "Window transparency", "see-through transparent glass blur opacity");
        Add("settings/appearance", "Panel opacity", "cards sidebar transparent glass");
        Add("settings/appearance", "Accent color", "colour highlight custom windows accent");
        Add("settings/appearance", "Heading font", "titles font letters caps typography");
        Add("settings/widget-style", "Style", "preset standard transparent acrylic outline solid widget");
        Add("settings/widget-style", "Background color", "widget colour");
        Add("settings/widget-style", "Opacity", "widget background transparency");
        Add("settings/widget-style", "Blur what's behind", "frosted acrylic widget");
        Add("settings/widget-style", "Shadow", "widget");
        Add("settings/widget-style", "Border color", "widget outline");
        Add("settings/widget-style", "Corner radius", "rounded widget shape");
        Add("settings/widget-style", "Font", "widget text typeface");
        Add("settings/widget-style", "Text color", "widget colour");
        Add("settings/widget-style", "Size", "widget scale bigger smaller");
        Add("settings/widget-style", "Spacing", "widget padding");
        Add("settings/configs", "Configs", "profiles presets save switch import export share");
        Add("settings/startup", "Start with Windows", "autostart boot login startup");
        Add("settings/startup", "Start minimized", "tray hidden");
        Add("settings/startup", "Keep running when closed", "tray close background");
        Add("settings/startup", "Shortcut to open Deskify", "hotkey keyboard key combination");
        Add("settings/about", "App data folder", "files location settings");
        Add("settings/about", "Logs", "diagnostics errors");
        Add("settings/about", "GitHub", "source code repository");

        foreach (var t in Deskify.Core.Tweaks.TweakCatalog.All)
        {
            Add("tweaks/tray", t.Title, $"windhawk mod tray taskbar {t.Summary} {t.Id}");
            foreach (var st in t.Settings) Add("tweaks/tray", st.Title, $"{t.Title} tray taskbar windhawk {st.Description}");
        }
        Add("tweaks/windhawk", "Windhawk", "install download mods engine");
        Add("desktop/widgets", "Arrange widgets", "move drag position snap grid unlock");
        Add("desktop/widgets", "Weather widget", "forecast temperature city rain snow open-meteo hourly week");
        Add("desktop/widgets", "Widget designs", "design variant look style stacked banner minimal rings graph dock sticky");
        Add("nimbus/panels", "Nimbus panels", "panel bar chips segments island overlay hud status top strip");
        Add("nimbus/panels", "Panel modules", "cpu gpu ram memory disk network ping fps temperature volume clock date music battery keyboard label shortcut");
        Add("nimbus/configs", "Panel layouts", "layout config switch next template new copy rename export import file ctrl alt c");
        Add("nimbus/panels", "Move panels", "arrange drag position anchor ctrl alt e");
        Add("nimbus/colors", "Panel colors", "palette wallpaper theme accent opacity radius font");
        Add("nimbus/colors", "Panel animations", "motion spring bouncy intro hover fps");
        Add("nimbus/configs", "Import Nimbus configs", "nimbus appdata configs migrate");
        Add("nimbus/general", "Panel shortcuts", "hotkey keyboard ctrl alt n e c");
        Add("nimbus/general", "Panel data", "ping weather city update refresh warning temperature load");
        Add("nimbus/general", "Panel sensors", "librehardwaremonitor temperature nvidia gpu presentmon fps tools");
        Add("personalization/seasons", "Seasonal effects", "snow rain leaves blossom winter autumn spring summer season falling particles weather");
        Add("personalization/seasons", "Snow wind and amount", "wind gusts intensity amount size speed opacity color");
        Add("personalization/seasons", "Snow on widgets", "land settle widgets taskbar collide melt layer over windows desktop");
        Add("personalization/seasons", "Pause effects", "fullscreen game battery saver pause");
        Add("nimbus/panels", "Island", "island closed open tiles pinned hover badge caption");
        Add("nimbus/colors", "Wallpaper colors", "wallpaper engine palette tone tint");
        Add("desktop/launcher", "Quick Launcher", "run search start apps programs alt space");
        Add("desktop/launcher", "Shortcut", "hotkey launcher keyboard");
        Add("desktop/launcher", "Find files", "launcher search documents");
        Add("battery/devices", "Battery devices", "bluetooth headset mouse keyboard controller charge level");
        Add("battery/devices", "Sample devices", "battery demo test fake");
        Add("battery/widget", "Battery widget", "pill taskbar tray battery indicator");
        Add("battery/widget", "Hover delay", "battery panel open arrow expand click");
        Add("battery/widget", "Low battery", "notify alert threshold warning");
        Add("battery/widget", "Battery style", "transparent acrylic colors look");

        void Add(string pageId, string title, string keywords)
        {
            var page = modules.FindPage(pageId)!;
            _entries.Add(new SearchEntry(title, pageId, $"{page.Section.Title} › {page.Title}", title, keywords));
        }
    }

    public IReadOnlyList<SearchEntry> Search(string query, int max = 8)
    {
        var q = query.Trim();
        if (q.Length == 0) return [];
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return _entries
            .Select(e => (Entry: e, Score: Score(e, q, words)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Entry.Title)
            .Take(max).Select(x => x.Entry).ToList();
    }

    private static int Score(SearchEntry e, string q, string[] words)
    {
        var c = StringComparison.CurrentCultureIgnoreCase;
        if (e.Title.Equals(q, c)) return 100;
        if (e.Title.StartsWith(q, c)) return 80;
        if (e.Title.Contains(q, c)) return 60;
        var hay = $"{e.Title} {e.Breadcrumb} {e.Keywords}";
        if (words.All(w => hay.Contains(w, c))) return 30;
        return 0;
    }
}
