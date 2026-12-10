using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.Visualization.Links;

[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.Visualization, "Mostrar\nVínculos", IconKeys.ShowLinks,
    Order = 60,
    Group = ButtonGroupIds.Links,
    ToolTip = "Mostra na vista ativa todos os vínculos Revit e IFC que estão ocultos.",
    Description = "Reexibe os modelos vinculados (Revit e IFC) ocultos na vista ativa, " +
                  "inclusive os ocultados manualmente, e liga a categoria Vínculos do Revit se ela estiver desligada.",
    Availability = typeof(ModelViewAvailability))]
public sealed class ShowLinksCommand : BohrerCommand
{
    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        var view = context.ActiveView;

        var hidden = LinkQueries.HiddenIn(document, view);
        var categoryId = new ElementId(BuiltInCategory.OST_RvtLinks);
        var categoryWasHidden = view.GetCategoryHidden(categoryId);

        if (hidden.Count == 0 && !categoryWasHidden)
        {
            Dialogs.Info("Nenhum vínculo oculto", "Todos os vínculos já estão visíveis nesta vista.");
            return Result.Cancelled;
        }

        ViewGuards.EnsureEditable(document, view);

        var categoryLocked = false;
        using (var transaction = new Transaction(document, "Bohrer: Mostrar vínculos"))
        {
            transaction.Start();

            if (hidden.Count > 0)
                view.UnhideElements(hidden.Select(link => link.Id).ToList());

            if (categoryWasHidden)
            {
                try
                {
                    view.SetCategoryHidden(categoryId, false);
                }
                catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.InvalidOperationException or Autodesk.Revit.Exceptions.ArgumentException)
                {
                    Log.Warn($"Não foi possível ligar a categoria Vínculos do Revit na vista '{view.Name}': {ex.Message}");
                }

                categoryLocked = view.GetCategoryHidden(categoryId);
            }

            transaction.Commit();
        }

        var names = LinkQueries.Names(document, hidden);
        var title = hidden.Count == 0 ? "Vínculos" : Dialogs.Count(hidden.Count, "vínculo exibido", "vínculos exibidos");
        if (categoryLocked)
            Dialogs.Warning(title, "A categoria Vínculos continua desligada pelo modelo de vista.", names);
        else if (categoryWasHidden)
            Dialogs.Success(title, "A categoria Vínculos foi ligada.", names);
        else
            Dialogs.Success(title, null, names);
        return Result.Succeeded;
    }
}
