using Autodesk.Revit.DB;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Settings;

namespace Bohrer.Revit.Features.Verification.ParameterCheck;

/// <param name="View">Vista de conferência; nula quando o parâmetro só é conferido em ambientes.</param>
/// <param name="RoomsMissing">Ambientes sem valor (contados no modelo todo); nulo quando ambientes não são conferidos.</param>
/// <param name="WithoutParameter">Categorias marcadas cujos elementos não têm o parâmetro: todos contam como sem valor.</param>
internal sealed record ParameterCheckResult(
    string ParameterName,
    View3D? View,
    bool Created,
    int Missing,
    int? RoomsMissing,
    IReadOnlyList<string> WithoutParameter);

/// <summary>
/// Cria (ou atualiza) a vista 3D de conferência de um parâmetro: mostra só os elementos em que ele está vazio.
/// Usa filtro de vista, então o elemento some da vista assim que o parâmetro é preenchido.
/// O Revit não mostra ambientes em vistas 3D: eles são só contados, no modelo todo.
/// </summary>
internal sealed class ParameterCheckService
{
    /// <summary>Prefixo dos filtros de vista criados pelo Bohrer.</summary>
    public const string FilterPrefix = "Bohrer - ";

    private readonly Document _document;
    private readonly ParameterCheckSettings _settings;
    private readonly ParameterPresence _presence;

    public ParameterCheckService(Document document, ParameterCheckSettings settings, ParameterPresence presence)
    {
        _document = document;
        _settings = settings;
        _presence = presence;
    }

    public string ViewNameFor(CheckableParameter parameter) =>
        ViewNames.Sanitize(string.Format(_settings.ViewNameFormat, parameter.Name));

    /// <summary>Confere o parâmetro nas categorias de <see cref="CheckableParameter.Categories"/>.</summary>
    public ParameterCheckResult Apply(View3D baseView, CheckableParameter parameter)
    {
        var viewName = ViewNameFor(parameter);
        int? roomsMissing = parameter.Categories.Any(IsRooms) ? CountMissingRooms(parameter) : null;

        // Ambientes não aparecem no 3D. Nas categorias sem o parâmetro não há o que filtrar: a categoria aparece inteira.
        var shown = parameter.Categories.Where(category => !IsRooms(category)).ToList();
        var filtered = shown.Where(category => _presence.CanFilter(parameter, category.BuiltInCategory)).Select(category => category.Id).ToList();
        var withoutParameter = shown.Where(category => !_presence.CanFilter(parameter, category.BuiltInCategory)).Select(category => category.Name).ToList();
        if (shown.Count == 0)
        {
            Log.Info($"Conferir parâmetro '{parameter.Name}': só ambientes, sem vista 3D; {roomsMissing} ambientes sem valor.");
            return new ParameterCheckResult(parameter.Name, null, false, 0, roomsMissing, withoutParameter);
        }

        using var transaction = new Transaction(_document, $"Bohrer: Conferir {parameter.Name}");
        transaction.Start();

        var view = ViewNames.Find3D(_document, viewName);
        var created = view is null;
        if (view is null)
        {
            if (!baseView.CanViewBeDuplicated(ViewDuplicateOption.Duplicate))
                throw new UserMessageException($"A vista \"{baseView.Name}\" não pode ser duplicada.");

            view = (View3D)_document.GetElement(baseView.Duplicate(ViewDuplicateOption.Duplicate));
            view.Name = viewName;
        }
        else
        {
            ViewGuards.EnsureEditable(_document, view);
        }

        var shownIds = shown.Select(category => category.Id).ToList();
        DetachTemplate(view);
        ViewGuards.DisableTemporaryModes(view);
        SetBrowserFolder(view);
        ShowOnlyCategories(view, shownIds);
        ApplyFilledFilter(view, parameter, filtered);

        _document.Regenerate();
        var missing = CountMissing(view, parameter, shownIds);

        transaction.Commit();

        Log.Info($"Conferir parâmetro '{parameter.Name}': vista '{view.Name}' {(created ? "criada" : "atualizada")} a partir de '{baseView.Name}', " +
                 $"{missing} elementos sem valor, categorias: {string.Join(", ", shown.Select(category => category.Name))}" +
                 (roomsMissing is null ? string.Empty : $"; {roomsMissing} ambientes sem valor") +
                 (withoutParameter.Count > 0 ? $"; sem o parâmetro: {string.Join(", ", withoutParameter)}" : string.Empty));

        return new ParameterCheckResult(parameter.Name, view, created, missing, roomsMissing, withoutParameter);
    }

