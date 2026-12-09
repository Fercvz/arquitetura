namespace Bohrer.Core.Finishes;

/// <summary>
/// Um trecho do contorno do ambiente, na ordem do contorno. <see cref="InLineWithPrevious"/>: continua o trecho
/// anterior em linha reta, na mesma face (como a ponta de uma parede que chega entre duas outras).
/// </summary>
public sealed record PlasterEdge(double Length, bool Hosted, bool NoPlaster, bool InLineWithPrevious);

/// <summary>Quais trechos do contorno recebem reboco.</summary>
public static class PlasterRule
{
    /// <summary>
    /// Parede (ou pilar) recebe reboco; drywall não. Exceção: uma faixa curta de drywall (até <paramref name="maxBridge"/>)
    /// em linha entre dois trechos rebocados também recebe, para a camada seguir contínua pela face.
    /// </summary>
    /// <param name="edges">Trechos de um contorno fechado (o último encosta no primeiro).</param>
    public static bool[] Apply(IReadOnlyList<PlasterEdge> edges, double maxBridge)
    {
        var count = edges.Count;
        var plain = edges.Select(edge => edge.Hosted && !edge.NoPlaster).ToArray();
        var result = (bool[])plain.Clone();
        if (count < 3)
            return result;

        for (var i = 0; i < count; i++)
        {
            var edge = edges[i];
            var previous = (i + count - 1) % count;
            var next = (i + 1) % count;
            if (edge.Hosted && edge.NoPlaster && edge.Length <= maxBridge &&
                edge.InLineWithPrevious && edges[next].InLineWithPrevious && plain[previous] && plain[next])
                result[i] = true;
        }

        return result;
    }
}
