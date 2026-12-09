using System.Drawing.Text;
using Deskify.Core.Logging;

namespace Deskify.Services;

public static class FontCatalog
{
    public static readonly string[] Recommended =
    [
        "Segoe UI Variable Display", "Segoe UI", "Bahnschrift", "Cascadia Code", "Consolas", "Georgia", "Segoe Print",
    ];

    private static IReadOnlyList<string>? _installed;

    public static IReadOnlyList<string> Installed
    {
        get
        {
            if (_installed is not null) return _installed;
            try
            {
                using var fonts = new InstalledFontCollection();
                _installed = fonts.Families.Select(f => f.Name).Where(n => !n.StartsWith('@')).Distinct().Order().ToList();
            }
            catch (Exception ex)
            {
                Log.Warn("Fonts", "Could not list installed fonts.", ex);
                _installed = Recommended;
            }
            return _installed;
        }
    }

    public static IReadOnlyList<string> ForPicker()
    {
        var installed = Installed;
        var set = new HashSet<string>(installed, StringComparer.OrdinalIgnoreCase);
        var top = Recommended.Where(set.Contains).ToList();
        return [.. top, .. installed.Where(f => !top.Contains(f, StringComparer.OrdinalIgnoreCase))];
    }
}
