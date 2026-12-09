using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;

namespace Bohrer.Revit.Commands;

/// <summary>
/// Base de todos os comandos do Bohrer: registra no log, trata cancelamentos e mostra erros de forma amigável.
/// Para criar um comando novo, herde desta classe e marque-a com <see cref="RibbonCommandAttribute"/>.
/// </summary>
public abstract class BohrerCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var name = GetType().Name;
        try
        {
            Log.Info($"{name}: iniciado.");
            Dialogs.Owner = commandData.Application.MainWindowHandle;
            var result = Run(new CommandContext(commandData.Application));
            Log.Info($"{name}: {result}.");
            return result;
        }
        catch (UserMessageException ex)
        {
            Log.Info($"{name}: interrompido. {ex.Message}");
            Dialogs.Warning(ex.Title, ex.Message);
            return Result.Cancelled;
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            return Result.Cancelled;
        }
        catch (OperationCanceledException)
        {
            return Result.Cancelled;
        }
        catch (Exception ex)
        {
            Log.Error($"{name}: erro inesperado.", ex);
            Dialogs.Error("Erro inesperado", ex.Message, null, Dialogs.OpenFolder("Abrir pasta de logs", Log.Folder));
            return Result.Failed;
        }
    }

    protected abstract Result Run(CommandContext context);
}

/// <summary>Atalhos para o que os comandos mais usam.</summary>
public sealed class CommandContext
{
    public CommandContext(UIApplication application) => Application = application;

    public UIApplication Application { get; }

    public UIDocument UiDocument =>
        Application.ActiveUIDocument ?? throw new UserMessageException("Abra um projeto do Revit antes de usar este comando.");

    public Document Document => UiDocument.Document;

    public View ActiveView => UiDocument.ActiveView ?? throw new UserMessageException("Nenhuma vista está ativa.");

    public IntPtr MainWindowHandle => Application.MainWindowHandle;
}

/// <summary>Interrompe o comando mostrando uma mensagem ao usuário (sem tratar como erro).</summary>
public sealed class UserMessageException : Exception
{
    public UserMessageException(string message, string title = "Não foi possível continuar")
        : base(message) => Title = title;

    public string Title { get; }
}
