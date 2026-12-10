using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Core.Storeys;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Infrastructure.Storage;
using Bohrer.Revit.Shared.Icons;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.Visualization, "Isolar\nPavimento", IconKeys.IsolateStorey,
    Order = 10,
    Group = ButtonGroupIds.Isolate,
    ToolTip = "Mostra na vista 3D ativa somente os elementos do pavimento escolhido.",
    Description = "Escolha um pavimento na lista. Na vista 3D ativa, ficam visíveis os elementos desse pavimento " +
                  "e tudo o que está entre ele e o pavimento de cima. O resto é ocultado.\n\n" +
                  "Cada elemento pertence a um único pavimento:\n" +
                  "1. se cabe inteiro entre o pavimento e o de cima, é desse pavimento;\n" +
                  "2. senão, vale o nível ao qual está vinculado;\n" +
                  "3. sem vínculo, vale a posição da base.\n\n" +
                  "A vista também recebe um filtro do Bohrer: o que for modelado depois no nível de outro pavimento já " +
                  "fica oculto, sem rodar de novo.\n\n" +
                  "Use Restaurar Vista para desfazer.",
    Availability = typeof(Active3DViewAvailability))]
public sealed class IsolateStoreyCommand : BohrerCommand
{
    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        if (context.ActiveView is not View3D { IsTemplate: false } view)
            throw new UserMessageException("Abra uma vista 3D antes de usar o Isolar Pavimento.");

        ViewGuards.EnsureEditable(document, view);

        if (!ViewNames.IsIfcView(view.Name)
            && !Dialogs.Confirm(
                "Vista fora do padrão 3D-IFC-",
                $"\"{view.Name}\" não começa com \"{ViewNames.IfcPrefix}\". Isolar mesmo assim?",
                "Isolar",
                "Cancelar"))
        {
            return Result.Cancelled;
        }

        var levels = StoreyQueries.GetLevels(document);
        if (levels.Count == 0)
            throw new UserMessageException("O modelo não possui níveis.");

        var settings = SettingsStore.Load();
        var classifier = new StoreyClassifier(levels);
        var previous = ViewStateStorage.Get(view, IsolateStoreyService.FeatureKey);

        var viewModel = new IsolateStoreyViewModel(
            view.Name,
            StoreyQueries.GetOptions(document, classifier),
            classifier.UsingAllLevels,
            settings.IsolateStorey.TopToleranceCm,
            previous?.StoreyId);

        var window = new IsolateStoreyWindow(viewModel);
        WindowOwner.Attach(window, context.MainWindowHandle);
        if (window.ShowDialog() != true || viewModel.SelectedStorey is not { } storey)
            return Result.Cancelled;

        settings.IsolateStorey.TopToleranceCm = viewModel.TopToleranceCm;
        SettingsStore.Save(settings);

        var result = new IsolateStoreyService(document, settings.IsolateStorey).Apply(view, storey.Id);
        Dialogs.Success($"{storey.Name} isolado", result.ToSummary());
        return Result.Succeeded;
    }
}
