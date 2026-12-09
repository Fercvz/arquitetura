namespace Bohrer.Core.Finishes;

/// <summary>
/// Retângulo na face de uma camada: U ao longo da parede, V na altura (mesma unidade nos dois eixos).
/// </summary>
public sealed record LayerRect(double U0, double U1, double V0, double V1)
{
    public double Width => U1 - U0;

    public double Height => V1 - V0;
}

/// <summary>
/// Um pedaço de parede da camada e os vãos recortados nele (podem encostar na base, no topo ou nas pontas, como uma
/// porta). <see cref="StartsAtBase"/> indica se o pedaço nasce na base da camada (recebe rodapé).
/// </summary>
public sealed record LayerPiece(LayerRect Rect, bool StartsAtBase, IReadOnlyList<LayerRect> Holes);

/// <summary>
/// Divide a faixa de uma camada (reboco ou pintura) em paredes, de acordo com os vãos de portas e janelas.
/// A camada segue a face inteira, numa parede só, com os vãos recortados nela. Só um vão da altura toda da camada
/// (porta mais alta que a camada, por exemplo) separa a camada em duas paredes.
/// </summary>
public static class LayerPartition
{
    /// <param name="area">Faixa da camada.</param>
    /// <param name="openings">Vãos, no mesmo sistema (U, V).</param>
    /// <param name="tolerance">Folga para comparar bordas.</param>
    /// <param name="minSize">
    /// Menor largura ou altura de parede que sobra ao lado de um vão. Frestas menores (entre a porta e o canto, acima de
    /// uma porta quase no forro) não ficam: o vão é estendido até a borda, porque o Revit não gera essa geometria.
    /// </param>
    public static IReadOnlyList<LayerPiece> Split(LayerRect area, IEnumerable<LayerRect> openings, double tolerance, double minSize = 0)
    {
        var min = Math.Max(tolerance, minSize);
        var clipped = openings
            .Select(opening => Clip(opening, area))
            .Where(opening => opening is not null && opening.Width > tolerance && opening.Height > tolerance)
            .Select(opening => Snap(opening!, area, min))
            .ToList();

        bool FullHeight(LayerRect opening) => opening.V0 <= area.V0 && opening.V1 >= area.V1;

        // Vãos da altura toda separam a camada em paredes; os outros viram recortes nelas.
        var cutting = Merge(clipped.Where(FullHeight), tolerance);
        var holes = clipped.Where(opening => !FullHeight(opening)).ToList();

        var spans = new List<(double U0, double U1)>();
        var cursor = area.U0;
        foreach (var cut in cutting)
        {
            if (cut.U0 - cursor > min)
                spans.Add((cursor, cut.U0));
            cursor = Math.Max(cursor, cut.U1);
        }

        if (area.U1 - cursor > min)
            spans.Add((cursor, area.U1));

        var pieces = new List<LayerPiece>();
        foreach (var (u0, u1) in spans)
        {
            var rect = area with { U0 = u0, U1 = u1 };
            var inside = Merge(
                    holes.Select(hole => Clip(hole, rect)).Where(hole => hole is not null && hole.Width > tolerance).Select(hole => Snap(hole!, rect, min)),
                    tolerance)
                .ToList();
            pieces.AddRange(Stack(rect, inside, min));
        }

        return pieces;
    }

    /// <summary>
    /// Um vão que ocupa a largura toda do pedaço (janela entre duas portas, por exemplo) o divide em cima e embaixo:
    /// o Revit não aceita um recorte que separa a parede em duas.
    /// </summary>
    private static IEnumerable<LayerPiece> Stack(LayerRect rect, List<LayerRect> holes, double min)
    {
        var across = holes.Where(hole => hole.U0 <= rect.U0 && hole.U1 >= rect.U1).OrderBy(hole => hole.V0).ToList();
        if (across.Count == 0)
        {
            yield return new LayerPiece(rect, true, holes);
            yield break;
        }

        var cursor = rect.V0;
        foreach (var hole in across.Append(new LayerRect(rect.U0, rect.U1, rect.V1, rect.V1)))
        {
            if (hole.V0 - cursor > min)
            {
                var band = rect with { V0 = cursor, V1 = hole.V0 };
                var inside = holes
                    .Where(other => !across.Contains(other) && other.V0 >= band.V0 && other.V1 <= band.V1)
                    .ToList();
                yield return new LayerPiece(band, cursor <= rect.V0, inside);
            }

            cursor = Math.Max(cursor, hole.V1);
        }
    }

    private static LayerRect? Clip(LayerRect opening, LayerRect area)
    {
        var u0 = Math.Max(opening.U0, area.U0);
        var u1 = Math.Min(opening.U1, area.U1);
        var v0 = Math.Max(opening.V0, area.V0);
        var v1 = Math.Min(opening.V1, area.V1);
        return u1 > u0 && v1 > v0 ? new LayerRect(u0, u1, v0, v1) : null;
    }

    /// <summary>Encosta o vão na borda quando sobraria uma fresta menor que <c>min</c> entre os dois.</summary>
    private static LayerRect Snap(LayerRect opening, LayerRect area, double min) => new(
        opening.U0 - area.U0 <= min ? area.U0 : opening.U0,
        area.U1 - opening.U1 <= min ? area.U1 : opening.U1,
        opening.V0 - area.V0 <= min ? area.V0 : opening.V0,
        area.V1 - opening.V1 <= min ? area.V1 : opening.V1);

    /// <summary>
    /// Junta vãos que se sobrepõem ou quase se tocam (ex.: porta dupla desenhada como duas): viram o retângulo que
    /// envolve os dois.
    /// </summary>
    private static List<LayerRect> Merge(IEnumerable<LayerRect> openings, double tolerance)
    {
        var merged = openings.ToList();
        bool Touch(LayerRect a, LayerRect b) =>
            a.U0 <= b.U1 + tolerance && b.U0 <= a.U1 + tolerance && a.V0 <= b.V1 + tolerance && b.V0 <= a.V1 + tolerance;

        // Repete até nenhum par se tocar: o retângulo que junta dois pode encostar num terceiro.
        for (var found = true; found;)
        {
            found = false;
            for (var i = 0; i < merged.Count && !found; i++)
            {
                for (var j = i + 1; j < merged.Count && !found; j++)
                {
                    if (!Touch(merged[i], merged[j]))
                        continue;

                    var (a, b) = (merged[i], merged[j]);
                    merged[i] = new LayerRect(Math.Min(a.U0, b.U0), Math.Max(a.U1, b.U1), Math.Min(a.V0, b.V0), Math.Max(a.V1, b.V1));
                    merged.RemoveAt(j);
                    found = true;
                }
            }
        }

        return merged.OrderBy(opening => opening.U0).ToList();
    }
}
