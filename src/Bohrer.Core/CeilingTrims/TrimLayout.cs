using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Bohrer.Core.CeilingTrims;

/// <summary>
/// Tolerâncias (na mesma unidade do desenho). Com <see cref="IncludeFreeEdges"/>, a borda que não encosta em nada
/// também recebe peça (desnível sem sanca modelada, borda livre); só fica sem peça onde o forro encosta em outro forro
/// na mesma altura. <see cref="MaxMiterDegrees"/>: maior ângulo de corte das pontas (cantos mais fechados ficam com
/// esse ângulo).
/// </summary>
public sealed record TrimOptions(
    double DistanceTolerance,
    double GapFill,
    double MinLength,
    double AngleToleranceDegrees = 10,
    bool IncludeFreeEdges = false,
    double MaxMiterDegrees = 60);

/// <summary>
/// Uma peça reta, da linha <see cref="Start"/> à <see cref="End"/>, com o forro à esquerda. <see cref="Loop"/> é o
/// contorno de origem (0 = o primeiro; os furos vêm depois).
/// <see cref="StartMiter"/>/<see cref="EndMiter"/>: corte das pontas em meia-esquadria, em radianos, medido a partir do
/// corte reto (0 = ponta reta). Positivo quando o contorno vira para a esquerda (canto do forro, como num cômodo
/// retangular); negativo quando vira para a direita (quina de parede ou pilar entrando no forro). O plano do corte passa
/// pela ponta da linha: no início fica em x = u·tan(StartMiter) e no fim em x = L − u·tan(EndMiter), com u medido da
/// linha para dentro do forro.
/// </summary>
public sealed record TrimPiece(Vec2 Start, Vec2 End, int Loop, double StartMiter = 0, double EndMiter = 0)
{
    public double Length => Start.DistanceTo(End);
}

/// <summary>Trecho [Start, End] de uma aresta, medido a partir do início dela.</summary>
public readonly record struct Span(double Start, double End)
{
    public double Length => End - Start;
}

/// <summary>
/// Onde entram as peças: os trechos da borda do forro encostados num fechamento (parede, pilar ou sanca). Nos cantos em
/// que as duas arestas têm peça, as duas vão até o canto e se encontram em meia-esquadria (corte na bissetriz).
/// </summary>
public static class TrimLayout
{
    /// <summary>
    /// Peças de todos os contornos do forro. Cada contorno tem o forro à esquerda (o externo no sentido anti-horário,
    /// os furos no horário), sem repetir o primeiro ponto no fim.
    /// </summary>
    public static List<TrimPiece> Layout(
        IReadOnlyList<IReadOnlyList<Vec2>> loops, IReadOnlyList<Segment2> closures, TrimOptions options, IReadOnlyList<Segment2>? neighbours = null)
    {
        var pieces = new List<TrimPiece>();
        for (var loopIndex = 0; loopIndex < loops.Count; loopIndex++)
        {
            var loop = Simplify(loops[loopIndex], options.MinLength / 10, 0.5);
            if (loop.Count < 3)
                continue;
            pieces.AddRange(LayoutLoop(loop, closures, neighbours ?? Array.Empty<Segment2>(), options, loopIndex));
        }

        return pieces;
    }

    private static IEnumerable<TrimPiece> LayoutLoop(
        IReadOnlyList<Vec2> loop, IReadOnlyList<Segment2> closures, IReadOnlyList<Segment2> neighbours, TrimOptions options, int loopIndex)
    {
        var n = loop.Count;
        var spans = new List<Span>[n];
        for (var i = 0; i < n; i++)
        {
            spans[i] = Coverage(loop[i], loop[(i + 1) % n], closures, options);
            if (options.IncludeFreeEdges)
            {
                var length = loop[i].DistanceTo(loop[(i + 1) % n]);
                var free = Subtract(length, Coverage(loop[i], loop[(i + 1) % n], neighbours, options));
                spans[i] = Union(spans[i].Concat(free), options.GapFill, options.MinLength);
            }
        }

        // Um trecho coberto = uma peça, com as pontas retas.
        var startMiters = new double[n][];
        var endMiters = new double[n][];
        for (var i = 0; i < n; i++)
        {
            startMiters[i] = new double[spans[i].Count];
            endMiters[i] = new double[spans[i].Count];
        }

        // Canto com peça dos dois lados: as duas chegam ao canto e o corte das duas fica na bissetriz.
        const double atVertex = 1e-6;
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            if (spans[i].Count == 0 || spans[j].Count == 0)
                continue;
            var lengthI = loop[i].DistanceTo(loop[j]);
            if (lengthI - spans[i][^1].End > atVertex || spans[j][0].Start > atVertex)
                continue;

            var a = (loop[j] - loop[i]).Normalized;
            var b = (loop[(j + 1) % n] - loop[j]).Normalized;
            var miter = Miter(Math.Atan2(a.Cross(b), a.Dot(b)), options.MaxMiterDegrees);
            endMiters[i][^1] = miter;
            startMiters[j][0] = miter;
        }

