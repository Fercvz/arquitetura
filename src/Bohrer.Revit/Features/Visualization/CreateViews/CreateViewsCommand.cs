using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Core.Storeys;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Features.Visualization.IsolateStorey;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Shared.Icons;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Visualization.CreateViews;

[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.Visualization, "Criar\nVistas", IconKeys.CreateViews,
    Order = 5,
    ToolTip = "Cria vistas 3D isométricas só com os pavimentos e a Design Option escolhidos.",
    Description = "Use + para cada vista. O nome já começa com 3D-IFC-; marque os pavimentos, a opção de cada conjunto " +
                  "de Design Options e, se quiser, um modelo de vista.\n\n" +
                  "Cada vista mostra só os pavimentos marcados, com a regra do Isolar Pavimento (sem section box). " +
                  "Restaurar Vista desfaz o isolamento.",
    Availability = typeof(ProjectDocumentAvailability))]
public sealed class CreateViewsCommand : BohrerCommand
{
    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        if (document.IsReadOnly)
            throw new UserMessageException("O arquivo está aberto somente para leitura.");

        var levels = StoreyQueries.GetLevels(document);
        if (levels.Count == 0)
            throw new UserMessageException("O modelo não possui níveis.");

        var settings = SettingsStore.Load();
        var options = settings.CreateViews;
        var storeys = StoreyQueries.GetOptions(document, new StoreyClassifier(levels));
        var optionSets = DesignOptionQueries.GetSets(document);
        var templates = Templates(document);
        var defaultTemplate = templates.FirstOrDefault(template =>
            template.Id is not null && string.Equals(template.Name, options.LastTemplate, StringComparison.CurrentCultureIgnoreCase)) ?? templates[0];

        var folders = Folders(document, options.BrowserFolderParameter, out var hasFolderParameter);
        var folder = context.ActiveView.LookupParameter(options.BrowserFolderParameter)?.AsString();
        if (string.IsNullOrWhiteSpace(folder))
            folder = options.LastFolder ?? string.Empty;

        var existing = new FilteredElementCollector(document)
            .OfClass(typeof(View3D))
            .Cast<View3D>()
            .Select(view => view.Name)
            .ToHashSet(StringComparer.CurrentCultureIgnoreCase);

        Log.Info($"Criar vistas: {storeys.Count} pavimentos, {optionSets.Count} conjuntos de Design Options " +
                 $"({string.Join("; ", optionSets.Select(set => $"{set.Name}: {string.Join(", ", set.Choices.Skip(1).Select(choice => choice.Label))}"))}).");

        var viewModel = new CreateViewsViewModel(
            storeys, optionSets, templates, defaultTemplate, folders, folder, hasFolderParameter, existing.Contains);
        var window = new CreateViewsWindow(viewModel);
        WindowOwner.Attach(window, context.MainWindowHandle);
        if (window.ShowDialog() != true)
            return Result.Cancelled;

        options.LastFolder = hasFolderParameter && !string.IsNullOrWhiteSpace(viewModel.Folder) ? viewModel.Folder.Trim() : options.LastFolder;
        options.LastTemplate = viewModel.Drafts[^1].Template.Id is null ? null : viewModel.Drafts[^1].Template.Name;
        SettingsStore.Save(settings);

        var service = new CreateViewsService(document, settings);
        var lines = new List<string>();
        var created = 0;
        View3D? firstView = null;

        using (var group = new TransactionGroup(document, "Bohrer: Criar vistas"))
        {
            group.Start();
            foreach (var draft in viewModel.Drafts)
            {
                var request = new ViewRequest(
                    draft.Name.Trim(),
                    draft.CheckedStoreys.Select(storey => storey.Id).ToList(),
                    draft.OptionSets.Select(set => new OptionSetChoiceValue(set.Set, set.Selected)).ToList(),
                    draft.Template,
                    hasFolderParameter ? viewModel.Folder : null);
                try
                {
                    var result = service.Create(request);
                    firstView ??= result.View;
                    created++;
                    lines.Add(Describe(draft, result));
                    lines.AddRange(result.Notes.Select(note => $"⚠ {request.Name}: {note}"));
                }
                catch (UserMessageException ex)
                {
                    lines.Add($"✗ {request.Name}: {ex.Message}");
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    Log.Error($"Criar vista '{request.Name}' falhou.", ex);
                    lines.Add($"✗ {request.Name}: {ex.Message}");
                }
            }

            group.Assimilate();
        }

        Log.Info("Criar vistas:\n" + string.Join("\n", lines));
        if (firstView is not null)
            context.UiDocument.ActiveView = firstView;

        Dialogs.Summary(Dialogs.Count(created, "vista criada", "vistas criadas"), "Um Ctrl+Z desfaz tudo.", lines);
        return created > 0 ? Result.Succeeded : Result.Cancelled;
    }

    private static string Describe(ViewDraft draft, CreateViewResult result)
    {
        var parts = new List<string> { string.Join(", ", draft.CheckedStoreys.Select(storey => storey.Name)) };
        parts.AddRange(draft.OptionSets.Where(set => set.Selected.Id is not null).Select(set => set.Selected.ShortName));
        parts.Add($"{result.Isolation.VisibleText} visíveis");
        return $"✓ {result.View.Name}: {string.Join(" · ", parts)}";
    }

    /// <summary>"Nenhum" e os modelos de vista 3D, por nome.</summary>
    private static IReadOnlyList<TemplateChoice> Templates(Document document)
    {
        var templates = new List<TemplateChoice> { new(null, "Nenhum") };
        templates.AddRange(new FilteredElementCollector(document)
            .OfClass(typeof(View3D))
            .Cast<View3D>()
            .Where(view => view.IsTemplate)
            .OrderBy(view => view.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(view => new TemplateChoice(view.Id.Value, view.Name)));
        return templates;
    }

    /// <summary>Valores já usados no parâmetro de pasta das vistas (ex.: "00 - AUXILIAR").</summary>
    private static IReadOnlyList<string> Folders(Document document, string parameterName, out bool exists)
    {
        exists = false;
        if (string.IsNullOrWhiteSpace(parameterName))
            return [];

        var values = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var view in new FilteredElementCollector(document).OfClass(typeof(View)).Cast<View>().Where(view => !view.IsTemplate))
        {
            if (view.LookupParameter(parameterName) is not { } parameter)
                continue;

            exists = true;
            if (parameter.AsString() is { Length: > 0 } value)
                values.Add(value.Trim());
        }

        return values.ToList();
    }
}
