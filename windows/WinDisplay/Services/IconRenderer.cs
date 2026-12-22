using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinDisplay.Model;

namespace WinDisplay.Services;

/// <summary>Icona pronta per il pannello: A8 (solo alfa, colorata dal tema) o RGB565A8 (formato LVGL).</summary>
public sealed record PanelIcon(string Key, int W, int H, string Fmt, byte[] Data);

/// <summary>Genera le icone per il pannello: glifi dei font di icone di Windows, icone di file/programmi, immagini.
/// Va usato sul thread dell'interfaccia (WPF).</summary>
public static class IconRenderer
{
    public const int Size = 48;

    static FontFamily? _iconFont;
    public static FontFamily IconFont => _iconFont ??= PickIconFont();

    static FontFamily PickIconFont()
    {
        var names = Fonts.SystemFontFamilies.Select(f => f.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new FontFamily(names.Contains("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets");
    }

    public static PanelIcon? Render(IconRef icon)
    {
        try
        {
            return icon.Kind switch
            {
                IconKind.Glyph => RenderGlyph(icon),
                IconKind.File => RenderFile(icon),
                _ => null,
            };
        }
        catch (Exception ex)
        {
            Log.Write($"Icona {icon.Key}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Anteprima per l'editor (stesso disegno usato per il pannello).</summary>
    public static ImageSource? Preview(IconRef icon)
    {
        try
        {
            return icon.Kind switch
            {
                IconKind.Glyph => GlyphBitmap(icon.Glyph, Brushes.White),
                IconKind.File => FileBitmap(icon.Path),
                _ => null,
            };
        }
        catch { return null; }
    }

    public static string GlyphChar(string hex) =>
        int.TryParse(hex, NumberStyles.HexNumber, null, out var cp) ? char.ConvertFromUtf32(cp) : "?";

    static BitmapSource GlyphBitmap(string hex, Brush brush)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var ft = new FormattedText(GlyphChar(hex), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(IconFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 40, brush, 1.0);
            dc.DrawText(ft, new Point((Size - ft.Width) / 2, (Size - ft.Height) / 2));
        }
        var rtb = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    static PanelIcon RenderGlyph(IconRef icon)
    {
        var bmp = GlyphBitmap(icon.Glyph, Brushes.White);
        var px = new byte[Size * Size * 4];
        bmp.CopyPixels(px, Size * 4, 0);
        var a8 = new byte[Size * Size];
        for (int i = 0; i < a8.Length; i++) a8[i] = px[i * 4 + 3];
        return new PanelIcon(icon.Key, Size, Size, "a8", a8);
    }

    static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico", ".tif", ".tiff" };

    static BitmapSource? FileBitmap(string path)
    {
        path = Environment.ExpandEnvironmentVariables(path);
        BitmapSource? src;
        if (ImageExt.Contains(Path.GetExtension(path).ToLowerInvariant()) && File.Exists(path))
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.UriSource = new Uri(path);
            bi.DecodePixelWidth = Size;
            bi.EndInit();
            src = bi;
        }
        else
        {
            src = ShellIcon(path);
        }
        if (src == null) return null;
        return Fit(src);
    }

    /// <summary>Ridimensiona e centra in 48x48 mantenendo le proporzioni.</summary>
    static BitmapSource Fit(BitmapSource src)
    {
        double s = Math.Min((double)Size / src.PixelWidth, (double)Size / src.PixelHeight);
        double w = src.PixelWidth * s, h = src.PixelHeight * s;
        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
        using (var dc = dv.RenderOpen())
            dc.DrawImage(src, new Rect((Size - w) / 2, (Size - h) / 2, w, h));
        var rtb = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    static PanelIcon? RenderFile(IconRef icon)
    {
        var bmp = FileBitmap(icon.Path);
        if (bmp == null) return null;
        var conv = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
        var px = new byte[Size * Size * 4];
        conv.CopyPixels(px, Size * 4, 0);
        if (!icon.FullColor)
        {
            // silhouette: luminanza * alfa, colorata dal tema sul pannello
            var a8 = new byte[Size * Size];
            for (int i = 0; i < a8.Length; i++) a8[i] = px[i * 4 + 3];
            return new PanelIcon(icon.Key, Size, Size, "a8", a8);
        }
        // RGB565 little-endian, poi piano alfa
        var data = new byte[Size * Size * 3];
        int n = Size * Size;
        for (int i = 0; i < n; i++)
        {
            byte b = px[i * 4], g = px[i * 4 + 1], r = px[i * 4 + 2], a = px[i * 4 + 3];
            ushort v = (ushort)(((r >> 3) << 11) | ((g >> 2) << 5) | (b >> 3));
            data[i * 2] = (byte)(v & 0xFF);
            data[i * 2 + 1] = (byte)(v >> 8);
            data[n * 2 + i] = a;
        }
        return new PanelIcon(icon.Key, Size, Size, "rgb565a8", data);
    }

    // ---------------- icone della shell (48x48, "extra large") ----------------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO psfi, uint cb, uint flags);

    [DllImport("shell32.dll")]
    static extern int SHGetImageList(int iImageList, ref Guid riid, out IntPtr ppv);

    [DllImport("comctl32.dll")]
    static extern IntPtr ImageList_GetIcon(IntPtr himl, int i, uint flags);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr h);

    const uint SHGFI_SYSICONINDEX = 0x4000;
    const int SHIL_EXTRALARGE = 2;

    static BitmapSource? ShellIcon(string path)
    {
        var info = new SHFILEINFO();
        if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_SYSICONINDEX) == IntPtr.Zero)
            return null;
        var iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");   // IImageList
        if (SHGetImageList(SHIL_EXTRALARGE, ref iid, out var list) != 0 || list == IntPtr.Zero) return null;
        var hicon = ImageList_GetIcon(list, info.iIcon, 1 /* ILD_TRANSPARENT */);
        Marshal.Release(list);
        if (hicon == IntPtr.Zero) return null;
        try
        {
            var bs = Imaging.CreateBitmapSourceFromHIcon(hicon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bs.Freeze();
            return bs;
        }
        finally { DestroyIcon(hicon); }
    }
}
