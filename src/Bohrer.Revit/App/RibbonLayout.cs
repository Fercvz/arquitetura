namespace Bohrer.Revit.App;

/// <summary>Identificadores dos painéis, usados no <see cref="Commands.RibbonCommandAttribute"/>.</summary>
public static class PanelIds
{
    public const string Visualization = "visualization";
    public const string Verification = "verification";
    public const string Detailing = "detailing";
    public const string Documentation = "documentation";
    public const string General = "general";
}

internal sealed record PanelDefinition(string Id, string Title);

/// <summary>
/// Aba e painéis do Bohrer, na ordem em que aparecem na faixa de opções.
/// Para criar um painel novo: adicione um Id em <see cref="PanelIds"/> e uma linha aqui.
/// Painéis sem nenhum comando não são criados.
/// </summary>
internal static class RibbonLayout
{
    public const string TabName = "Bohrer";

    public static readonly IReadOnlyList<PanelDefinition> Panels = new PanelDefinition[]
    {
        new(PanelIds.Visualization, "Visualização"),
        new(PanelIds.Verification, "Verificação"),
        new(PanelIds.Detailing, "Detalhamento"),
        new(PanelIds.Documentation, "Documentação"),
        new(PanelIds.General, "Bohrer"),
    };
}
