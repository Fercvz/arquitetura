using System.Globalization;
using Autodesk.Revit.DB;
using Bohrer.Core.Storeys;
using Bohrer.Revit.Infrastructure;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.Settings;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

/// <summary>
/// Planilha com cada elemento visível na vista, o nível vinculado, as cotas, o pavimento calculado e o motivo.
/// Explica por que um elemento continua visível depois do Isolar Pavimento.
/// </summary>
internal static class StoreyReport
{
    private const double MetersPerFoot = 0.3048;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly string[] Header =
    {
        "Id", "Categoria", "Família", "Tipo", "Nível vinculado", "Z mín (m)", "Z máx (m)",
        "Pavimento calculado", "Regra", "Situação",
    };

    public static StoreyReportResult Create(Document document, View3D view, IsolateStoreySettings settings, IReadOnlyList<long> isolatedStoreyIds)
    {
        var analyzer = new StoreyAnalyzer(document, settings);
        var levelNames = analyzer.Levels.ToDictionary(level => level.Id, level => level.Name);
        var offset = DisplayOffset(document);

        var rows = new List<string[]>();
        int ofIsolated = 0, ofOthers = 0, outside = 0;

        foreach (var analysis in analyzer.AnalyzeVisible(document, view))
        {
            if (analysis.SkipReason == SkipReason.NotModelCategory)
                continue;

            string situation;
            if (analysis.Assignment is null)
            {
                situation = "Visível (fora da análise)";
                outside++;
            }
            else if (isolatedStoreyIds.Count == 0)
            {
                situation = "Visível";
            }
            else if (isolatedStoreyIds.Contains(analysis.Assignment.StoreyId))
            {
                situation = "Visível (pavimento isolado)";
                ofIsolated++;
            }
            else
            {
                situation = "Visível (outro pavimento)";
                ofOthers++;
            }

            var element = analysis.Element;
            var type = document.GetElement(element.GetTypeId()) as ElementType;
            rows.Add(new[]
            {
                element.Id.Value.ToString(CultureInfo.InvariantCulture),
                element.Category?.Name ?? string.Empty,
                type?.FamilyName ?? string.Empty,
                type?.Name ?? element.Name,
                analysis.AssociatedLevelId != ElementId.InvalidElementId
                    && levelNames.TryGetValue(analysis.AssociatedLevelId.Value, out var levelName) ? levelName : string.Empty,
                Meters(analysis.MinZ, offset),
                Meters(analysis.MaxZ, offset),
                analysis.Assignment is { } assignment && levelNames.TryGetValue(assignment.StoreyId, out var storeyName) ? storeyName : string.Empty,
                Rule(analysis),
                situation,
            });
        }

        var path = Path.Combine(BohrerPaths.Reports, $"{CsvFile.SafeFileName(view.Name)} - {DateTime.Now:yyyy-MM-dd HHmmss}.csv");
        CsvFile.Write(path, Header, rows);

        var storeys = DescribeStoreys(analyzer.Classifier, offset);
        Log.Info($"Relatório da vista '{view.Name}' gravado em {path}: {rows.Count} elementos. Pavimentos: {storeys.Replace("\n", " | ")}");

        return new StoreyReportResult(path, rows.Count, ofIsolated, ofOthers, outside, storeys);
    }

    private static string Rule(ElementAnalysis analysis)
    {
        var rule = analysis.Assignment?.Reason switch
        {
            AssignmentReason.Geometry => "Posição (cabe entre os pavimentos)",
            AssignmentReason.Association => "Vínculo ao nível",
            AssignmentReason.Base => "Base (sem vínculo)",
            _ => "Fora da análise: " + ElementFilters.Describe(analysis.SkipReason),
        };

        return analysis.Parent is { } parent && analysis.Assignment is not null
            ? $"Segue a família principal {parent.Id.Value} – {rule}"
            : rule;
    }

    private static string Meters(double? feet, double offset) =>
        feet is { } value ? ((value + offset) * MetersPerFoot).ToString("0.000", PtBr) : string.Empty;

    /// <summary>Diferença entre a cota mostrada no Revit (relativa ao ponto base) e a cota interna.</summary>
    private static double DisplayOffset(Document document)
    {
        var level = new FilteredElementCollector(document).OfClass(typeof(Level)).Cast<Level>().FirstOrDefault();
        return level is null ? 0 : level.Elevation - level.ProjectElevation;
    }

    private static string DescribeStoreys(StoreyClassifier classifier, double offset)
    {
        var lines = classifier.Storeys.Select(storey =>
        {
            var elevation = ((storey.Elevation + offset) * MetersPerFoot).ToString("0.00", PtBr);
            var upper = classifier.GetUpperStorey(storey.Id);
            return upper is null
                ? $"{storey.Name} ({elevation} m) e acima"
                : $"{storey.Name} ({elevation} m) até {upper.Name}";
        });
        return string.Join("\n", lines.Reverse());
    }
}

internal sealed record StoreyReportResult(string Path, int Total, int OfIsolatedStorey, int OfOtherStoreys, int OutsideAnalysis, string Storeys);
