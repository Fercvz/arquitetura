using Autodesk.Revit.DB;
using Bohrer.Core.Storeys;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

/// <summary>Leitura dos níveis do modelo.</summary>
internal static class StoreyQueries
{
    public static IReadOnlyList<LevelInfo> GetLevels(Document document) =>
        new FilteredElementCollector(document)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .Select(level => new LevelInfo(level.Id.Value, level.Name, level.ProjectElevation, IsBuildingStory(level)))
            .ToList();

    /// <summary>Pavimentos para a janela de escolha, do mais alto para o mais baixo (como num corte).</summary>
    public static IReadOnlyList<StoreyOption> GetOptions(Document document, StoreyClassifier classifier) =>
        classifier.Storeys
            .Reverse()
            .Select(storey => new StoreyOption(storey, ElevationText(document, storey), classifier.GetUpperStorey(storey.Id)))
            .ToList();

    private static bool IsBuildingStory(Level level) =>
        level.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY)?.AsInteger() == 1;

    /// <summary>Elevação como o Revit mostra, nas unidades do projeto.</summary>
    private static string ElevationText(Document document, LevelInfo storey)
    {
        var level = document.GetElement(new ElementId(storey.Id)) as Level;
        var text = level?.get_Parameter(BuiltInParameter.LEVEL_ELEV)?.AsValueString();
        return string.IsNullOrWhiteSpace(text)
            ? $"{storey.Elevation * 0.3048:0.00} m"
            : text;
    }
}
