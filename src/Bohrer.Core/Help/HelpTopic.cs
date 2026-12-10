namespace Bohrer.Core.Help;

/// <summary>
/// Uma aba da janela de Ajuda: a explicação de um botão para quem não conhece o plugin. Os textos aceitam a marcação
/// de <see cref="InlineMarkup"/> (**negrito**, *itálico*, `código`).
/// </summary>
public sealed class HelpTopic
{
    public required string Id { get; init; }

    /// <summary>Texto da aba.</summary>
    public required string Tab { get; init; }

    public required string Title { get; init; }

    /// <summary>Chave do ícone do botão (as mesmas do IconKeys do plugin).</summary>
    public required string Icon { get; init; }

    /// <summary>Para que serve, numa ou duas frases.</summary>
    public required string Purpose { get; init; }

    public string Panel { get; init; } = "";

    /// <summary>Em que vista o botão fica ligado.</summary>
    public string Where { get; init; } = "";

    /// <summary>O que conferir antes de clicar (lista para marcar).</summary>
    public IReadOnlyList<string> Before { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Steps { get; init; } = Array.Empty<string>();

    /// <summary>Frase antes das regras numeradas (<see cref="RulesInOrder"/>).</summary>
    public string? RulesIntro { get; init; }

    /// <summary>Regras que valem nesta ordem (a primeira que serve decide).</summary>
    public IReadOnlyList<string> RulesInOrder { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Rules { get; init; } = Array.Empty<string>();

    /// <summary>Regras agrupadas com um título cada (para os botões com muitas regras).</summary>
    public IReadOnlyList<HelpGroup> RuleGroups { get; init; } = Array.Empty<HelpGroup>();

    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Aba de abertura: em vez de passo a passo e regras, mostra o que o modelo precisa ter (<see cref="Before"/>),
    /// o que vale para todos os botões (<see cref="Rules"/>) e a tabela de onde cada botão funciona.
    /// </summary>
    public bool IsOverview { get; init; }

    /// <summary>Todos os textos da aba, para conferir a marcação.</summary>
    public IEnumerable<string> AllTexts =>
        new[] { Tab, Title, Purpose, Panel, Where, RulesIntro ?? "" }
            .Concat(Before).Concat(Steps).Concat(RulesInOrder).Concat(Rules)
            .Concat(RuleGroups.SelectMany(group => group.Items.Prepend(group.Title)))
            .Concat(Warnings);
}

public sealed record HelpGroup(string Title, IReadOnlyList<string> Items);
