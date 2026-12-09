using System.Globalization;

namespace Bohrer.Core.Documentation;

/// <summary>Um piso cortado pela vertical do ponto clicado: base e topo naquele ponto (em pés).</summary>
public sealed record FloorSlice(long Id, string TypeName, double Bottom, double Top);

/// <summary>Palavras que identificam o contrapiso e o revestimento pelo nome do tipo.</summary>
public sealed record FloorStackRules(IReadOnlyList<string> ScreedKeywords, IReadOnlyList<string> FinishKeywords, double MaxGap)
{
    private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;

    /// <summary>Contrapiso: o tipo tem uma das palavras (sem diferença de maiúsculas ou acentos).</summary>
    public bool IsScreed(string typeName) => Contains(typeName, ScreedKeywords);

    /// <summary>Revestimento: o tipo tem uma das palavras e não é contrapiso (CONTRAPISO também contém PISO).</summary>
    public bool IsFinish(string typeName) => !IsScreed(typeName) && Contains(typeName, FinishKeywords);

    private static bool Contains(string text, IReadOnlyList<string> keywords) =>
        keywords.Any(keyword => !string.IsNullOrWhiteSpace(keyword) &&
            Compare.IndexOf(text, keyword.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
}

public enum FloorStackProblem
{
    None,

    /// <summary>Só um piso no ponto (ou nenhum), no pacote do piso clicado.</summary>
    SingleFloor,

    /// <summary>Há pisos empilhados, mas nenhum tipo com as palavras do contrapiso.</summary>
    NoScreed,

    /// <summary>Há contrapiso, mas nenhum revestimento em cima dele.</summary>
    NoFinish,
}

/// <summary>
/// Resultado: o revestimento (NA = topo dele) e o contrapiso (NO = base dele), ou o motivo de não haver o par.
/// <see cref="Stack"/> é o pacote de pisos encostados ao piso clicado, de baixo para cima.
/// </summary>
public sealed record FloorStackResult(FloorSlice? Finish, FloorSlice? Screed, FloorStackProblem Problem, IReadOnlyList<FloorSlice> Stack)
{
    public bool Found => Problem == FloorStackProblem.None;
}

/// <summary>Acha o par revestimento + contrapiso empilhados no ponto da cota.</summary>
public static class FloorStack
{
    /// <summary>
    /// Separa o pacote de pisos encostados ao piso clicado (folga até <see cref="FloorStackRules.MaxGap"/>: o pavimento
    /// de baixo fica de fora) e, nele, pega o revestimento mais alto que esteja sobre um contrapiso, e o contrapiso
    /// mais baixo embaixo dele. A laje e outros pisos sem as palavras são ignorados.
    /// </summary>
    /// <param name="slices">Pisos na vertical do ponto, em qualquer ordem.</param>
    /// <param name="pickedId">Piso clicado.</param>
    public static FloorStackResult Find(IReadOnlyList<FloorSlice> slices, long pickedId, FloorStackRules rules)
    {
        var stack = Cluster(slices, pickedId, rules.MaxGap);
        if (stack.Count < 2)
            return new FloorStackResult(null, null, FloorStackProblem.SingleFloor, stack);

        var screeds = stack.Where(slice => rules.IsScreed(slice.TypeName)).ToList();
        if (screeds.Count == 0)
            return new FloorStackResult(null, null, FloorStackProblem.NoScreed, stack);

        // Do mais alto para baixo: o primeiro revestimento que tenha contrapiso embaixo.
        foreach (var finish in stack.Where(slice => rules.IsFinish(slice.TypeName)).OrderByDescending(slice => slice.Top))
        {
            var below = screeds.Where(screed => screed.Top <= finish.Bottom + rules.MaxGap && screed.Top < finish.Top).ToList();
            if (below.Count > 0)
                return new FloorStackResult(finish, below.MinBy(screed => screed.Bottom), FloorStackProblem.None, stack);
        }

        return new FloorStackResult(null, null, FloorStackProblem.NoFinish, stack);
    }

    /// <summary>Pisos encostados uns nos outros (em cadeia) a partir do clicado, de baixo para cima.</summary>
    private static List<FloorSlice> Cluster(IReadOnlyList<FloorSlice> slices, long pickedId, double maxGap)
    {
        var sorted = slices.OrderBy(slice => slice.Bottom).ThenBy(slice => slice.Top).ToList();
        var groups = new List<List<FloorSlice>>();
        var reach = double.NegativeInfinity;
        foreach (var slice in sorted)
        {
            if (groups.Count == 0 || slice.Bottom > reach + maxGap)
                groups.Add(new List<FloorSlice>());
            groups[^1].Add(slice);
            reach = Math.Max(reach, slice.Top);
        }

        return groups.FirstOrDefault(group => group.Any(slice => slice.Id == pickedId)) ?? new List<FloorSlice>();
    }
}
