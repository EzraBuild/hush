using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hush.App.Native;

/// <summary>The tray icon's look.</summary>
internal enum TrayGlyph
{
    /// <summary>No call: a quiet outline.</summary>
    Idle,

    /// <summary>In a call and the mic is live.</summary>
    Live,

    /// <summary>In a call and the mic is muted.</summary>
    Muted,
}

/// <summary>Draws the tray icon with WPF at the exact pixel size, so it's sharp at any DPI. No image files.</summary>
internal static class IconRenderer
{
    private static readonly Geometry Capsule = Geometry.Parse("M8,1.5 C9.4,1.5 10.5,2.6 10.5,4 L10.5,7.5 C10.5,8.9 9.4,10 8,10 C6.6,10 5.5,8.9 5.5,7.5 L5.5,4 C5.5,2.6 6.6,1.5 8,1.5 Z");
    private static readonly Geometry Stand = Geometry.Parse("M3.5,7.5 C3.5,10 5.5,12 8,12 C10.5,12 12.5,10 12.5,7.5 M8,12 L8,14.5 M5.5,14.5 L10.5,14.5");
    private static readonly Geometry Slash = Geometry.Parse("M2.5,2 L13.5,14");

    public static IntPtr CreateIcon(TrayGlyph glyph, int pixels, bool lightTaskbar)
    {
        var fg = lightTaskbar ? Color.FromRgb(0x10, 0x10, 0x10) : Color.FromRgb(0xFF, 0xFF, 0xFF);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(pixels / 16.0, pixels / 16.0));
            var pen = new Pen(new SolidColorBrush(fg), 1.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            switch (glyph)
            {
                case TrayGlyph.Idle:
                    var dim = new Pen(new SolidColorBrush(Color.FromArgb(0xB0, fg.R, fg.G, fg.B)), 1.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawGeometry(null, dim, Capsule);
                    dc.DrawGeometry(null, dim, Stand);
                    break;
                case TrayGlyph.Live:
                    dc.DrawGeometry(new SolidColorBrush(fg), pen, Capsule);
                    dc.DrawGeometry(null, pen, Stand);
                    dc.DrawEllipse(new SolidColorBrush(Theme.Accent), null, new Point(12.8, 3.2), 3.0, 3.0);
                    break;
                case TrayGlyph.Muted:
                    dc.DrawGeometry(null, pen, Capsule);
                    dc.DrawGeometry(null, pen, Stand);
                    dc.DrawGeometry(null, new Pen(new SolidColorBrush(fg), 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Slash);
                    break;
            }

            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var straight = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        var stride = pixels * 4;
        var bgra = new byte[stride * pixels];
        straight.CopyPixels(bgra, stride, 0);
        return ToHIcon(bgra, pixels);
    }

    private static IntPtr ToHIcon(byte[] bgra, int size)
    {
        var header = new BitmapInfoHeader
        {
            Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            Width = size,
            Height = -size, // top-down
            Planes = 1,
            BitCount = 32,
        };
        var color = CreateDIBSection(IntPtr.Zero, ref header, 0, out var bits, IntPtr.Zero, 0);
        if (color == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        Marshal.Copy(bgra, 0, bits, bgra.Length);
        var mask = CreateBitmap(size, size, 1, 1, new byte[((size + 15) / 16) * 2 * size]);
        var info = new IconInfo { IsIcon = true, Mask = mask, Color = color };
        var icon = CreateIconIndirect(ref info);
        DeleteObject(color);
        DeleteObject(mask);
        return icon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        [MarshalAs(UnmanagedType.Bool)] public bool IsIcon;
        public int HotspotX;
        public int HotspotY;
        public IntPtr Mask;
        public IntPtr Color;
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader header, uint usage, out IntPtr bits, IntPtr section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitCount, byte[] bits);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr CreateIconIndirect(ref IconInfo info);

    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr icon);
}