        for (var i = 0; i < n; i++)
        {
            var origin = loop[i];
            var direction = (loop[(i + 1) % n] - origin).Normalized;
            for (var k = 0; k < spans[i].Count; k++)
            {
                if (spans[i][k].Length < options.MinLength)
                    continue;
                yield return new TrimPiece(origin + direction * spans[i][k].Start, origin + direction * spans[i][k].End, loopIndex,
                    startMiters[i][k], endMiters[i][k]);
            }
        }
    }

    /// <summary>
    /// Corte de meia-esquadria de um canto que vira <paramref name="turn"/> radianos (positivo para a esquerda): metade da
    /// virada, limitado a <paramref name="maxDegrees"/>.
    /// </summary>
    public static double Miter(double turn, double maxDegrees)
    {
        var max = maxDegrees * Math.PI / 180;
        return Math.Clamp(turn / 2, -max, max);
    }

    /// <summary>
    /// Trechos da aresta <paramref name="a"/>→<paramref name="b"/> encostados num fechamento: segmentos paralelos (até
    /// o ângulo de tolerância) e a até <see cref="TrimOptions.DistanceTolerance"/> da aresta. Frestas até
    /// <see cref="TrimOptions.GapFill"/> são fechadas (também nas pontas) e trechos menores que
    /// <see cref="TrimOptions.MinLength"/> ficam de fora.
    /// </summary>
    public static List<Span> Coverage(Vec2 a, Vec2 b, IEnumerable<Segment2> closures, TrimOptions options)
    {
        var length = a.DistanceTo(b);
        var result = new List<Span>();
        if (length <= 0)
            return result;
        var direction = (b - a) * (1 / length);
        var normal = direction.Left;
        var sinTolerance = Math.Sin(options.AngleToleranceDegrees * Math.PI / 180);

        var raw = new List<Span>();
        foreach (var segment in closures)
        {
            var segmentLength = segment.Length;
            if (segmentLength < 1e-9)
                continue;
            var segmentDirection = (segment.B - segment.A) * (1 / segmentLength);
            if (Math.Abs(direction.Cross(segmentDirection)) > sinTolerance)
                continue;
            if (Math.Abs((segment.A - a).Dot(normal)) > options.DistanceTolerance || Math.Abs((segment.B - a).Dot(normal)) > options.DistanceTolerance)
                continue;
            var s0 = (segment.A - a).Dot(direction);
            var s1 = (segment.B - a).Dot(direction);
            var start = Math.Max(0, Math.Min(s0, s1));
            var end = Math.Min(length, Math.Max(s0, s1));
            if (end > start)
                raw.Add(new Span(start, end));
        }

        foreach (var span in raw.OrderBy(s => s.Start))
        {
            if (result.Count > 0 && span.Start - result[^1].End <= options.GapFill)
                result[^1] = new Span(result[^1].Start, Math.Max(result[^1].End, span.End));
            else
                result.Add(span);
        }

        for (var i = 0; i < result.Count; i++)
        {
            var span = result[i];
            if (span.Start <= options.GapFill)
                span = span with { Start = 0 };
            if (length - span.End <= options.GapFill)
                span = span with { End = length };
            result[i] = span;
        }

        result.RemoveAll(s => s.Length < options.MinLength);
        return result;
    }

    /// <summary>O que sobra de [0, length] tirando os trechos dados.</summary>
    public static List<Span> Subtract(double length, IEnumerable<Span> taken)
    {
        var result = new List<Span>();
        var cursor = 0.0;
        foreach (var span in taken.OrderBy(s => s.Start))
        {
            if (span.Start > cursor)
                result.Add(new Span(cursor, span.Start));
            cursor = Math.Max(cursor, span.End);
        }

        if (cursor < length)
            result.Add(new Span(cursor, length));
        return result;
    }

    private static List<Span> Union(IEnumerable<Span> spans, double gapFill, double minLength)
    {
        var result = new List<Span>();
        foreach (var span in spans.OrderBy(s => s.Start))
        {
            if (result.Count > 0 && span.Start - result[^1].End <= gapFill)
                result[^1] = new Span(result[^1].Start, Math.Max(result[^1].End, span.End));
            else
                result.Add(span);
        }

        result.RemoveAll(s => s.Length < minLength);
        return result;
    }

    /// <summary>Tira pontos repetidos e pontos no meio de uma reta (arestas que o Revit divide).</summary>
    public static List<Vec2> Simplify(IReadOnlyList<Vec2> loop, double minEdge, double collinearDegrees)
    {
        var points = new List<Vec2>();
        foreach (var p in loop)
        {
            if (points.Count == 0 || points[^1].DistanceTo(p) > minEdge)
                points.Add(p);
        }

        if (points.Count > 1 && points[0].DistanceTo(points[^1]) <= minEdge)
            points.RemoveAt(points.Count - 1);

        var sinTolerance = Math.Sin(collinearDegrees * Math.PI / 180);
        var changed = true;
        while (changed && points.Count > 3)
        {
            changed = false;
            for (var i = 0; i < points.Count && points.Count > 3; i++)
            {
                var prev = points[(i - 1 + points.Count) % points.Count];
                var next = points[(i + 1) % points.Count];
                var d1 = (points[i] - prev).Normalized;
                var d2 = (next - points[i]).Normalized;
                if (Math.Abs(d1.Cross(d2)) <= sinTolerance && d1.Dot(d2) > 0)
                {
                    points.RemoveAt(i);
                    changed = true;
                    i--;
                }
            }
        }

        return points;
    }

    /// <summary>Marca do contorno e da altura do forro: muda quando o forro muda (para avisar peças desatualizadas).</summary>
    public static string Fingerprint(IEnumerable<IReadOnlyList<Vec2>> loops, double z, double precision)
    {
        var text = new StringBuilder();
        text.Append(Math.Round(z / precision).ToString(CultureInfo.InvariantCulture));
        foreach (var loop in loops)
        {
            text.Append('|');
            foreach (var p in loop)
                text.Append(Math.Round(p.X / precision).ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(Math.Round(p.Y / precision).ToString(CultureInfo.InvariantCulture)).Append(';');
        }

        return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }
}
