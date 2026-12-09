using System.Diagnostics;
using System.Windows;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Infrastructure.RevitUi;

/// <summary>
/// Mensagens do Bohrer, no visual do plugin: título, uma ou duas linhas e, se houver, detalhes recolhidos.
/// Escreva pouco no texto principal; listas (vistas, ambientes, vínculos) vão em <c>details</c>.
/// </summary>
internal static class Dialogs
{
    private static readonly System.Globalization.CultureInfo PtBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Janela do Revit, dona das mensagens. O <c>BohrerCommand</c> preenche a cada comando.</summary>
    public static IntPtr Owner { get; set; }

    public static void Success(string title, string? message = null, IReadOnlyList<string>? details = null, params MessageAction[] actions) =>
        Show(MessageKind.Success, title, message, details, actions);

    public static void Info(string title, string? message = null, IReadOnlyList<string>? details = null, params MessageAction[] actions) =>
        Show(MessageKind.Info, title, message, details, actions);

    public static void Warning(string title, string? message = null, IReadOnlyList<string>? details = null, params MessageAction[] actions) =>
        Show(MessageKind.Warning, title, message, details, actions);

    public static void Error(string title, string? message = null, IReadOnlyList<string>? details = null, params MessageAction[] actions) =>
        Show(MessageKind.Error, title, message, details, actions);

    /// <summary>
    /// Resultado de uma operação em vários itens (vistas, ambientes). As linhas vão em Detalhes; se alguma começa
    /// com "✗" (falhou) ou "⚠" (aviso), a mensagem vira aviso e diz quantas.
    /// </summary>
    public static void Summary(string title, string? message, IReadOnlyList<string> lines, params MessageAction[] actions)
    {
        var failed = lines.Count(line => line.StartsWith('✗'));
        var warned = lines.Count(line => line.StartsWith('⚠'));
        if (failed == 0 && warned == 0)
        {
            Success(title, message, lines, actions);
            return;
        }

        var problem = failed > 0
            ? $"{Count(failed, "item com problema", "itens com problema")}: veja os detalhes."
            : $"{Count(warned, "aviso", "avisos")}: veja os detalhes.";
        Warning(title, message is null ? problem : $"{message}\n{problem}", lines, actions);
    }

    /// <summary>"1 vista" / "12 vistas", com separador de milhar.</summary>
    public static string Count(int count, string singular, string plural) =>
        count == 1 ? $"1 {singular}" : $"{count.ToString("N0", PtBr)} {plural}";

    /// <summary>Pergunta com dois botões. Retorna verdadeiro para o primeiro (<paramref name="yes"/>).</summary>
    public static bool Confirm(string title, string? message = null, string yes = "Sim", string no = "Não") =>
        Open(new MessageWindow(MessageKind.Question, title, message, null, [], yes, no)) == true;

    /// <summary>Ação que abre uma pasta no Explorer (cria se não existir).</summary>
    public static MessageAction OpenFolder(string label, string folder) => new(label, () =>
    {
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    });

    /// <summary>Ação que abre um arquivo no programa padrão.</summary>
    public static MessageAction OpenFile(string label, string path) =>
        new(label, () => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }));

    private static void Show(MessageKind kind, string title, string? message, IReadOnlyList<string>? details, MessageAction[] actions)
    {
        var window = new MessageWindow(kind, title, message, details, actions, "OK", null);
        Open(window);

        try
        {
            window.ChosenAction?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Error("Ação da mensagem falhou.", ex);
        }
    }

    private static bool? Open(Window window)
    {
        var owner = Owner != IntPtr.Zero ? Owner : Process.GetCurrentProcess().MainWindowHandle;
        if (owner != IntPtr.Zero)
            WindowOwner.Attach(window, owner);
        else
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        return window.ShowDialog();
    }
}