    private static bool IsRooms(Category category) => category.BuiltInCategory == BuiltInCategory.OST_Rooms;

    /// <summary>Copia as configurações do modelo de vista para a própria vista e o desvincula, para poder alterá-la.</summary>
    private void DetachTemplate(View view)
    {
        if (view.ViewTemplateId == ElementId.InvalidElementId)
            return;

        if (_document.GetElement(view.ViewTemplateId) is View template)
            view.ApplyViewTemplateParameters(template);

        view.ViewTemplateId = ElementId.InvalidElementId;
    }

    /// <summary>Grava a pasta do navegador de projeto (ex.: Etapas do Projeto = 13 - COMPATIBILIZAÇÃO).</summary>
    private void SetBrowserFolder(View view)
    {
        if (string.IsNullOrWhiteSpace(_settings.BrowserFolderParameter))
            return;

        if (view.LookupParameter(_settings.BrowserFolderParameter) is { IsReadOnly: false, StorageType: StorageType.String } parameter)
            parameter.Set(_settings.BrowserFolderValue);
        else
            Log.Info($"Parâmetro de vista '{_settings.BrowserFolderParameter}' não encontrado ou somente leitura na vista '{view.Name}'.");
    }

    /// <summary>Mostra só as categorias conferidas; as demais categorias de modelo (e os vínculos) ficam ocultas.</summary>
    private void ShowOnlyCategories(View view, IReadOnlyCollection<ElementId> keep)
    {
        foreach (Category category in _document.Settings.Categories)
        {
            if (category.CategoryType != CategoryType.Model || !view.CanCategoryBeHidden(category.Id))
                continue;

            var hide = !keep.Contains(category.Id);
            if (view.GetCategoryHidden(category.Id) != hide)
                view.SetCategoryHidden(category.Id, hide);
        }
    }

    /// <summary>
    /// Filtro "parâmetro preenchido", aplicado com visibilidade desligada: sobra na vista o que está vazio.
    /// Sem categorias para filtrar, a vista fica sem filtro do Bohrer.
    /// </summary>
    private void ApplyFilledFilter(View view, CheckableParameter parameter, List<ElementId> categories)
    {
        if (categories.Count == 0)
        {
            RemoveBohrerFilters(view, ElementId.InvalidElementId);
            return;
        }

        var rules = new List<FilterRule> { ParameterFilterRuleFactory.CreateHasValueParameterRule(parameter.Id) };
        if (parameter.IsText)
            rules.Add(ParameterFilterRuleFactory.CreateNotEqualsRule(parameter.Id, string.Empty));
        var elementFilter = new ElementParameterFilter(rules);

        var filterName = $"{FilterPrefix}{parameter.Name} preenchido";
        var filter = new FilteredElementCollector(_document)
            .OfClass(typeof(ParameterFilterElement))
            .Cast<ParameterFilterElement>()
            .FirstOrDefault(candidate => candidate.Name == filterName);

        if (filter is null)
        {
            filter = ParameterFilterElement.Create(_document, filterName, categories, elementFilter);
        }
        else
        {
            filter.SetCategories(categories);
            filter.SetElementFilter(elementFilter);
        }

        RemoveBohrerFilters(view, filter.Id);
        if (!view.IsFilterApplied(filter.Id))
            view.AddFilter(filter.Id);
        view.SetFilterVisibility(filter.Id, false);
    }

    /// <summary>Tira filtros do Bohrer de outra conferência (vista duplicada de outra vista de conferência).</summary>
    private void RemoveBohrerFilters(View view, ElementId keep)
    {
        foreach (var applied in view.GetFilters())
        {
            if (applied != keep && _document.GetElement(applied) is ParameterFilterElement other && other.Name.StartsWith(FilterPrefix, StringComparison.Ordinal))
                view.RemoveFilter(applied);
        }
    }

    /// <summary>Ambientes colocados (com área) em que o parâmetro está vazio, em todos os níveis.</summary>
    private int CountMissingRooms(CheckableParameter parameter) =>
        new FilteredElementCollector(_document)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<SpatialElement>()
            .Where(room => room.Area > 0)
            .Count(room => !ParameterCatalog.IsFilled(room, parameter));

    private int CountMissing(View view, CheckableParameter parameter, List<ElementId> categories) =>
        new FilteredElementCollector(_document, view.Id)
            .WherePasses(new ElementMulticategoryFilter(categories))
            .WhereElementIsNotElementType()
            .Count(element => !ParameterCatalog.IsFilled(element, parameter));
}
