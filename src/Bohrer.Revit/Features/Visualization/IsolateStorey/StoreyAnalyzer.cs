using Autodesk.Revit.DB;
using Bohrer.Core.Storeys;
using Bohrer.Revit.Infrastructure;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.Settings;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

/// <summary>
/// Resultado da análise de um elemento da vista. Em famílias aninhadas, <paramref name="Parent"/> é a família principal,
/// e o nível e as cotas são os dela.
/// </summary>
internal sealed record ElementAnalysis(
    Element Element,
    SkipReason SkipReason,
    StoreyAssignment? Assignment,
    ElementId AssociatedLevelId,
    double? MinZ,
    double? MaxZ,
    Element? Parent = null);

/// <summary>
/// Aplica a regra de pavimentos aos elementos do Revit. É a mesma análise usada pelo Isolar Pavimento,
/// pelo isolamento em lote e pelo relatório, para que os três sempre concordem.
/// </summary>
internal sealed class StoreyAnalyzer
{
    private readonly HashSet<BuiltInCategory> _associationOnly;

    public StoreyAnalyzer(Document document, IsolateStoreySettings settings)
    {
        Levels = StoreyQueries.GetLevels(document);
        if (Levels.Count == 0)
            throw new Commands.UserMessageException("O modelo não possui níveis.");

        Classifier = new StoreyClassifier(Levels, new StoreyClassifierOptions
        {
            TopTolerance = LengthUnits.FromCentimeters(settings.TopToleranceCm),
            BottomTolerance = LengthUnits.FromCentimeters(settings.BottomToleranceCm),
        });
        _associationOnly = CategoryNames.Parse(settings.AssociationOnlyCategories, "AssociationOnlyCategories");
        if (Classifier.MergedLevels.Count > 0)
        {
            Log.Info("Pavimentos: níveis colados num pavimento contam como dele: " +
                     string.Join("; ", Classifier.MergedLevels.Select(pair => $"'{pair.Level.Name}' → {pair.Storey.Name}")) + ".");
        }
    }

    public IReadOnlyList<LevelInfo> Levels { get; }

    public StoreyClassifier Classifier { get; }

    public ElementAnalysis Analyze(Element element, View view)
    {
        // A família aninhada compartilhada (requadro de porta, cuba de bancada...) é um elemento à parte no Revit:
        // ocultar a família principal não a oculta. Por isso ela vai para o pavimento da família principal.
        var skip = ElementFilters.GetSkipReason(element, view);
        Element? parent = null;
        if (skip == SkipReason.NestedFamily)
        {
            parent = ElementFilters.GetRootFamily((FamilyInstance)element);
            skip = ElementFilters.GetViewSkipReason(element, view);
        }

        if (skip != SkipReason.None)
            return new ElementAnalysis(element, skip, null, ElementId.InvalidElementId, null, null, parent);

        var source = parent ?? element;
        var levelId = LevelAssociation.Get(source);
        if ((source.get_BoundingBox(null) ?? element.get_BoundingBox(null)) is not { } box)
            return new ElementAnalysis(element, SkipReason.NoGeometry, null, levelId, null, null, parent);

        var info = new ElementInfo(
            element.Id.Value,
            box.Min.Z,
            box.Max.Z,
            levelId == ElementId.InvalidElementId ? null : levelId.Value,
            source.Category is { } category && _associationOnly.Contains(category.BuiltInCategory));

        return new ElementAnalysis(element, SkipReason.None, Classifier.Classify(info), levelId, box.Min.Z, box.Max.Z, parent);
    }

    /// <summary>Analisa todos os elementos visíveis na vista.</summary>
    public IEnumerable<ElementAnalysis> AnalyzeVisible(Document document, View view) =>
        new FilteredElementCollector(document, view.Id)
            .WhereElementIsNotElementType()
            .Select(element => Analyze(element, view));
}
