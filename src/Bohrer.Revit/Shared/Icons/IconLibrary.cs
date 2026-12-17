using System.Windows;
using System.Windows.Media;

namespace Bohrer.Revit.Shared.Icons;

/// <summary>
/// Ícones do Bohrer desenhados como vetores numa grade de 32×32. Como são renderizados no tamanho exato
/// em pixels (<see cref="IconRenderer"/>), ficam nítidos em qualquer escala de tela e nos temas claro e escuro.
/// Para criar um ícone novo: adicione a chave em <see cref="IconKeys"/> e um caso em <see cref="Create"/>.
/// </summary>
public static class IconLibrary
{
    // Vértices do símbolo Bohrer, normalizados de 0 a 1, medidos no desenho original.
    private static readonly Point[] LogoVertices =
    {
        new(0.0000, 0.4000), // A: frente, topo à esquerda
        new(0.7000, 0.4000), // B: frente, topo à direita
        new(0.0000, 1.0000), // C: frente, base à esquerda
        new(0.7000, 1.0000), // D: frente, base à direita
        new(0.7444, 0.0000), // E: fundo, topo à esquerda
        new(1.0000, 0.2313), // F: fundo, topo à direita
        new(1.0000, 0.8250), // G: fundo, base à direita
        new(0.7444, 0.5938), // H: fundo, base à esquerda
    };

    private const double LogoAspectRatio = 90.0 / 80.0;

    public static Drawing Create(string key, int sizePx, IconPalette palette)
    {
        var canvas = new IconCanvas(sizePx, palette);
        switch (key)
        {
            case IconKeys.LogoTile:
                DrawLogoTile(canvas);
                break;
            case IconKeys.CreateViews:
                DrawCreateViews(canvas);
                break;
            case IconKeys.IsolateStorey:
                DrawIsolateStorey(canvas);
                break;
            case IconKeys.IsolateBatch:
                DrawIsolateBatch(canvas);
                break;
            case IconKeys.RestoreView:
                DrawRestoreView(canvas);
                break;
            case IconKeys.Report:
                DrawReport(canvas);
                break;
            case IconKeys.ParameterCheck:
                DrawParameterCheck(canvas);
                break;
            case IconKeys.FinishLayers:
                DrawFinishLayers(canvas);
                break;
            case IconKeys.CeilingTrims:
                DrawCeilingTrims(canvas);
                break;
            case IconKeys.SpotElevation:
                DrawSpotElevation(canvas);
                break;
            case IconKeys.Settings:
                DrawSettings(canvas);
                break;
            case IconKeys.Help:
                DrawHelp(canvas);
                break;
            case IconKeys.HideLinks:
                DrawChain(canvas, palette.Stroke);
                DrawSlash(canvas);
                break;
            case IconKeys.ShowLinks:
                DrawChain(canvas, palette.Accent);
                break;
            default:
                DrawLogo(canvas, new Rect(1.5, 1.5, 29, 29), palette.Stroke);
                break;
        }

        return canvas.Build();
    }

    /// <summary>
    /// Símbolo do Bohrer: sólido em perspectiva desenhado em arame, com as 12 arestas.
    /// O traço é fino e proporcional ao tamanho (cerca de 2,5% da largura), como no desenho original.
    /// </summary>
    private static void DrawLogo(IconCanvas c, Rect area, Color color)
    {
        var width = area.Width;
        var height = width / LogoAspectRatio;
        if (height > area.Height)
        {
            height = area.Height;
            width = height * LogoAspectRatio;
        }

        var thickness = Math.Max(1, Math.Round(c.L(width) * 0.025));

        var left = area.X + (area.Width - width) / 2;
        var top = area.Y + (area.Height - height) / 2;
        var v = LogoVertices.Select(p => c.P(left + p.X * width, top + p.Y * height, thickness)).ToArray();
        Point a = v[0], b = v[1], cc = v[2], d = v[3], e = v[4], f = v[5], g = v[6], h = v[7];

        c.Polyline(color, true, thickness, a, b, d, cc);
        c.Polyline(color, false, thickness, a, e, f, b);
        c.Polyline(color, false, thickness, f, g, d);
        c.Polyline(color, false, thickness, e, h, g);
        c.Polyline(color, false, thickness, h, cc);
    }

