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

/// <summary>Identificadores dos botões com seta, usados em <see cref="Commands.RibbonCommandAttribute.Group"/>.</summary>
public static class ButtonGroupIds
{
    public const string Isolate = "isolate";
    public const string Links = "links";
}

internal sealed record PanelDefinition(string Id, string Title);

/// <summary>Botão com seta (como o 3D View do Revit): o clique faz a primeira ação; a seta abre as outras.</summary>
internal sealed record ButtonGroupDefinition(string Id, string Text, string Icon, string ToolTip);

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

    public static readonly IReadOnlyList<ButtonGroupDefinition> Groups = new ButtonGroupDefinition[]
    {
        new(ButtonGroupIds.Isolate, "Isolar", Shared.Icons.IconKeys.IsolateStorey,
            "Isolar Pavimento (na vista 3D ativa) ou Isolar em Lote (várias vistas 3D de uma vez)."),
        new(ButtonGroupIds.Links, "Vínculos", Shared.Icons.IconKeys.HideLinks,
            "Ocultar ou mostrar os vínculos (arquivos Revit vinculados) na vista ativa."),
    };
}
