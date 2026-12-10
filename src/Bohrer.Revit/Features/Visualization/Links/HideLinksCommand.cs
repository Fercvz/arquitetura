using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.Visualization.Links;

[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.Visualization, "Ocultar\nVínculos", IconKeys.HideLinks,
    Order = 50,
    Group = ButtonGroupIds.Links,
    ToolTip = "Oculta na vista ativa todos os vínculos Revit e IFC.",
    Description = "Oculta os modelos vinculados (Revit e IFC) que aparecem na vista ativa. " +
                  "Use Mostrar Vínculos para exibi-los de novo.",
    Availability = typeof(ModelViewAvailability))]
public sealed class HideLinksCommand : BohrerCommand
{
    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        var view = context.ActiveView;

        var links = LinkQueries.VisibleIn(document, view);
        if (links.Count == 0)
        {
            Dialogs.Info("Nenhum vínculo visível", "Não há vínculos Revit ou IFC visíveis nesta vista.");
            return Result.Cancelled;
        }

        ViewGuards.EnsureEditable(document, view);

        using (var transaction = new Transaction(document, "Bohrer: Ocultar vínculos"))
        {
            transaction.Start();
            view.HideElements(links.Select(link => link.Id).ToList());
            transaction.Commit();
        }

        Dialogs.Success(Dialogs.Count(links.Count, "vínculo ocultado", "vínculos ocultados"), null, LinkQueries.Names(document, links));
        return Result.Succeeded;
    }
}
