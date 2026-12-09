using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Features.Visualization.IsolateStorey;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.Settings;

namespace Bohrer.Revit.Features.Visualization.CreateViews;

/// <summary>O que o usuário pediu para uma vista.</summary>
internal sealed record ViewRequest(
    string Name,
    IReadOnlyList<long> StoreyIds,
    IReadOnlyList<OptionSetChoiceValue> Options,
    TemplateChoice Template,
    string? Folder);

/// <summary>Opção escolhida num conjunto (Id nulo: só o Main Model).</summary>
internal sealed record OptionSetChoiceValue(OptionSetInfo Set, OptionChoice Choice);

internal sealed record CreateViewResult(View3D View, IsolateStoreyResult Isolation, IReadOnlyList<string> Notes);

/// <summary>
/// Cria uma vista 3D isométrica: nome, pasta, Design Option, modelo de vista e, por fim, o isolamento dos pavimentos
/// (a mesma regra do Isolar Pavimento, sem section box).
/// </summary>
internal sealed class CreateViewsService
{
    private static readonly ElementId DesignOptionsParameterId = new(BuiltInParameter.VIS_GRAPHICS_DESIGNOPTIONS);

    private readonly Document _document;
    private readonly IsolateStoreyService _isolate;
    private readonly string _folderParameter;
    private readonly ElementId _viewTypeId;

    public CreateViewsService(Document document, BohrerSettings settings)
    {
        _document = document;
        _isolate = new IsolateStoreyService(document, settings.IsolateStorey);
        _folderParameter = settings.CreateViews.BrowserFolderParameter;
        _viewTypeId = new FilteredElementCollector(document)
            .OfClass(typeof(ViewFamilyType))
            .Cast<ViewFamilyType>()
            .FirstOrDefault(type => type.ViewFamily == ViewFamily.ThreeDimensional)?.Id
            ?? throw new UserMessageException("O modelo não tem tipo de vista 3D.");
    }

    public CreateViewResult Create(ViewRequest request)
    {
        var notes = new List<string>();
        using var group = new TransactionGroup(_document, $"Bohrer: Criar vista {request.Name}");
        group.Start();
        try
        {
            var view = CreateView(request, notes);
            HideMainModelOnlySets(view, request);
            CheckChosenOptions(view, request, notes);
            var isolation = _isolate.Apply(view, request.StoreyIds);
            group.Assimilate();
            return new CreateViewResult(view, isolation, notes);
        }
        catch
        {
            if (group.HasStarted() && !group.HasEnded())
                group.RollBack();
            throw;
        }
    }

    private View3D CreateView(ViewRequest request, List<string> notes)
    {
        using var transaction = new Transaction(_document, "Bohrer: Criar vista 3D");
        transaction.Start();

        var view = View3D.CreateIsometric(_document, _viewTypeId);
        try
        {
            view.Name = request.Name;
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException)
        {
            throw new UserMessageException("Já existe uma vista com esse nome.");
        }

        SetFolder(view, request.Folder);
        ChooseOptions(view, request, notes);
        if (request.Template.Id is { } templateId)
            ApplyTemplate(view, new ElementId(templateId), request.Template.Name, notes);

        transaction.Commit();
        return view;
    }

    private void SetFolder(View view, string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(_folderParameter))
            return;

