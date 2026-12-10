using System.Globalization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Storage;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.Visualization, "Restaurar\nVista", IconKeys.RestoreView,
    Order = 30,
    ToolTip = "Mostra de novo os elementos que o Isolar Pavimento ocultou na vista 3D ativa.",
    Description = "Reexibe somente o que o Bohrer ocultou e tira o filtro do Isolar da vista. Elementos que você ocultou " +
                  "manualmente continuam ocultos.",
    Availability = typeof(Active3DViewAvailability))]
public sealed class RestoreViewCommand : BohrerCommand
{
    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        if (context.ActiveView is not View3D { IsTemplate: false } view)
            throw new UserMessageException("Abra uma vista 3D antes de usar o Restaurar Vista.");

        var record = ViewStateStorage.Get(view, IsolateStoreyService.FeatureKey);
        if (record is null)
        {
            Dialogs.Info("Nada para restaurar", "O Bohrer não ocultou elementos nesta vista.");
            return Result.Cancelled;
        }

        ViewGuards.EnsureEditable(document, view);

        int restored;
        using (var transaction = new Transaction(document, "Bohrer: Restaurar vista"))
        {
            transaction.Start();
            restored = ViewStateStorage.RestoreHiddenElements(view, IsolateStoreyService.FeatureKey);
            StoreyViewFilter.RemoveFromView(document, view);
            StoreyViewFilter.DeleteUnused(document);
            transaction.Commit();
        }

        Dialogs.Success(
            "Vista restaurada",
            $"{restored.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"))} elementos visíveis de novo. O que foi ocultado à mão continua oculto.");
        return Result.Succeeded;
    }
}