    /// <summary>Símbolo sobre um quadrado branco de cantos arredondados: legível em qualquer fundo.</summary>
    private static void DrawLogoTile(IconCanvas c)
    {
        var small = c.Size <= 24;
        var border = Math.Max(1, Math.Round(c.Size / 64.0));
        var inset = small ? 0.5 : 1.0;
        var radius = c.L(small ? 4 : 6);
        var tile = new Rect(c.P(inset, inset, border), c.P(32 - inset, 32 - inset, border));
        c.Shape(new RectangleGeometry(tile, radius, radius), Colors.White, Color.FromRgb(0xC4, 0xC4, 0xC4), border);

        var padding = small ? 4.0 : 6.5;
        DrawLogo(c, new Rect(padding, padding, 32 - 2 * padding, 32 - 2 * padding), Color.FromRgb(0x2B, 0x2B, 0x2B));
    }

    /// <summary>Três lajes, duas destacadas (vários pavimentos numa vista), e um "+".</summary>
    /// <summary>Lajes empilhadas no centro do ícone, com o "+" no canto de cima.</summary>
    private static void DrawCreateViews(IconCanvas c)
    {
        // As lajes (o desenho principal) ficam centradas em x = 16; o "+" ocupa o canto livre acima da de cima.
        Point[] Slab(double y) => new[] { c.P(6, y + 6), c.P(20, y + 6), c.P(26, y), c.P(12, y) };

        c.Polygon(null, c.Palette.Muted, Slab(24));
        c.Polygon(c.Palette.AccentFill, c.Palette.Accent, Slab(16.5));
        c.Polygon(c.Palette.AccentFill, c.Palette.Accent, Slab(9.5));
        c.Polyline(c.Palette.Stroke, false, c.P(27, 1), c.P(27, 8));
        c.Polyline(c.Palette.Stroke, false, c.P(23.5, 4.5), c.P(30.5, 4.5));
    }

    /// <summary>Três lajes empilhadas, com a do meio destacada.</summary>
    private static void DrawIsolateStorey(IconCanvas c)
    {
        Point[] Slab(double y) => new[] { c.P(2.5, y + 6), c.P(20.5, y + 6), c.P(29.5, y), c.P(11.5, y) };

        c.Polygon(null, c.Palette.Muted, Slab(2.5));
        c.Polygon(null, c.Palette.Muted, Slab(23.5));
        c.Polygon(c.Palette.AccentFill, c.Palette.Accent, Slab(13));
    }

    /// <summary>Várias vistas empilhadas, com uma laje destacada na da frente.</summary>
    private static void DrawIsolateBatch(IconCanvas c)
    {
        var muted = c.Palette.Muted;
        c.Polyline(muted, false, c.P(11, 8), c.P(11, 3), c.P(30, 3), c.P(30, 19), c.P(26, 19));
        c.Polyline(muted, false, c.P(7, 12), c.P(7, 7), c.P(26, 7), c.P(26, 23), c.P(22, 23));
        c.Polygon(null, c.Palette.Stroke, c.P(2.5, 11.5), c.P(22, 11.5), c.P(22, 28.5), c.P(2.5, 28.5));
        c.Polygon(c.Palette.AccentFill, c.Palette.Accent, c.P(5.5, 24.5), c.P(14.5, 24.5), c.P(19, 17.5), c.P(10, 17.5));
    }

    /// <summary>Folha de relatório com linhas, a primeira destacada.</summary>
    private static void DrawReport(IconCanvas c)
    {
        c.Polygon(null, c.Palette.Stroke, c.P(6, 2.5), c.P(19.5, 2.5), c.P(26, 9), c.P(26, 29.5), c.P(6, 29.5));
        c.Polyline(c.Palette.Stroke, false, c.P(19.5, 2.5), c.P(19.5, 9), c.P(26, 9));
        c.Polyline(c.Palette.Accent, false, c.P(10, 14), c.P(22, 14));
        c.Polyline(c.Palette.Muted, false, c.P(10, 18.5), c.P(22, 18.5));
        c.Polyline(c.Palette.Muted, false, c.P(10, 23), c.P(22, 23));
    }

    /// <summary>Lista de campos: dois preenchidos (com visto) e um vazio, destacado.</summary>
    private static void DrawParameterCheck(IconCanvas c)
    {
        foreach (var y in new[] { 3.0, 12.0 })
        {
            c.Polygon(null, c.Palette.Stroke, c.P(3.5, y + 0.5), c.P(10.5, y + 0.5), c.P(10.5, y + 7.5), c.P(3.5, y + 7.5));
            c.Polyline(c.Palette.Stroke, false, c.Q(5.2, y + 4.2), c.Q(6.8, y + 5.8), c.Q(9, y + 2.6));
            c.Polyline(c.Palette.Muted, false, c.P(14, y + 4), c.P(29, y + 4));
        }

        c.Polygon(c.Palette.AccentFill, c.Palette.Accent, c.P(3.5, 21.5), c.P(10.5, 21.5), c.P(10.5, 28.5), c.P(3.5, 28.5));
        c.Polyline(c.Palette.Accent, false, c.P(14, 25), c.P(29, 25));
    }