        if (view.LookupParameter(_folderParameter) is { IsReadOnly: false, StorageType: StorageType.String } parameter)
            parameter.Set(folder.Trim());
        else
            Log.Info($"Parâmetro de vista '{_folderParameter}' não encontrado ou somente leitura na vista '{view.Name}'.");
    }

    /// <summary>
    /// A API não muda a aba Design Options do V/G, mas o "Visible In Option" da vista muda: ao receber uma opção,
    /// o Revit passa o V/G do conjunto para ela. Depois volta para "todas", e o V/G continua com a opção
    /// (a vista não fica presa à opção).
    /// </summary>
    private void ChooseOptions(View3D view, ViewRequest request, List<string> notes)
    {
        var chosen = request.Options.Where(option => option.Choice.Id is not null).ToList();
        if (chosen.Count == 0)
            return;

        if (view.get_Parameter(BuiltInParameter.VIEWER_OPTION_VISIBILITY) is not { IsReadOnly: false } parameter)
        {
            notes.Add("o Revit não deixou escolher a Design Option nesta vista");
            return;
        }

        foreach (var option in chosen)
        {
            parameter.Set(new ElementId(option.Choice.Id!.Value));
            _document.Regenerate();
        }

        parameter.Set(ElementId.InvalidElementId);
    }

    private void ApplyTemplate(View3D view, ElementId templateId, string templateName, List<string> notes)
    {
        if (!view.IsValidViewTemplate(templateId))
        {
            notes.Add($"o modelo de vista \"{templateName}\" não serve para vista 3D e não foi aplicado");
            return;
        }

        view.ViewTemplateId = templateId;
    }

    /// <summary>Conjuntos com "Só Main Model": oculta os elementos das opções que a vista mostra (a principal).</summary>
    private void HideMainModelOnlySets(View3D view, ViewRequest request)
    {
        var ids = request.Options
            .Where(option => option.Choice.Id is null)
            .SelectMany(option => option.Set.OptionIds)
            .SelectMany(optionId => new FilteredElementCollector(_document, view.Id)
                .WherePasses(new ElementDesignOptionFilter(new ElementId(optionId)))
                .WhereElementIsNotElementType()
                .Where(element => element.CanBeHidden(view))
                .Select(element => element.Id))
            .ToList();
        if (ids.Count == 0)
            return;

        using var transaction = new Transaction(_document, "Bohrer: Ocultar Design Options");
        transaction.Start();
        view.HideElements(ids);
        transaction.Commit();
        Log.Info($"Criar vista '{view.Name}': {ids.Count} elementos de Design Options ocultados (só Main Model).");
    }

    /// <summary>Confere se a opção escolhida aparece mesmo na vista (o modelo de vista pode controlar isso).</summary>
    private void CheckChosenOptions(View3D view, ViewRequest request, List<string> notes)
    {
        foreach (var option in request.Options.Where(option => option.Choice.Id is not null))
        {
            var optionId = new ElementId(option.Choice.Id!.Value);
            var inModel = new FilteredElementCollector(_document)
                .WherePasses(new ElementDesignOptionFilter(optionId))
                .WhereElementIsNotElementType()
                .FirstElementId() is not null;
            if (!inModel)
                continue;

            var inView = new FilteredElementCollector(_document, view.Id)
                .WherePasses(new ElementDesignOptionFilter(optionId))
                .FirstElementId() is not null;
            if (inView)
                continue;

            notes.Add(ControlsDesignOptions(view)
                ? $"{option.Choice.ShortName} não aparece: o modelo de vista controla as Design Options"
                : $"{option.Choice.ShortName} não aparece na vista");
        }
    }

    private bool ControlsDesignOptions(View view) =>
        _document.GetElement(view.ViewTemplateId) is View template
        && template.GetTemplateParameterIds().Contains(DesignOptionsParameterId)
        && !template.GetNonControlledTemplateParameterIds().Contains(DesignOptionsParameterId);
}

/// <summary>Leitura dos conjuntos de Design Options.</summary>
internal static class DesignOptionQueries
{
    public static IReadOnlyList<OptionSetInfo> GetSets(Document document) =>
        new FilteredElementCollector(document)
            .OfClass(typeof(DesignOption))
            .Cast<DesignOption>()
            .GroupBy(option => option.get_Parameter(BuiltInParameter.OPTION_SET_ID)?.AsElementId() ?? ElementId.InvalidElementId)
            .Select(group =>
            {
                var setName = document.GetElement(group.Key)?.Name ?? "Design Options";
                var options = group
                    .Select(option => (Option: option, Name: CleanName(option.Name, setName)))
                    .OrderBy(option => option.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

                var choices = new List<OptionChoice> { new(null, "Só Main Model", "Main Model") };
                choices.AddRange(options.Select(option => new OptionChoice(
                    option.Option.Id.Value,
                    option.Option.IsPrimary ? $"{option.Name} (principal)" : option.Name,
                    option.Name)));
                return new OptionSetInfo(group.Key.Value, setName, choices, options.Select(option => option.Option.Id.Value).ToList());
            })
            .OrderBy(set => set.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>"OPÇÕES : OPC01 &lt;primary&gt;" → "OPC01".</summary>
    private static string CleanName(string name, string setName)
    {
        var clean = Regex.Replace(name, @"\s*<[^>]*>\s*$", string.Empty).Trim();
        var prefix = setName + " : ";
        return clean.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase) ? clean[prefix.Length..].Trim() : clean;
    }
}
