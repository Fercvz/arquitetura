using System.Globalization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Core.Storeys;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Infrastructure.Storage;
using Bohrer.Revit.Shared.Icons;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.Visualization, "Isolar\nem Lote", IconKeys.IsolateBatch,
    Order = 20,
    Group = ButtonGroupIds.Isolate,
    ToolTip = "Tabela com as vistas 3D e o pavimento de cada uma, para isolar ou restaurar várias vistas de uma vez.",
    Description = "Lista as vistas 3D do modelo com o pavimento isolado hoje em cada uma. " +
                  "Escolha o pavimento de cada vista (ou use Sugerir por nome), marque as vistas e clique em Isolar marcadas. " +
                  "Todas as vistas são alteradas numa única operação: um Ctrl+Z desfaz tudo.",
    Availability = typeof(ProjectDocumentAvailability))]
public sealed class BatchIsolateCommand : BohrerCommand
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        var settings = SettingsStore.Load();

        var levels = StoreyQueries.GetLevels(document);
        if (levels.Count == 0)
            throw new UserMessageException("O modelo não possui níveis.");

        var classifier = new StoreyClassifier(levels);
        var storeys = StoreyQueries.GetOptions(document, classifier);

        var views = new FilteredElementCollector(document)
            .OfClass(typeof(View3D))
            .Cast<View3D>()
            .Where(view => !view.IsTemplate)
            .OrderBy(view => view.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (views.Count == 0)
            throw new UserMessageException("O modelo não tem vistas 3D.");

        var rows = views.Select(view => CreateRow(view, storeys)).ToList();
        var viewModel = new BatchIsolateViewModel(rows, storeys, classifier.UsingAllLevels, settings.IsolateStorey.TopToleranceCm);

        var window = new BatchIsolateWindow(viewModel);
        WindowOwner.Attach(window, context.MainWindowHandle);
        if (window.ShowDialog() != true || viewModel.Action == BatchAction.None)
            return Result.Cancelled;

        settings.IsolateStorey.TopToleranceCm = viewModel.TopToleranceCm;
        SettingsStore.Save(settings);

        var selected = viewModel.SelectedRows;
        var viewsById = views.ToDictionary(view => view.Id.Value);
        var lines = viewModel.Action == BatchAction.Isolate
            ? Isolate(document, settings.IsolateStorey, selected, viewsById)
            : Restore(document, selected, viewsById);

        var done = lines.Count(line => line.StartsWith('✓'));
        var title = viewModel.Action == BatchAction.Isolate
            ? Dialogs.Count(done, "vista isolada", "vistas isoladas")
            : Dialogs.Count(done, "vista restaurada", "vistas restauradas");
        Dialogs.Summary(title, "Um Ctrl+Z desfaz tudo.", lines);
        return Result.Succeeded;
    }

    private static BatchViewRow CreateRow(View3D view, IReadOnlyList<StoreyOption> storeys)
    {
        var record = ViewStateStorage.Get(view, IsolateStoreyService.FeatureKey);
        var current = record?.StoreyId is { } storeyId ? storeys.FirstOrDefault(storey => storey.Id == storeyId) : null;
        var status = record is null
            ? "—"
            : $"{record.StoreyName ?? current?.Name ?? "?"}, em {record.AppliedAt.ToString("dd/MM/yyyy HH:mm", PtBr)}";
        return new BatchViewRow(view.Id.Value, view.Name, current, status);
    }

    private static List<string> Isolate(Document document, IsolateStoreySettings settings, IReadOnlyList<BatchViewRow> rows, Dictionary<long, View3D> views)
    {
        var service = new IsolateStoreyService(document, settings);
        var lines = new List<string>();

        using var group = new TransactionGroup(document, "Bohrer: Isolar pavimentos em lote");
        group.Start();
        foreach (var row in rows)
        {
            var view = views[row.ViewId];
            try
            {
                ViewGuards.EnsureEditable(document, view);
                var result = service.Apply(view, row.Storey!.Id);
                lines.Add($"✓ {view.Name} → {result.StoreyName}: {result.VisibleText} visíveis, {result.HiddenText} ocultados");
            }
            catch (UserMessageException ex)
            {
                lines.Add($"✗ {view.Name}: {ex.Message}");
            }
        }

        group.Assimilate();
        Log.Info("Isolamento em lote:\n" + string.Join("\n", lines));
        return lines;
    }

    private static List<string> Restore(Document document, IReadOnlyList<BatchViewRow> rows, Dictionary<long, View3D> views)
    {
        var lines = new List<string>();

        using var group = new TransactionGroup(document, "Bohrer: Restaurar vistas em lote");
        group.Start();
        foreach (var row in rows)
        {
            var view = views[row.ViewId];
            try
            {
                if (ViewStateStorage.Get(view, IsolateStoreyService.FeatureKey) is null)
                {
                    lines.Add($"– {view.Name}: nada para restaurar");
                    continue;
                }

                ViewGuards.EnsureEditable(document, view);
                using var transaction = new Transaction(document, "Bohrer: Restaurar vista");
                transaction.Start();
                var restored = ViewStateStorage.RestoreHiddenElements(view, IsolateStoreyService.FeatureKey);
                StoreyViewFilter.RemoveFromView(document, view);
                StoreyViewFilter.DeleteUnused(document);
                transaction.Commit();
                lines.Add($"✓ {view.Name}: {restored.ToString("N0", PtBr)} elementos visíveis de novo");
            }
            catch (UserMessageException ex)
            {
                lines.Add($"✗ {view.Name}: {ex.Message}");
            }
        }

        group.Assimilate();
        Log.Info("Restauração em lote:\n" + string.Join("\n", lines));
        return lines;
    }
}