    /// <summary>Corte de parede com reboco, pintura (destacada) e rodapé na base.</summary>
    private static void DrawFinishLayers(IconCanvas c)
    {
        var muted = c.Palette.Muted;
        var wallFill = Color.FromArgb(0x50, muted.R, muted.G, muted.B);

        c.Polygon(wallFill, muted, c.P(3.5, 2.5), c.P(12.5, 2.5), c.P(12.5, 28.5), c.P(3.5, 28.5));
        c.Polygon(null, c.Palette.Stroke, c.P(12.5, 2.5), c.P(17.5, 2.5), c.P(17.5, 28.5), c.P(12.5, 28.5));
        c.Polygon(c.Palette.AccentFill, c.Palette.Accent, c.P(17.5, 2.5), c.P(20.5, 2.5), c.P(20.5, 28.5), c.P(17.5, 28.5));
        c.Polygon(c.Palette.Stroke, c.Palette.Stroke, c.P(20.5, 22.5), c.P(25.5, 22.5), c.P(25.5, 28.5), c.P(20.5, 28.5));
        c.Polyline(c.Palette.Stroke, false, c.P(1.5, 28.5), c.P(30.5, 28.5));
    }

    /// <summary>Corte do encontro do forro com a parede, com a cantoneira (destacada) no canto.</summary>
    private static void DrawCeilingTrims(IconCanvas c)
    {
        var muted = c.Palette.Muted;
        var wallFill = Color.FromArgb(0x50, muted.R, muted.G, muted.B);

        c.Polygon(wallFill, muted, c.P(2.5, 2.5), c.P(9.5, 2.5), c.P(9.5, 29.5), c.P(2.5, 29.5));
        // Forro apoiado na perna de baixo da peça em L; a perna de pé encosta na parede e sobe além do forro.
        c.Polygon(null, c.Palette.Stroke, c.P(12.5, 9.5), c.P(29.5, 9.5), c.P(29.5, 15.5), c.P(12.5, 15.5));
        c.Polygon(c.Palette.AccentFill, c.Palette.Accent,
            c.P(9.5, 5.5), c.P(12.5, 5.5), c.P(12.5, 15.5), c.P(21.5, 15.5), c.P(21.5, 18.5), c.P(9.5, 18.5));
    }

    /// <summary>
    /// Cota de nível dupla: revestimento (destacado) sobre o contrapiso, chamada até a linha da cota, com o NA em cima
    /// (destacado) e o NO embaixo.
    /// </summary>
    private static void DrawSpotElevation(IconCanvas c)
    {
        var muted = c.Palette.Muted;
        var screedFill = Color.FromArgb(0x50, muted.R, muted.G, muted.B);

        c.Polygon(screedFill, muted, c.P(2.5, 26.5), c.P(15.5, 26.5), c.P(15.5, 29.5), c.P(2.5, 29.5));
        c.Polygon(c.Palette.AccentFill, c.Palette.Accent, c.P(2.5, 23.5), c.P(15.5, 23.5), c.P(15.5, 26.5), c.P(2.5, 26.5));
        c.Polygon(c.Palette.Stroke, c.Palette.Stroke, c.P(6, 19.5), c.P(11, 19.5), c.P(8.5, 23.5));
        c.Polyline(c.Palette.Stroke, false, c.P(8.5, 19.5), c.P(14.5, 13.5), c.P(30, 13.5));
        c.Polyline(c.Palette.Accent, false, c.P(17, 9), c.P(29, 9));
        c.Polyline(muted, false, c.P(17, 18), c.P(29, 18));
    }

    /// <summary>Engrenagem de 8 dentes com o miolo destacado.</summary>
    private static void DrawSettings(IconCanvas c)
    {
        const int teeth = 8;
        const double center = 16, outer = 13.5, inner = 10.2;
        var period = 2 * Math.PI / teeth;
        var top = period * 0.2;
        var bottom = period * 0.3;

        Point Polar(double angle, double radius) => c.Q(center + radius * Math.Sin(angle), center - radius * Math.Cos(angle));

        var points = new List<Point>();
        for (var i = 0; i < teeth; i++)
        {
            var angle = i * period;
            points.Add(Polar(angle - bottom, inner));
            points.Add(Polar(angle - top, outer));
            points.Add(Polar(angle + top, outer));
            points.Add(Polar(angle + bottom, inner));
        }

        c.Polygon(null, c.Palette.Stroke, points.ToArray());
        c.Shape(new EllipseGeometry(c.Q(center, center), c.L(4.5), c.L(4.5)), c.Palette.AccentFill, c.Palette.Accent);
    }

