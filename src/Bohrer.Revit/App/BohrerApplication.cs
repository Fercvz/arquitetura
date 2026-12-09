using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using Bohrer.Revit.Infrastructure;
using Bohrer.Revit.Infrastructure.Logging;

namespace Bohrer.Revit.App;

/// <summary>Ponto de entrada do plugin, registrado no arquivo Bohrer.addin.</summary>
public sealed class BohrerApplication : IExternalApplication
{
    private RibbonBuilder? _ribbon;

    public Result OnStartup(UIControlledApplication application)
    {
        Log.Initialize();
        Log.Info($"Bohrer {BohrerInfo.Version} iniciando no Revit {application.ControlledApplication.VersionNumber}.");

        try
        {
            _ribbon = new RibbonBuilder(application);
            _ribbon.Build(typeof(BohrerApplication).Assembly);
            application.ThemeChanged += OnThemeChanged;
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            Log.Error("Falha ao montar a faixa de opções do Bohrer.", ex);
            TaskDialog.Show("Bohrer", $"Não foi possível carregar o plugin Bohrer.\n\n{ex.Message}\n\nDetalhes em: {Log.Folder}");
            return Result.Failed;
        }
    }

    public Result OnShutdown(UIControlledApplication application)
    {
        application.ThemeChanged -= OnThemeChanged;
        Log.Info("Bohrer finalizado.");
        return Result.Succeeded;
    }

    private void OnThemeChanged(object? sender, ThemeChangedEventArgs e) => _ribbon?.RefreshIcons();
}
