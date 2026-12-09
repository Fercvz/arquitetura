using Autodesk.Revit.DB;

namespace Bohrer.Revit.Features.Verification.ParameterCheck;

/// <summary>Um parâmetro de projeto (ou compartilhado) que pode ser conferido.</summary>
/// <param name="BoundCategories">Categorias conferidas a que o parâmetro está vinculado no projeto.</param>
/// <param name="Categories">Categorias que serão conferidas (as marcadas na matriz de Configurações).</param>
internal sealed record CheckableParameter(
    InternalDefinition Definition,
    Guid? SharedGuid,
    bool IsInstance,
    bool IsText,
    IReadOnlyList<Category> BoundCategories,
    IReadOnlyList<Category> Categories)
{
    public string Name => Definition.Name;

    public ElementId Id => Definition.Id;
}

/// <summary>Lista os parâmetros de projeto e compartilhados vinculados às categorias conferidas.</summary>
internal static class ParameterCatalog
{
    public static List<CheckableParameter> Find(Document document, IReadOnlySet<BuiltInCategory> checkedCategories)
    {
        var parameters = new List<CheckableParameter>();
        var iterator = document.ParameterBindings.ForwardIterator();
        while (iterator.MoveNext())
        {
            if (iterator.Key is not InternalDefinition definition || iterator.Current is not ElementBinding binding)
                continue;

            var categories = binding.Categories
                .Cast<Category>()
                .Where(category => category.CategoryType == CategoryType.Model && checkedCategories.Contains(category.BuiltInCategory))
                .OrderBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            if (categories.Count == 0)
                continue;

            var sharedGuid = (document.GetElement(definition.Id) as SharedParameterElement)?.GuidValue;
            parameters.Add(new CheckableParameter(definition, sharedGuid, binding is InstanceBinding, IsText(definition), categories, categories));
        }

        return parameters.OrderBy(parameter => parameter.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static bool IsText(Definition definition)
    {
        var dataType = definition.GetDataType();
        return dataType == SpecTypeId.String.Text
            || dataType == SpecTypeId.String.MultilineText
            || dataType == SpecTypeId.String.Url;
    }

    /// <summary>
    /// O parâmetro está preenchido no elemento? Procura no próprio elemento e depois no tipo, porque um parâmetro
    /// compartilhado pode vir das famílias como parâmetro de tipo.
    /// </summary>
    public static bool IsFilled(Element element, CheckableParameter parameter)
    {
        var value = Find(element, parameter);
        if (value is null && element.Document.GetElement(element.GetTypeId()) is { } type)
            value = Find(type, parameter);

        if (value is null || !value.HasValue)
            return false;

        return value.StorageType != StorageType.String || !string.IsNullOrEmpty(value.AsString());
    }

    private static Parameter? Find(Element element, CheckableParameter parameter) =>
        parameter.SharedGuid is { } guid ? element.get_Parameter(guid) : element.get_Parameter(parameter.Definition);
}

/// <summary>
/// Quais parâmetros os elementos de cada categoria têm: pelo vínculo do projeto ou por um parâmetro compartilhado
/// carregado nas famílias. É o que o Revit aceita em filtros de vista.
/// </summary>
internal sealed class ParameterPresence
{
    private readonly Dictionary<BuiltInCategory, HashSet<ElementId>> _filterable = new();

    public ParameterPresence(Document document, IEnumerable<BuiltInCategory> categories)
    {
        var filterable = ParameterFilterUtilities.GetAllFilterableCategories();
        foreach (var category in categories)
        {
            var id = new ElementId(category);
            _filterable[category] = filterable.Contains(id)
                ? ParameterFilterUtilities.GetFilterableParametersInCommon(document, new[] { id }).ToHashSet()
                : new HashSet<ElementId>();
        }
    }

    /// <summary>Dá para filtrar a categoria por este parâmetro numa vista?</summary>
    public bool CanFilter(CheckableParameter parameter, BuiltInCategory category) =>
        _filterable.TryGetValue(category, out var ids) && ids.Contains(parameter.Id);

    /// <summary>Os elementos da categoria têm o parâmetro?</summary>
    public bool Has(CheckableParameter parameter, BuiltInCategory category) =>
        parameter.BoundCategories.Any(bound => bound.BuiltInCategory == category) || CanFilter(parameter, category);
}
