namespace Bohrer.Core.Finishes;

/// <summary>
/// Trecho [Start, End] de uma linha (medido a partir do início dela) coberto por um elemento, como uma parede sob uma
/// linha de separação. <see cref="Rank"/>: onde dois se sobrepõem, fica o de menor valor.
/// </summary>
public sealed record LineSpan(double Start, double End, double Rank);

/// <summary>Pedaço da linha e o índice do <see cref="LineSpan"/> que o cobre (-1: nada embaixo).</summary>
public sealed record LinePiece(double Start, double End, int Span)
{
    public double Length => End - Start;
}

/// <summary>
/// Divide uma linha de comprimento <c>length</c> conforme o que está embaixo dela. Os pedaços são contíguos e cobrem a
/// linha toda, de 0 a <c>length</c>, para o contorno do ambiente continuar fechado.
/// </summary>
public static class LineCover
{
    /// <param name="length">Comprimento da linha.</param>
    /// <param name="spans">Trechos cobertos (podem passar das pontas da linha ou se sobrepor).</param>
    /// <param name="sliver">
    /// Pedaços até este tamanho não ficam sozinhos: juntam-se ao vizinho (uma fresta entre duas paredes não vira buraco
    /// na camada, e uma ponta de parede de poucos milímetros não vira camada).
    /// </param>
    /// <param name="wholeShare">Se um trecho cobre esta fração da linha, ele fica com a linha inteira.</param>
    public static IReadOnlyList<LinePiece> Split(double length, IReadOnlyList<LineSpan> spans, double sliver, double wholeShare = 0.9)
    {
        double Clamp(double s) => Math.Min(Math.Max(s, 0), length);

        var covering = spans
            .Select((span, index) => (Start: Clamp(Math.Min(span.Start, span.End)), End: Clamp(Math.Max(span.Start, span.End)), span.Rank, Index: index))
            .Where(span => span.End > span.Start)
            .ToList();

        var whole = covering.Where(span => span.End - span.Start >= length * wholeShare).OrderBy(span => span.Rank).ToList();
        if (whole.Count > 0)
            return new[] { new LinePiece(0, length, whole[0].Index) };

        // Corta a linha onde algum trecho começa ou termina; cada pedaço fica com o trecho de menor Rank que o cobre.
        var cuts = covering.SelectMany(span => new[] { span.Start, span.End }).Append(0).Append(length).Distinct().OrderBy(s => s).ToList();
        var pieces = new List<LinePiece>();
        for (var k = 0; k + 1 < cuts.Count; k++)
        {
            var (s0, s1) = (cuts[k], cuts[k + 1]);
            var middle = (s0 + s1) / 2;
            var owner = covering.Where(span => span.Start <= middle && middle <= span.End).OrderBy(span => span.Rank).Select(span => span.Index).DefaultIfEmpty(-1).First();
            if (pieces.Count > 0 && pieces[^1].Span == owner)
                pieces[^1] = pieces[^1] with { End = s1 };
            else
                pieces.Add(new LinePiece(s0, s1, owner));
        }

        // Pedaços até sliver não ficam sozinhos, do menor para o maior: vão para o vizinho com parede (a fresta entre
        // duas paredes não vira buraco; a ponta curta de uma parede junto de um vão fica com a parede do outro lado), e
        // entre dois, para o maior. Sem vizinho com parede, a ponta de parede de milímetros vira vão. Encadear as
        // frestas pela ordem da linha deixaria um fiapo sem parede no começo engolir a linha toda.
        while (pieces.Count > 1)
        {
            var index = Enumerable.Range(0, pieces.Count)
                .Where(i => pieces[i].Length <= sliver)
                .OrderBy(i => pieces[i].Length)
                .DefaultIfEmpty(-1)
                .First();
            if (index < 0)
                break;

            var piece = pieces[index];
            var neighbors = new[] { index - 1, index + 1 }.Where(i => i >= 0 && i < pieces.Count).ToList();
            var target = neighbors
                .OrderByDescending(i => pieces[i].Span >= 0)
                .ThenByDescending(i => pieces[i].Length)
                .First();

            var merged = new LinePiece(Math.Min(piece.Start, pieces[target].Start), Math.Max(piece.End, pieces[target].End), pieces[target].Span);
            var first = Math.Min(index, target);
            pieces.RemoveRange(first, 2);
            pieces.Insert(first, merged);

            // O vizinho do outro lado pode ter o mesmo dono: vira um pedaço só.
            for (var i = Math.Max(first - 1, 0); i + 1 < pieces.Count && i <= first; i++)
            {
                if (pieces[i].Span != pieces[i + 1].Span)
                    continue;
                pieces[i] = pieces[i] with { End = pieces[i + 1].End };
                pieces.RemoveAt(i + 1);
                i--;
            }
        }

        return pieces;
    }
}
