using System.Globalization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Infrastructure.Storage;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

[Transaction(TransactionMode.ReadOnly)]
[RibbonCommand(PanelIds.Visualization, "Relatório\nda Vista", IconKeys.Report,
    Order = 40,
    ToolTip = "Gera uma planilha com os elementos visíveis na vista 3D ativa e o pavimento de cada um.",
    Description = "Para cada elemento visível: nível vinculado, cotas, pavimento calculado pelo Bohrer e a regra usada. " +
                  "Ajuda a entender por que um elemento continua visível depois do Isolar Pavimento.",
    Availability = typeof(Active3DViewAvailability))]
public sealed class StoreyReportCommand : BohrerCommand
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        if (context.ActiveView is not View3D { IsTemplate: false } view)
            throw new UserMessageException("Abra uma vista 3D antes de gerar o relatório.");

        var record = ViewStateStorage.Get(view, IsolateStoreyService.FeatureKey);
        var report = StoreyReport.Create(document, view, SettingsStore.Load().IsolateStorey, record?.GetStoreyIds() ?? []);

        var message = $"{N(report.Total)} elementos visíveis";
        if (record is not null && report.OfOtherStoreys > 0)
            message += $" · {N(report.OfOtherStoreys)} de outros pavimentos";

        var details = new List<string> { $"Pavimento isolado: {record?.StoreyName ?? "nenhum"}" };
        if (record is not null)
        {
            details.Add($"Do pavimento isolado: {N(report.OfIsolatedStorey)}");
            details.Add($"De outros pavimentos: {N(report.OfOtherStoreys)} (o modelo mudou depois de isolar)");
        }

        details.Add($"Fora da análise: {N(report.OutsideAnalysis)} (vínculos, partes de outros elementos)");
        details.Add(string.Empty);
        details.Add("Pavimentos considerados:");
        details.AddRange(report.Storeys.Split('\n', StringSplitOptions.RemoveEmptyEntries));

        Dialogs.Success(
            "Relatório gerado",
            message,
            details,
            Dialogs.OpenFile("Abrir relatório", report.Path),
            Dialogs.OpenFolder("Abrir pasta", BohrerPaths.Reports));
        return Result.Succeeded;
    }

    private static string N(int value) => value.ToString("N0", PtBr);
}