    /// <summary>Ponto de interrogação no círculo (ajuda).</summary>
    private static void DrawHelp(IconCanvas c)
    {
        c.Shape(new EllipseGeometry(c.Q(16, 16), c.L(13), c.L(13)), null, c.Palette.Stroke);

        // Gancho da interrogação: arco de cima, curva para dentro e haste curta; o ponto embaixo.
        var hook = new PathFigure { StartPoint = c.Q(12.1, 12.4), IsClosed = false, IsFilled = false };
        hook.Segments.Add(new ArcSegment(c.Q(17.8, 16), new Size(c.L(3.95), c.L(3.95)), 0, true, SweepDirection.Clockwise, true));
        hook.Segments.Add(new BezierSegment(c.Q(16.7, 16.6), c.Q(16, 17.4), c.Q(16, 18.6), true));
        hook.Segments.Add(new LineSegment(c.Q(16, 19.4), true));
        var thickness = Math.Max(c.Stroke, Math.Round(c.L(2.6) * 2) / 2);
        c.Shape(new PathGeometry(new[] { hook }), null, c.Palette.Accent, thickness);
        c.Shape(new EllipseGeometry(c.Q(16, 23.4), c.L(1.75), c.L(1.75)), c.Palette.Accent, null);
    }

    /// <summary>Seta circular (restaurar) em volta de uma laje.</summary>
    private static void DrawRestoreView(IconCanvas c)
    {
        const double cx = 16, cy = 16.5, r = 11;
        const double startDegrees = 45, endDegrees = 315;

        Point OnCircle(double degrees)
        {
            var radians = degrees * Math.PI / 180;
            return new Point(cx + r * Math.Cos(radians), cy - r * Math.Sin(radians));
        }

        var start = OnCircle(startDegrees);
        var end = OnCircle(endDegrees);
        var thickness = Math.Max(c.Stroke, Math.Round(c.Size / 16.0));

        var figure = new PathFigure { StartPoint = c.Q(start.X, start.Y), IsClosed = false, IsFilled = false };
        figure.Segments.Add(new ArcSegment(c.Q(end.X, end.Y), new Size(c.L(r), c.L(r)), 0, true, SweepDirection.Counterclockwise, true));
        c.Shape(new PathGeometry(new[] { figure }), null, c.Palette.Stroke, thickness);

        // Ponta da seta no fim do arco, apontando no sentido do giro.
        var radiansEnd = endDegrees * Math.PI / 180;
        var tangent = new Vector(-Math.Sin(radiansEnd), -Math.Cos(radiansEnd));
        var normal = new Vector(-tangent.Y, tangent.X);
        var tip = end + tangent * 4;
        var back = end - tangent * 1;
        var wingA = back + normal * 4;
        var wingB = back - normal * 4;
        c.Polygon(c.Palette.Stroke, c.Palette.Stroke, c.Q(tip.X, tip.Y), c.Q(wingA.X, wingA.Y), c.Q(wingB.X, wingB.Y));

        c.Polygon(c.Palette.AccentFill, c.Palette.Accent, c.P(9.5, 20), c.P(17.5, 20), c.P(22.5, 14), c.P(14.5, 14));
    }

    /// <summary>Dois elos de corrente (vínculo).</summary>
    private static void DrawChain(IconCanvas c, Color color)
    {
        const double length = 16, height = 8.5;
        var thickness = Math.Max(1.25, c.Size / 13.0);

        foreach (var (x, y) in new[] { (12.0, 20.0), (20.0, 12.0) })
        {
            var rect = new Rect(c.L(x - length / 2), c.L(y - height / 2), c.L(length), c.L(height));
            var link = new RectangleGeometry(rect, c.L(height / 2), c.L(height / 2))
            {
                Transform = new RotateTransform(-45, c.L(x), c.L(y)),
            };
            c.Shape(link, null, color, thickness);
        }
    }

    /// <summary>Traço diagonal vermelho de "oculto".</summary>
    private static void DrawSlash(IconCanvas c)
    {
        var thickness = Math.Max(1.5, c.Size / 11.0);
        c.Polyline(c.Palette.Danger, false, thickness, c.Q(4.5, 4.5), c.Q(27.5, 27.5));
    }
}
