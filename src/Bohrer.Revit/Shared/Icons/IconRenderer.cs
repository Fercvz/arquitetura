using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bohrer.Revit.Shared.Icons;

/// <summary>Converte os ícones vetoriais em imagens no tamanho exato da tela.</summary>
public static class IconRenderer
{
    /// <summary>Renderiza na escala de tela atual do Windows (100%, 125%, 150%...).</summary>
    public static BitmapSource Render(string key, int logicalSize, IconTheme theme) =>
        Render(key, logicalSize, theme, SystemDpi.Scale);

    /// <param name="logicalSize">Tamanho em que o ícone aparece (ex.: 32 para botões grandes do Revit).</param>
    /// <param name="dpiScale">Escala da tela: 1.0 = 100%, 1.5 = 150%.</param>
    public static BitmapSource Render(string key, int logicalSize, IconTheme theme, double dpiScale)
    {
        if (dpiScale <= 0)
            dpiScale = 1;

        var pixels = Math.Max(1, (int)Math.Round(logicalSize * dpiScale));
        var drawing = IconLibrary.Create(key, pixels, IconPalette.For(theme));

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            context.DrawDrawing(drawing);

        var target = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);

        // Copia os pixels para uma imagem com o DPI correto: o WPF a exibe no tamanho lógico, sem esticar.
        var stride = pixels * 4;
        var buffer = new byte[stride * pixels];
        target.CopyPixels(buffer, stride, 0);
        var dpi = 96.0 * pixels / logicalSize;
        var bitmap = BitmapSource.Create(pixels, pixels, dpi, dpi, PixelFormats.Pbgra32, null, buffer, stride);
        bitmap.Freeze();
        return bitmap;
    }
}

/// <summary>Escala de tela do sistema.</summary>
internal static class SystemDpi
{
    private static readonly Lazy<double> Cached = new(Read);

    public static double Scale => Cached.Value;

    private static double Read()
    {
        try
        {
            var dpi = GetDpiForSystem();
            return dpi > 0 ? dpi / 96.0 : 1.0;
        }
        catch
        {
            return 1.0;
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();
}
