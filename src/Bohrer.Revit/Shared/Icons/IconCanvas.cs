using System.Windows;
using System.Windows.Media;

namespace Bohrer.Revit.Shared.Icons;

/// <summary>
/// Superfície de desenho de um ícone. As coordenadas são dadas numa grade de 32×32 unidades e convertidas
/// para pixels do tamanho final. <see cref="P"/> alinha os pontos aos pixels, para linhas finas nítidas.
/// </summary>
internal sealed class IconCanvas
{
    private const double GridSize = 32;
    private readonly DrawingGroup _group = new();

    public IconCanvas(int size, IconPalette palette)
    {
        Size = size;
        Palette = palette;
        Scale = size / GridSize;
        Stroke = Math.Max(1, Math.Round(size / 24.0));
    }

    /// <summary>Tamanho final em pixels.</summary>
    public int Size { get; }

    /// <summary>Pixels por unidade da grade.</summary>
    public double Scale { get; }

    /// <summary>Espessura padrão do traço, em pixels inteiros.</summary>
    public double Stroke { get; }

    public IconPalette Palette { get; }

    /// <summary>Converte um comprimento da grade para pixels.</summary>
    public double L(double units) => units * Scale;

    /// <summary>Converte um ponto da grade para pixels, sem alinhamento (para curvas e diagonais livres).</summary>
    public Point Q(double x, double y) => new(x * Scale, y * Scale);

    /// <summary>Converte um ponto da grade para pixels, alinhado à grade de pixels para a espessura dada.</summary>
    public Point P(double x, double y, double? thickness = null)
    {
        var odd = Math.Round(thickness ?? Stroke) % 2 == 1;
        return new Point(Snap(x * Scale, odd), Snap(y * Scale, odd));
    }

    public void Polyline(Color color, bool closed, params Point[] points) =>
        Polyline(color, closed, Stroke, points);

    public void Polyline(Color color, bool closed, double thickness, params Point[] points) =>
        AddFigure(points, closed, filled: false, fill: null, stroke: color, thickness);

    public void Polygon(Color? fill, Color? stroke, params Point[] points) =>
        AddFigure(points, closed: true, filled: fill.HasValue, fill, stroke, Stroke);

    public void Shape(Geometry geometry, Color? fill, Color? stroke, double? thickness = null)
    {
        geometry.Freeze();
        var brush = fill is { } fillColor ? CreateBrush(fillColor) : null;
        var pen = stroke is { } strokeColor ? CreatePen(strokeColor, thickness ?? Stroke) : null;
        _group.Children.Add(new GeometryDrawing(brush, pen, geometry));
    }

    public Drawing Build()
    {
        _group.ClipGeometry = new RectangleGeometry(new Rect(0, 0, Size, Size));
        _group.Freeze();
        return _group;
    }

    private void AddFigure(IReadOnlyList<Point> points, bool closed, bool filled, Color? fill, Color? stroke, double thickness)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], filled, closed);
            context.PolyLineTo(points.Skip(1).ToList(), isStroked: true, isSmoothJoin: true);
        }

        Shape(geometry, fill, stroke, thickness);
    }

    private static double Snap(double value, bool odd) =>
        odd ? Math.Round(value - 0.5) + 0.5 : Math.Round(value);

    private static SolidColorBrush CreateBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen CreatePen(Color color, double thickness)
    {
        var pen = new Pen(CreateBrush(color), thickness)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        pen.Freeze();
        return pen;
    }
}
