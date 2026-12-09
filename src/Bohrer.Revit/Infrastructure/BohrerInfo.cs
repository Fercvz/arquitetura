using System.Reflection;

namespace Bohrer.Revit.Infrastructure;

/// <summary>Versão do plugin.</summary>
internal static class BohrerInfo
{
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var assembly = typeof(BohrerInfo).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "?";

        var metadata = version.IndexOf('+');
        return metadata >= 0 ? version[..metadata] : version;
    }
}

/// <summary>Pastas do Bohrer no perfil do usuário (%AppData%\Bohrer).</summary>
internal static class BohrerPaths
{
    public static string Root { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Bohrer");

    public static string Logs { get; } = Path.Combine(Root, "logs");

    public static string SettingsFile { get; } = Path.Combine(Root, "settings.json");

    public static string Reports { get; } = Path.Combine(Root, "relatorios");
}
