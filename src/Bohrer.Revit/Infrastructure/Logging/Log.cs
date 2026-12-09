namespace Bohrer.Revit.Infrastructure.Logging;

/// <summary>
/// Log simples em arquivo: %AppData%\Bohrer\logs\bohrer-AAAA-MM-DD.log.
/// Arquivos com mais de 30 dias são apagados. Uma falha no log nunca interrompe o plugin.
/// </summary>
public static class Log
{
    private const int RetentionDays = 30;
    private static readonly object Sync = new();

    public static string Folder => BohrerPaths.Logs;

    public static void Initialize()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var limit = DateTime.Now.AddDays(-RetentionDays);
            foreach (var file in new DirectoryInfo(Folder).GetFiles("bohrer-*.log"))
            {
                if (file.LastWriteTime < limit)
                    file.Delete();
            }
        }
        catch
        {
            // Sem log não é motivo para impedir o plugin de carregar.
        }
    }

    public static void Info(string message) => Write("INFO ", message, null);

    public static void Warn(string message) => Write("AVISO", message, null);

    public static void Error(string message, Exception? exception = null) => Write("ERRO ", message, exception);

    private static void Write(string level, string message, Exception? exception)
    {
        try
        {
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
            if (exception is not null)
                line += Environment.NewLine + exception;

            lock (Sync)
            {
                Directory.CreateDirectory(Folder);
                File.AppendAllText(Path.Combine(Folder, $"bohrer-{DateTime.Now:yyyy-MM-dd}.log"), line + Environment.NewLine);
            }
        }
        catch
        {
            // Ignorado de propósito: o log nunca derruba o plugin.
        }
    }
}
