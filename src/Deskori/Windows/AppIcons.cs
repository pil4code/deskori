using System.Collections.Concurrent;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Deskori.Windows;

/// <summary>Start menu icons as small PNG data addresses. Works for desktop and Store apps.</summary>
internal static class AppIcons
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageFactory { [PreserveSig] int GetImage(Size size, int flags, out nint bitmap); }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public int Size, Width, Height;
        public short Planes, Bits;
        public int Compression, ImageSize, XPixels, YPixels, Used, Important;
        public int Mask; // room for the one color entry GetDIBits may write
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, nint context, in Guid type, [MarshalAs(UnmanagedType.Interface)] out IImageFactory? item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[]? bits, ref Header info, uint usage);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);

    private const int Side = 48;
    private static readonly ConcurrentDictionary<string, string?> Cache = new();

    private static string? Load(string id) => Draw(@"shell:AppsFolder\" + id);
    /// <param name="source">A program file, or an entry in the Start menu folder.</param>
    internal static string? Draw(string source)
    {
        if (SHCreateItemFromParsingName(source, 0, typeof(IImageFactory).GUID, out var item) != 0 || item == null) return null;
        nint handle = 0, dc = 0;
        try
        {
            if (item.GetImage(new(Side, Side), 4, out handle) != 0 || handle == 0) return null; // 4: icon only
            dc = GetDC(0);
            var info = new Header { Size = 40 };
            if (GetDIBits(dc, handle, 0, 0, null, ref info, 0) == 0 || info.Width is < 1 or > 512 || Math.Abs(info.Height) is < 1 or > 512) return null;
            int width = info.Width, height = Math.Abs(info.Height);
            info = new Header { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
            var pixels = new byte[width * height * 4];
            if (GetDIBits(dc, handle, 0, (uint)height, pixels, ref info, 0) == 0) return null;
            using var picture = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            var area = picture.LockBits(new(0, 0, width, height), ImageLockMode.WriteOnly, picture.PixelFormat);
            Marshal.Copy(pixels, 0, area.Scan0, pixels.Length);
            picture.UnlockBits(area);
            using var output = new MemoryStream();
            picture.Save(output, ImageFormat.Png);
            return "data:image/png;base64," + Convert.ToBase64String(output.ToArray());
        }
        catch (Exception e) when (e is COMException or ExternalException or ArgumentException) { return null; }
        finally
        {
            if (dc != 0) ReleaseDC(0, dc);
            if (handle != 0) DeleteObject(handle);
            Marshal.ReleaseComObject(item);
        }
    }

    public static Task<Dictionary<string, string?>> Read(string[] ids) => StartMenu.OnShellThread(() =>
        ids.Distinct().ToDictionary(id => id, id => Cache.GetOrAdd(id, Load)));
}
