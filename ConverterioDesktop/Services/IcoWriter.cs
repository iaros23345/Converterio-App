using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ConverterioDesktop.Services;

public static class IcoWriter
{
    private static readonly int[] Sizes = [256, 128, 64, 48, 32, 16];

    public static void ConvertToIco(string sourceImagePath, string outputIcoPath, bool keepAspect = true)
    {
        var bytes = File.ReadAllBytes(sourceImagePath);
        using var srcStream = new MemoryStream(bytes);
        var decoder = BitmapDecoder.Create(srcStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];

        var pngEntries = new List<(int Size, byte[] Data)>();

        foreach (var size in Sizes)
        {
            var rtb = RenderResized(frame, size, keepAspect);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            pngEntries.Add((size, ms.ToArray()));
        }

        using var outFs = new FileStream(outputIcoPath, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(outFs);

        // ICONDIR header
        bw.Write((ushort)0); // Reserved
        bw.Write((ushort)1); // Type 1 = ICO
        bw.Write((ushort)pngEntries.Count);

        int offset = 6 + pngEntries.Count * 16;
        foreach (var (size, data) in pngEntries)
        {
            bw.Write((byte)(size >= 256 ? 0 : size)); // Width (0 => 256)
            bw.Write((byte)(size >= 256 ? 0 : size)); // Height
            bw.Write((byte)0);                        // Color count
            bw.Write((byte)0);                        // Reserved
            bw.Write((ushort)1);                      // Planes
            bw.Write((ushort)32);                     // Bit count
            bw.Write((uint)data.Length);              // Bytes in res
            bw.Write((uint)offset);                   // Offset
            offset += data.Length;
        }

        foreach (var (_, data) in pngEntries)
            bw.Write(data);
    }

    private static RenderTargetBitmap RenderResized(BitmapSource source, int size, bool keepAspect)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            if (keepAspect)
            {
                double scale = Math.Min((double)size / source.PixelWidth, (double)size / source.PixelHeight);
                double w = source.PixelWidth * scale;
                double h = source.PixelHeight * scale;
                double x = (size - w) / 2.0;
                double y = (size - h) / 2.0;
                dc.DrawImage(source, new Rect(x, y, w, h));
            }
            else
            {
                dc.DrawImage(source, new Rect(0, 0, size, size));
            }
        }
        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }
}
