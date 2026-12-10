using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.General;

[Transaction(TransactionMode.ReadOnly)]
[RibbonCommand(PanelIds.General, "Sobre", IconKeys.Logo,
    Order = 100,
    ToolTip = "Versão e autor do Bohrer e pastas de logs e configurações.",
    Availability = typeof(AlwaysAvailable))]
public sealed class AboutCommand : BohrerCommand
{
    protected override Result Run(CommandContext context)
    {
        Dialogs.Info(
            $"Bohrer {BohrerInfo.Version}",
            $"Plugin de verificação e produtividade · Revit {context.Application.Application.VersionNumber}\n" +
            "Criado por Fernando Zanoni.",
            null,
            Dialogs.OpenFolder("Pasta de logs", Log.Folder),
            Dialogs.OpenFolder("Configurações", BohrerPaths.Root));
        return Result.Succeeded;
    }
}
