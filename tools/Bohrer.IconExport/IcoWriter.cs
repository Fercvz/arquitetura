using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bohrer.IconExport;

/// <summary>
/// Grava um arquivo .ico com várias resoluções. Tamanhos menores que 256 vão como bitmap 32 bits
/// (compatível com qualquer ferramenta); o de 256 vai como PNG, como o Windows espera.
/// </summary>
internal static class IcoWriter
{
    public static void Write(string path, IReadOnlyList<BitmapSource> images)
    {
        var payloads = images.Select(image => image.PixelWidth >= 256 ? EncodePng(image) : EncodeDib(image)).ToList();

        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);

        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)images.Count);

        var offset = 6 + 16 * images.Count;
        for (var i = 0; i < images.Count; i++)
        {
            var size = images[i].PixelWidth;
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(payloads[i].Length);
            writer.Write(offset);
            offset += payloads[i].Length;
        }

        foreach (var payload in payloads)
            writer.Write(payload);
    }

    private static byte[] EncodePng(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static byte[] EncodeDib(BitmapSource image)
    {
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int width = bgra.PixelWidth, height = bgra.PixelHeight, stride = width * 4;
        var pixels = new byte[stride * height];
        bgra.CopyPixels(pixels, stride, 0);
        var maskStride = (width + 31) / 32 * 4;

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(40);
        writer.Write(width);
        writer.Write(height * 2);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0);
        writer.Write(stride * height + maskStride * height);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);

        for (var y = height - 1; y >= 0; y--)
            writer.Write(pixels, y * stride, stride);

        writer.Write(new byte[maskStride * height]);
        writer.Flush();
        return stream.ToArray();
    }
}
