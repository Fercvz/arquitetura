using System.Text;

namespace Bohrer.Core.Help;

public enum InlineStyle
{
    Normal,
    Bold,
    Italic,
    Code,
}

/// <summary>Um trecho de texto com um estilo só.</summary>
public readonly record struct InlineRun(string Text, InlineStyle Style);

/// <summary>
/// Marcação dos textos da Ajuda: **negrito**, *itálico* e `código`, sem aninhar um no outro.
/// Um marcador sem par fica como texto.
/// </summary>
public static class InlineMarkup
{
    public static IReadOnlyList<InlineRun> Parse(string text)
    {
        var runs = new List<InlineRun>();
        var plain = new StringBuilder();

        void Flush()
        {
            if (plain.Length == 0)
                return;
            runs.Add(new InlineRun(plain.ToString(), InlineStyle.Normal));
            plain.Clear();
        }

        var i = 0;
        while (i < text.Length)
        {
            if (MarkerAt(text, i) is ({ } marker, var style))
            {
                var start = i + marker.Length;
                var close = text.IndexOf(marker, start, StringComparison.Ordinal);
                if (close > start)
                {
                    Flush();
                    runs.Add(new InlineRun(text[start..close], style));
                    i = close + marker.Length;
                    continue;
                }
            }

            plain.Append(text[i]);
            i++;
        }

        Flush();
        return runs;
    }

    /// <summary>Verdadeiro quando todo marcador tem par (nenhum * ou ` sobra no texto comum).</summary>
    public static bool IsBalanced(string text) =>
        Parse(text).All(run => run.Style != InlineStyle.Normal || run.Text.IndexOfAny(new[] { '*', '`' }) < 0);

    /// <summary>O texto sem os marcadores.</summary>
    public static string Plain(string text) => string.Concat(Parse(text).Select(run => run.Text));

    private static (string? Marker, InlineStyle Style) MarkerAt(string text, int i) => text[i] switch
    {
        '*' when i + 1 < text.Length && text[i + 1] == '*' => ("**", InlineStyle.Bold),
        '*' => ("*", InlineStyle.Italic),
        '`' => ("`", InlineStyle.Code),
        _ => (null, InlineStyle.Normal),
    };
}
