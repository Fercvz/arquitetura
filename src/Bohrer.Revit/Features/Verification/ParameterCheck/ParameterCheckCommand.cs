using System.Globalization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Infrastructure.Storage;
using Bohrer.Revit.Shared.Icons;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Verification.ParameterCheck;

[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.Verification, "Parâmetro", IconKeys.ParameterCheck,
    Order = 10,
    ToolTip = "Cria uma vista 3D por parâmetro, só com os elementos em que ele está vazio.",
    Description = "Escolha os parâmetros na lista (PL-MATERIAL, PL-SETOR...). Para cada um, o Bohrer duplica a vista 3D ativa " +
                  "e deixa visíveis só os elementos em que o parâmetro não está preenchido.\n\n" +
                  "As categorias conferidas de cada parâmetro são escolhidas em Configurações. " +
                  "A vista usa filtro: ao preencher o parâmetro, o elemento some dela. Rodar de novo atualiza a vista.",
    Availability = typeof(Active3DViewAvailability))]
public sealed class ParameterCheckCommand : BohrerCommand
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        if (context.ActiveView is not View3D { IsTemplate: false } baseView)
            throw new UserMessageException("Abra uma vista 3D antes de usar o Parâmetro. Ela é a base das vistas de conferência.");
        if (document.IsReadOnly)
            throw new UserMessageException("O arquivo está aberto somente para leitura.");

        var settings = SettingsStore.Load();
        var checkSettings = settings.ParameterCheck;
        var catalog = ParameterCatalog.Find(document, CheckColumns.Categories);
        if (catalog.Count == 0)
            throw new UserMessageException("O modelo não tem parâmetros de projeto ou compartilhados nas categorias conferidas.");

        // A matriz de Configurações diz em quais categorias cada parâmetro é conferido.
        var selection = ModelSettingsStorage.Load(document).ParameterCategories;
        var presence = new ParameterPresence(document, CheckColumns.Categories);
        var parameters = catalog
            .Select(parameter => CheckColumns.Restrict(parameter, selection, presence, document))
            .OfType<CheckableParameter>()
            .ToList();
        if (parameters.Count == 0)
            throw new UserMessageException("Nenhuma categoria está marcada para conferência. Marque em Bohrer > Configurações > Parâmetro.");

        var known = new HashSet<string>(catalog.Select(parameter => parameter.Name), StringComparer.OrdinalIgnoreCase);
        var service = new ParameterCheckService(document, checkSettings, presence);
        var viewModel = new ParameterCheckViewModel(
            parameters,
            checkSettings.LastSelection ?? checkSettings.DefaultParameters,
            checkSettings.DefaultParameters.Where(name => !known.Contains(name)).ToList());

        var window = new ParameterCheckWindow(viewModel);
        WindowOwner.Attach(window, context.MainWindowHandle);
        if (window.ShowDialog() != true)
            return Result.Cancelled;

        var selected = viewModel.SelectedParameters;
        checkSettings.LastSelection = selected.Select(parameter => parameter.Name).ToList();
        SettingsStore.Save(settings);

        var lines = new List<string>();
        var missing = 0;
        var views = 0;
        View3D? firstView = null;

        using (var group = new TransactionGroup(document, "Bohrer: Conferir parâmetros"))
        {
            group.Start();
            foreach (var parameter in selected)
            {
                try
                {
                    var result = service.Apply(baseView, parameter);
                    firstView ??= result.View;
                    missing += result.Missing + (result.RoomsMissing ?? 0);
                    views += result.View is null ? 0 : 1;
                    lines.Add(Describe(result));
                }
                catch (UserMessageException ex)
                {
                    lines.Add($"✗ {parameter.Name}: {ex.Message}");
                }
            }

            group.Assimilate();
        }

        Log.Info("Conferir parâmetros:\n" + string.Join("\n", lines));

        if (firstView is not null)
            context.UiDocument.ActiveView = firstView;

        Dialogs.Summary(
            Dialogs.Count(views, "vista de conferência pronta", "vistas de conferência prontas"),
            missing == 0
                ? "Tudo preenchido."
                : $"{Dialogs.Count(missing, "elemento sem valor", "elementos sem valor")}. Ao preencher, o elemento some da vista.",
            lines);
        return Result.Succeeded;
    }

    private static string Describe(ParameterCheckResult result)
    {
        var line = result.View is { } view
            ? $"✓ {view.Name} ({(result.Created ? "criada" : "atualizada")}): {Missing(result.Missing, "elemento", "elementos")}"
            : $"✓ {result.ParameterName}: só ambientes, sem vista 3D";
        if (result.RoomsMissing is { } rooms)
            line += $"\n    ambientes: {Missing(rooms, "ambiente", "ambientes")} (o Revit não mostra ambientes em vistas 3D)";
        if (result.WithoutParameter.Count > 0)
            line += $"\n    sem o parâmetro (todos contam como vazios): {string.Join(", ", result.WithoutParameter)}";
        return line;
    }

    private static string Missing(int count, string singular, string plural) => count switch
    {
        0 => "tudo preenchido",
        1 => $"1 {singular} sem valor",
        _ => $"{count.ToString("N0", PtBr)} {plural} sem valor",
    };
}
