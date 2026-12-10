using System.Text.RegularExpressions;

namespace Bohrer.Core.Finishes;

/// <summary>
/// Famílias de tipos de parede pelo nome, sem as medidas: "ENCHIMENTO - 2cm" e "ENCHIMENTO - 20cm" são da família
/// "ENCHIMENTO". Um tipo fino de uma família que também tem tipos grossos é parede base (um enchimento de 2 cm), não
/// camada de acabamento (reboco, pintura, porcelanato), mesmo cabendo na espessura máxima de camada.
/// </summary>
public static class WallTypeFamily
{
    private static readonly Regex Size = new(@"\d+(?:[.,]\d+)?\s*(?:cm|mm|m)?(?![\p{L}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Separators = new(@"[^\p{L}\p{N}]+", RegexOptions.CultureInvariant);

    /// <summary>Nome sem as medidas, em maiúsculas: "ENCHIMENTO - 5.5cm" → "ENCHIMENTO". Vazio se o nome é só medida.</summary>
    public static string Key(string typeName)
    {
        var words = Separators.Split(Size.Replace(typeName ?? string.Empty, " "))
            .Where(word => word.Length > 0);
        return string.Join(" ", words).ToUpperInvariant();
    }

    /// <summary>
    /// Nomes dos tipos finos (até <paramref name="maxLayerThickness"/>) cuja família também tem um tipo mais grosso.
    /// </summary>
    public static ISet<string> ThinBases(IEnumerable<(string Name, double Width)> types, double maxLayerThickness)
    {
        var list = types.ToList();
        var thickFamilies = list
            .Where(type => type.Width > maxLayerThickness + 1e-9)
            .Select(type => Key(type.Name))
            .Where(key => key.Length > 0)
            .ToHashSet(StringComparer.Ordinal);

        return list
            .Where(type => type.Width <= maxLayerThickness + 1e-9 && thickFamilies.Contains(Key(type.Name)))
            .Select(type => type.Name)
            .ToHashSet(StringComparer.CurrentCultureIgnoreCase);
    }
}
