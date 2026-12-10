using System.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Bohrer.Core.Help;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Shared.Icons;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.General.Help;

/// <summary>
/// Abre a janela de Ajuda. Ela não trava o Revit: dá para seguir o "Antes de usar" com a janela aberta.
/// Clicar de novo traz a mesma janela para a frente.
/// </summary>
[Transaction(TransactionMode.ReadOnly)]
[RibbonCommand(PanelIds.General, "Ajuda", IconKeys.Help,
    Order = 95,
    ToolTip = "Explica cada botão do Bohrer: para que serve, o que conferir antes de usar e as regras que ele segue.",
    Description = "A janela fica aberta enquanto você trabalha no Revit. A aba Início mostra o que o modelo precisa ter "
        + "e em que vista cada botão funciona.",
    Availability = typeof(AlwaysAvailable))]
public sealed class HelpCommand : BohrerCommand
{
    private static HelpWindow? _window;

    protected override Result Run(CommandContext context)
    {
        if (_window is { } open)
        {
            if (open.WindowState == WindowState.Minimized)
                open.WindowState = WindowState.Normal;
            open.Activate();
            return Result.Succeeded;
        }

        var window = new HelpWindow(HelpCatalog.Topics);
        WindowOwner.Attach(window, context.MainWindowHandle);
        window.Closed += (_, _) => _window = null;
        _window = window;
        window.Show();
        return Result.Succeeded;
    }
}
