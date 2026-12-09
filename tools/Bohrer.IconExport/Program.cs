using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.IconExport;

internal static class Program
{
    private static readonly int[] IcoSizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
    private static readonly int[] PreviewSizes = { 16, 24, 32, 48, 64 };

    [STAThread]
    private static int Main(string[] args)
    {
        var output = Path.GetFullPath(args.Length > 0 ? args[0] : "assets");
        var previews = Path.Combine(output, "preview");
        Directory.CreateDirectory(previews);

        var icoImages = IcoSizes.Select(size => IconRenderer.Render(IconKeys.LogoTile, size, IconTheme.Light, 1.0)).ToList();
        IcoWriter.Write(Path.Combine(output, "bohrer.ico"), icoImages);
        SavePng(IconRenderer.Render(IconKeys.LogoTile, 512, IconTheme.Light, 1.0), Path.Combine(output, "bohrer-512.png"));
        SavePng(IconRenderer.Render(IconKeys.Logo, 512, IconTheme.Light, 1.0), Path.Combine(output, "bohrer-logo-512.png"));

        var sheet = ContactSheet();
        SavePng(sheet, Path.Combine(previews, "icones.png"));
        SavePng(Zoom(sheet, 3), Path.Combine(previews, "icones-zoom.png"));

        Console.WriteLine($"Ícones gerados em {output}");
        return 0;
    }

    /// <summary>Todos os ícones, nos tamanhos reais, sobre o fundo claro e o escuro do Revit.</summary>
    private static BitmapSource ContactSheet()
    {
        const int cell = 72;
        var themes = new[] { (IconTheme.Light, Color.FromRgb(0xF2, 0xF2, 0xF2)), (IconTheme.Dark, Color.FromRgb(0x3B, 0x44, 0x53)) };
        var keys = IconKeys.All;
        var width = cell * PreviewSizes.Length * themes.Length;
        var height = cell * keys.Count;

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            for (var t = 0; t < themes.Length; t++)
            {
                var (theme, background) = themes[t];
                var left = t * cell * PreviewSizes.Length;
                context.DrawRectangle(new SolidColorBrush(background), null, new Rect(left, 0, cell * PreviewSizes.Length, height));

                for (var row = 0; row < keys.Count; row++)
                {
                    for (var column = 0; column < PreviewSizes.Length; column++)
                    {
                        var size = PreviewSizes[column];
                        var image = IconRenderer.Render(keys[row], size, theme, 1.0);
                        var x = left + column * cell + (cell - size) / 2;
                        var y = row * cell + (cell - size) / 2;
                        context.DrawImage(image, new Rect(x, y, size, size));
                    }
                }
            }
        }

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return target;
    }

    private static BitmapSource Zoom(BitmapSource source, int factor)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
        using (var context = visual.RenderOpen())
            context.DrawImage(source, new Rect(0, 0, source.PixelWidth * factor, source.PixelHeight * factor));

        var target = new RenderTargetBitmap(source.PixelWidth * factor, source.PixelHeight * factor, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return target;
    }

    private static void SavePng(BitmapSource image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
