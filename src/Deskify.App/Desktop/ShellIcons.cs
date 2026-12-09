using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Deskify.Core.Logging;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace Deskify.Desktop;

internal static class ShellIcons
{
    private const int MaxCached = 600;
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static async Task<ImageSource?> GetAsync(string path, bool folder, uint size = 32)
    {
        if (Cache.TryGetValue(path, out var cached)) return cached;
        ImageSource? result = null;
        var ext = Path.GetExtension(path);
        if (!folder && (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase)))
        {
            result = FromShellIcon(path);
            Remember(path, result);
            return result;
        }
        try
        {
            IStorageItemProperties item = folder
                ? await StorageFolder.GetFolderFromPathAsync(path)
                : await StorageFile.GetFileFromPathAsync(path);
            using var thumb = await item.GetThumbnailAsync(ThumbnailMode.SingleItem, size, ThumbnailOptions.UseCurrentScale);
            if (thumb is not null && thumb.Size > 0)
            {
                var bmp = new BitmapImage();
                await bmp.SetSourceAsync(thumb);
                result = bmp;
            }
        }
        catch (Exception ex) { Log.Debug("Launcher", $"No thumbnail for {path}: {ex.Message}"); }
        result ??= FromShellIcon(path);
        Remember(path, result);
        return result;
    }

    private static void Remember(string path, ImageSource? icon)
    {
        if (Cache.Count >= MaxCached) Cache.Clear();
        Cache[path] = icon;
    }

    private static ImageSource? FromShellIcon(string path)
    {
        var info = new SHFILEINFO();
        var list = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_SYSICONINDEX | SHGFI_LARGEICON);
        if (list == IntPtr.Zero) return null;
        info.hIcon = ImageList_GetIcon(list, info.iIcon, ILD_TRANSPARENT);
        if (info.hIcon == IntPtr.Zero) return null;
        try
        {
            if (!GetIconInfo(info.hIcon, out var ii)) return null;
            try
            {
                if (ii.hbmColor == IntPtr.Zero) return null;
                var bm = new BITMAP();
                GetObject(ii.hbmColor, Marshal.SizeOf<BITMAP>(), ref bm);
                int w = bm.bmWidth, h = bm.bmHeight;
                if (w <= 0 || h <= 0 || w > 256 || h > 256) return null;
                var bi = new BITMAPINFOHEADER { biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
                var pixels = new byte[w * h * 4];
                var dc = GetDC(IntPtr.Zero);
                try { if (GetDIBits(dc, ii.hbmColor, 0, (uint)h, pixels, ref bi, 0) == 0) return null; }
                finally { ReleaseDC(IntPtr.Zero, dc); }

                bool hasAlpha = false;
                for (int i = 3; i < pixels.Length; i += 4) if (pixels[i] != 0) { hasAlpha = true; break; }
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    if (!hasAlpha) { pixels[i + 3] = 255; continue; }
                    int a = pixels[i + 3];
                    pixels[i] = (byte)(pixels[i] * a / 255);
                    pixels[i + 1] = (byte)(pixels[i + 1] * a / 255);
                    pixels[i + 2] = (byte)(pixels[i + 2] * a / 255);
                }
                var wb = new WriteableBitmap(w, h);
                using (var stream = wb.PixelBuffer.AsStream()) stream.Write(pixels, 0, pixels.Length);
                wb.Invalidate();
                return wb;
            }
            finally
            {
                if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
                if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
            }
        }
        catch (Exception ex) { Log.Debug("Launcher", $"No shell icon for {path}: {ex.Message}"); return null; }
        finally { DestroyIcon(info.hIcon); }
    }

    private const uint SHGFI_SYSICONINDEX = 0x4000, SHGFI_LARGEICON = 0x0, ILD_TRANSPARENT = 0x1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon; public int iIcon; public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO info, uint size, uint flags);
    [DllImport("comctl32.dll")] private static extern IntPtr ImageList_GetIcon(IntPtr list, int index, uint flags);
    [DllImport("user32.dll")] private static extern bool GetIconInfo(IntPtr icon, out ICONINFO info);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int GetObject(IntPtr obj, int size, ref BITMAP bm);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
}
