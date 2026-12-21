using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hush.App.Native;

/// <summary>
/// The app icon (exe, Start menu, installer), drawn with the same mic as the tray icon: a white mic on a
/// near-black square, with the accent dot. Written as a multi-size ICO with PNG entries (Hush.exe --render-icon path).
/// </summary>
internal static class AppIcon
{
    private static readonly Geometry Capsule = Geometry.Parse("M8,1.5 C9.4,1.5 10.5,2.6 10.5,4 L10.5,7.5 C10.5,8.9 9.4,10 8,10 C6.6,10 5.5,8.9 5.5,7.5 L5.5,4 C5.5,2.6 6.6,1.5 8,1.5 Z");
    private static readonly Geometry Stand = Geometry.Parse("M3.5,7.5 C3.5,10 5.5,12 8,12 C10.5,12 12.5,10 12.5,7.5 M8,12 L8,14.5 M5.5,14.5 L10.5,14.5");

    public static void WriteIco(string path)
    {
        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 256];
        var pngs = sizes.Select(Png).ToList();
        using var file = File.Create(path);
        using var w = new BinaryWriter(file);
        w.Write((short)0); // reserved
        w.Write((short)1); // icon
        w.Write((short)sizes.Length);
        var offset = 6 + (16 * sizes.Length);
        for (var i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); // palette
            w.Write((byte)0); // reserved
            w.Write((short)1); // planes
            w.Write((short)32); // bits per pixel
            w.Write(pngs[i].Length);
            w.Write(offset);
            offset += pngs[i].Length;
        }

        foreach (var png in pngs)
        {
            w.Write(png);
        }
    }

    private static byte[] Png(int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Theme.Ink), null, new Rect(0, 0, size, size));
            dc.PushTransform(new TranslateTransform(size * 0.18, size * 0.18));
            dc.PushTransform(new ScaleTransform(size * 0.64 / 16.0, size * 0.64 / 16.0));
            var pen = new Pen(Brushes.White, 1.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(Brushes.White, pen, Capsule);
            dc.DrawGeometry(null, pen, Stand);
            dc.Pop();
            dc.Pop();
            var dot = Math.Max(2.0, size * 0.11);
            dc.DrawRectangle(new SolidColorBrush(Theme.Accent), null, new Rect(size - (dot * 2.2), dot * 1.2, dot, dot));
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
