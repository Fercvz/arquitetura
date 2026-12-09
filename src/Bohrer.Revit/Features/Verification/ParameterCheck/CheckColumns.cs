using Autodesk.Revit.DB;
using Bohrer.Core.Parameters;

namespace Bohrer.Revit.Features.Verification.ParameterCheck;

/// <summary>Uma coluna da matriz parâmetro × categoria. Pode juntar várias categorias (ex.: parede cortina).</summary>
internal sealed record CheckColumn(string Key, IReadOnlyList<BuiltInCategory> Categories, string? GroupLabelPt = null, string? GroupLabelEn = null)
{
    /// <summary>Observação mostrada na dica do cabeçalho.</summary>
    public string? Note { get; init; }

    /// <summary>Nome mostrado no cabeçalho: o nome da categoria no idioma do Revit, ou o nome do grupo.</summary>
    public string Label(Document document, bool portuguese)
    {
        if (GroupLabelPt is not null)
            return portuguese ? GroupLabelPt : GroupLabelEn ?? GroupLabelPt;

        return CategoryName(document, Categories[0]);
    }

    /// <summary>Lista das categorias da coluna, para a dica do cabeçalho.</summary>
    public string Description(Document document) =>
        string.Join(", ", Categories.Select(category => CategoryName(document, category)));

    private static string CategoryName(Document document, BuiltInCategory category)
    {
        try
        {
            return Category.GetCategory(document, category)?.Name ?? LabelUtils.GetLabelFor(category);
        }
        catch (Exception)
        {
            return category.ToString();
        }
    }
}

/// <summary>
/// Categorias que o botão Parâmetro confere: são as colunas da matriz em Configurações.
/// Para conferir outra categoria, acrescente uma linha aqui.
/// </summary>
internal static class CheckColumns
{
    public static readonly IReadOnlyList<CheckColumn> All = new[]
    {
        Single(BuiltInCategory.OST_DuctTerminal),
        Single(BuiltInCategory.OST_Casework),
        Single(BuiltInCategory.OST_Ceilings),
        Single(BuiltInCategory.OST_Columns),
        new CheckColumn(
            "CurtainWall",
            new[] { BuiltInCategory.OST_CurtainWallPanels, BuiltInCategory.OST_CurtaSystem, BuiltInCategory.OST_CurtainWallMullions },
            "Parede cortina",
            "Curtain Wall"),
        Single(BuiltInCategory.OST_Doors),
        Single(BuiltInCategory.OST_Floors),
        Single(BuiltInCategory.OST_Furniture),
        Single(BuiltInCategory.OST_GenericModel),
        Single(BuiltInCategory.OST_Gutter),
        Single(BuiltInCategory.OST_LightingFixtures),
        Single(BuiltInCategory.OST_MechanicalEquipment),
        Single(BuiltInCategory.OST_Planting),
        Single(BuiltInCategory.OST_PlumbingFixtures),
        Single(BuiltInCategory.OST_StairsRailing),
        Single(BuiltInCategory.OST_Roofs),
        Single(BuiltInCategory.OST_Rooms) with
        {
            Note = "O Revit não mostra ambientes em vistas 3D: o Parâmetro só conta os ambientes sem valor.",
        },
        Single(BuiltInCategory.OST_SpecialityEquipment),
        Single(BuiltInCategory.OST_Stairs),
        Single(BuiltInCategory.OST_Cornices),
        Single(BuiltInCategory.OST_Walls),
        Single(BuiltInCategory.OST_Windows),
    };

    private static readonly Dictionary<BuiltInCategory, CheckColumn> ByCategory =
        All.SelectMany(column => column.Categories.Select(category => (category, column)))
            .ToDictionary(pair => pair.category, pair => pair.column);

    /// <summary>Todas as categorias conferidas, de todas as colunas.</summary>
    public static IReadOnlySet<BuiltInCategory> Categories { get; } = ByCategory.Keys.ToHashSet();

    public static CheckColumn? ColumnOf(BuiltInCategory category) =>
        ByCategory.TryGetValue(category, out var column) ? column : null;

    /// <summary>Os elementos de alguma categoria da coluna têm o parâmetro?</summary>
    public static bool HasParameter(CheckColumn column, CheckableParameter parameter, ParameterPresence presence) =>
        column.Categories.Any(category => presence.Has(parameter, category));

    /// <summary>
    /// O parâmetro com as categorias marcadas na matriz; nulo se nenhuma ficou marcada.
    /// Numa coluna com várias categorias (parede cortina), entram as que têm o parâmetro; se nenhuma tiver, todas.
    /// </summary>
    public static CheckableParameter? Restrict(CheckableParameter parameter, CategorySelection selection, ParameterPresence presence, Document document)
    {
        var categories = new List<Category>();
        foreach (var column in All)
        {
            var withParameter = column.Categories.Where(category => presence.Has(parameter, category)).ToList();
            if (!selection.IsChecked(parameter.Name, column.Key, withParameter.Count > 0))
                continue;

            foreach (var builtIn in withParameter.Count > 0 ? withParameter : column.Categories)
            {
                if (Category.GetCategory(document, builtIn) is { } category)
                    categories.Add(category);
            }
        }

        return categories.Count == 0 ? null : parameter with { Categories = categories };
    }

    private static CheckColumn Single(BuiltInCategory category) => new(category.ToString(), new[] { category });
}
