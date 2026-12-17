namespace Bohrer.Revit.Shared.Icons;

/// <summary>Chaves dos ícones desenhados em <see cref="IconLibrary"/>.</summary>
public static class IconKeys
{
    /// <summary>Símbolo do Bohrer (traço, fundo transparente).</summary>
    public const string Logo = "logo";

    /// <summary>Símbolo do Bohrer sobre um quadrado branco (ícone do instalador e do Windows).</summary>
    public const string LogoTile = "logo-tile";

    public const string CreateViews = "create-views";
    public const string IsolateStorey = "isolate-storey";
    public const string IsolateBatch = "isolate-batch";
    public const string RestoreView = "restore-view";
    public const string Report = "report";
    public const string ParameterCheck = "parameter-check";
    public const string HideLinks = "hide-links";
    public const string ShowLinks = "show-links";
    public const string FinishLayers = "finish-layers";
    public const string CeilingTrims = "ceiling-trims";
    public const string Settings = "settings";
    public const string SpotElevation = "spot-elevation";
    public const string Help = "help";

    public static IReadOnlyList<string> All { get; } = new[]
    {
        Logo, LogoTile, CreateViews, IsolateStorey, IsolateBatch, RestoreView, Report, ParameterCheck, HideLinks, ShowLinks, FinishLayers, CeilingTrims, SpotElevation, Settings, Help,
    };
}
