using System.Runtime.InteropServices;
using System.Text;
using Deskify.Core.Logging;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Deskify.Services;

public static class WallpaperSource
{
    private const uint SPI_GETDESKWALLPAPER = 0x0073;

    public static string? CurrentPath()
    {
        var sb = new StringBuilder(520);
        if (SystemParametersInfo(SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0) && File.Exists(sb.ToString()))
            return sb.ToString();
        var transcoded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Windows\Themes\TranscodedWallpaper");
        return File.Exists(transcoded) ? transcoded : null;
    }

    public static async Task<BitmapImage?> LoadAsync(int decodeWidth = 1600)
    {
        var path = CurrentPath();
        if (path is null) return null;
        try
        {
            var bytes = await File.ReadAllBytesAsync(path);
            var image = new BitmapImage { DecodePixelWidth = decodeWidth, DecodePixelType = DecodePixelType.Logical };
            using var stream = new MemoryStream(bytes);
            await image.SetSourceAsync(stream.AsRandomAccessStream());
            return image;
        }
        catch (Exception ex)
        {
            Log.Warn("Wallpaper", $"Could not load wallpaper {path}.", ex);
            return null;
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint param, StringBuilder value, uint winIni);
}
