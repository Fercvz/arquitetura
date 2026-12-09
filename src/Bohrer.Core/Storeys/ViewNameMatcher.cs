using System.Globalization;
using System.Text;

namespace Bohrer.Core.Storeys;

/// <summary>
/// Adivinha o pavimento de uma vista pelo nome. Entende o nome do pavimento escrito por extenso
/// ("3D-IFC - Térreo" → "Térreo") e a forma abreviada com número ("3D-IFC-PAV02" → "2º PAV. TIPO").
/// </summary>
public static class ViewNameMatcher
{
    private const int MinimumWordLength = 3;

    /// <summary>Índice do pavimento que combina com o nome da vista, ou -1 se nenhum (ou mais de um) combinar.</summary>
    public static int FindStorey(string viewName, IReadOnlyList<string> storeyNames)
    {
        var viewTokens = Tokenize(viewName);
        if (viewTokens.Count == 0)
            return -1;

        // 1. Nome do pavimento inteiro dentro do nome da vista: vence o nome mais longo.
        var viewText = $" {string.Join(' ', viewTokens)} ";
        var byName = storeyNames
            .Select((name, index) => (Index: index, Text: string.Join(' ', Tokenize(name))))
            .Where(item => item.Text.Length > 0 && viewText.Contains($" {item.Text} ", StringComparison.Ordinal))
            .OrderByDescending(item => item.Text.Length)
            .ToList();
        if (byName.Count > 0)
            return byName[0].Index;

        // 2. Palavra e número lado a lado nos dois nomes: "PAV02" combina com "2º PAV. TIPO".
        var viewPairs = WordNumberPairs(viewTokens);
        if (viewPairs.Count == 0)
            return -1;

        var matches = storeyNames
            .Select((name, index) => (Index: index, Pairs: WordNumberPairs(Tokenize(name))))
            .Where(item => item.Pairs.Any(pair => viewPairs.Any(viewPair => Matches(pair, viewPair))))
            .Select(item => item.Index)
            .ToList();

        return matches.Count == 1 ? matches[0] : -1;
    }

    private static bool Matches((string Word, int Number) a, (string Word, int Number) b) =>
        a.Number == b.Number &&
        Math.Min(a.Word.Length, b.Word.Length) >= MinimumWordLength &&
        (a.Word.StartsWith(b.Word, StringComparison.Ordinal) || b.Word.StartsWith(a.Word, StringComparison.Ordinal));

    /// <summary>Pares (palavra, número) de tokens vizinhos, em qualquer ordem: "pav 02" e "2 pav".</summary>
    private static List<(string Word, int Number)> WordNumberPairs(IReadOnlyList<string> tokens)
    {
        var pairs = new List<(string, int)>();
        for (var i = 0; i + 1 < tokens.Count; i++)
        {
            if (TryNumber(tokens[i], out var number) && !TryNumber(tokens[i + 1], out _))
                pairs.Add((tokens[i + 1], number));
            else if (!TryNumber(tokens[i], out _) && TryNumber(tokens[i + 1], out number))
                pairs.Add((tokens[i], number));
        }

        return pairs;
    }

    private static bool TryNumber(string token, out int number) =>
        int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    /// <summary>
    /// Minúsculas, sem acentos, sem pontuação e com letras separadas de números:
    /// "3D-IFC-PAV02" vira [3, d, ifc, pav, 02] e "2º PAV. TIPO" vira [2, pav, tipo].
    /// </summary>
    private static List<string> Tokenize(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var tokens = new List<string>();
        var current = new StringBuilder();
        var currentIsDigit = false;

        void Flush()
        {
            if (current.Length > 0)
                tokens.Add(current.ToString());
            current.Clear();
        }

        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark || character is 'º' or 'ª' or '°')
                continue;

            if (!char.IsLetterOrDigit(character))
            {
                Flush();
                continue;
            }

            var isDigit = char.IsDigit(character);
            if (current.Length > 0 && isDigit != currentIsDigit)
                Flush();

            currentIsDigit = isDigit;
            current.Append(character);
        }

        Flush();
        return tokens;
    }
}
