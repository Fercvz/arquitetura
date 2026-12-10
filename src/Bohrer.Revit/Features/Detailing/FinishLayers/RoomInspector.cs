using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Bohrer.Core.Finishes;
using Bohrer.Core.Storeys;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Infrastructure.Storage;

namespace Bohrer.Revit.Features.Detailing.FinishLayers;

/// <summary>Regras sobre paredes: o que é camada de acabamento, o que cada parede base recebe.</summary>
internal sealed class FinishRules
{
    private readonly double _maxLayerThickness;
    private readonly IReadOnlyList<string> _noPlasterKeywords;
    private readonly Dictionary<string, WallFinishRule> _wallRules = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly ISet<string> _thinBases;

    /// <param name="wallRules">Aba Camadas das Configurações (gravada no modelo): o que cada tipo de parede base recebe.</param>
    /// <param name="wallTypes">
    /// Tipos de parede do modelo: um tipo fino cuja família tem um tipo grosso ("ENCHIMENTO - 2cm" ao lado de
    /// "ENCHIMENTO - 20cm") é parede base, não camada de acabamento.
    /// </param>
    public FinishRules(
        FinishLayerSettings settings, IReadOnlyDictionary<string, WallFinishRule>? wallRules = null, IEnumerable<WallType>? wallTypes = null)
    {
        _maxLayerThickness = LengthUnits.FromCentimeters(settings.MaxLayerThicknessCm);
        _noPlasterKeywords = settings.NoPlasterKeywords;
        CopyParameters = settings.CopyParameters;
        foreach (var (name, rule) in wallRules ?? new Dictionary<string, WallFinishRule>())
            _wallRules[name] = rule;
        _thinBases = WallTypeFamily.ThinBases(
            (wallTypes ?? Enumerable.Empty<WallType>()).Where(type => type.Kind == WallKind.Basic).Select(type => (type.Name, type.Width)),
            _maxLayerThickness);
    }

    public IReadOnlyList<string> CopyParameters { get; }

    /// <summary>Tipos finos tratados como parede base (há o mesmo tipo mais grosso no modelo).</summary>
    public IEnumerable<string> ThinBases => _thinBases.OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase);

    public double MaxLayerThickness => _maxLayerThickness;

    /// <summary>Drywall e afins, pelo nome do tipo (palavras das preferências).</summary>
    public bool IsNoPlaster(Wall wall) => IsNoPlasterName(wall.WallType.Name);

    public bool IsNoPlasterName(string typeName) =>
        _noPlasterKeywords.Any(keyword => typeName.Contains(keyword, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>Regra de um tipo de parede que não foi configurado: tudo, menos reboco no drywall.</summary>
    public WallFinishRule DefaultRule(string typeName) => new() { Plaster = !IsNoPlasterName(typeName) };

    /// <summary>O que a face do elemento recebe: a regra do tipo de parede (aba Camadas) ou o padrão. Pilares: tudo.</summary>
    public WallFinishRule RuleFor(Element? host) => host is Wall wall ? RuleFor(wall.WallType.Name) : WallFinishRule.All;

    public WallFinishRule RuleFor(string typeName) =>
        _wallRules.TryGetValue(typeName, out var rule) ? rule : DefaultRule(typeName);

    /// <summary>
    /// Parede fina de acabamento (reboco, pintura, porcelanato...), que não é drywall nem um tipo fino de parede base
    /// (enchimento de 2 cm).
    /// </summary>
    public bool IsFinishLayer(Wall wall) =>
        wall.WallType.Kind == WallKind.Basic && wall.Width <= _maxLayerThickness + 1e-6 && !IsNoPlaster(wall) &&
        !_thinBases.Contains(wall.WallType.Name);

    /// <summary>Tipo de parede que pode ser camada (fino o bastante e não é tipo fino de parede base).</summary>
    public bool IsLayerType(WallType type) =>
        type.Kind == WallKind.Basic && type.Width <= _maxLayerThickness + 1e-6 && !_thinBases.Contains(type.Name);

    /// <summary>Tipo de parede que pode receber camadas (não é camada de acabamento nem cortina).</summary>
    public bool IsBaseType(WallType type) => type.Kind != WallKind.Curtain && !(IsLayerType(type) && !IsNoPlasterName(type.Name));
}

/// <summary>Consultas de geometria sobre um ambiente: contorno, piso acabado, forro e acabamentos existentes.</summary>
internal static class RoomInspector
{
    private static double M(double meters) => meters / 0.3048;

    public static IList<IList<BoundarySegment>> Boundary(Room room) =>
        room.GetBoundarySegments(new SpatialElementBoundaryOptions
        {
            SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish,
        }) ?? new List<IList<BoundarySegment>>();

    /// <summary>Um ponto dentro do ambiente, na altura informada.</summary>
    public static XYZ? InteriorPoint(Room room, double z)
    {
        if (room.Location is LocationPoint { Point: { } point } && room.IsPointInRoom(new XYZ(point.X, point.Y, z)))
            return new XYZ(point.X, point.Y, z);

        if (room.get_BoundingBox(null) is { } box)
        {
            var center = new XYZ((box.Min.X + box.Max.X) / 2, (box.Min.Y + box.Max.Y) / 2, z);
            if (room.IsPointInRoom(center))
                return center;
        }

        return null;
    }

    /// <summary>
    /// Topo do piso acabado do ambiente (ex.: contrapiso): o piso mais alto sob o ponto interno, perto do nível.
    /// As camadas nascem em cima dele, mesmo que a parede desça até a laje.
    /// </summary>
    public static double? FloorTop(Document document, Room room, XYZ point, double levelZ, ElementId? option)
    {
        var outline = Footprint(room, levelZ - M(0.5), levelZ + M(0.8));
        if (outline is null)
            return null;

        double? best = null;
        var collector = new FilteredElementCollector(document).OfClass(typeof(Floor)).WherePasses(new BoundingBoxIntersectsFilter(outline));
        foreach (var floor in collector.Cast<Floor>().Where(floor => InOption(floor, option)))
        {
            foreach (var z in FaceHeightsAt(floor, HostObjectUtils.GetTopFaces(floor), point, levelZ + M(1)))
            {
                if (z >= levelZ - M(0.3) && z <= levelZ + M(0.6) && (best is null || z > best))
                    best = z;
            }
        }

        return best;
    }

    /// <summary>Face de baixo do forro (Ceiling) sobre o ponto interno; o mais baixo acima de 1,5 m do piso.</summary>
    public static double? CeilingBottom(Document document, Room room, XYZ point, double baseZ, ElementId? option)
    {
        var outline = Footprint(room, baseZ + M(1), baseZ + M(8));
        if (outline is null)
            return null;

        double? best = null;
        var collector = new FilteredElementCollector(document).OfClass(typeof(Ceiling)).WherePasses(new BoundingBoxIntersectsFilter(outline));
        foreach (var ceiling in collector.Cast<Ceiling>().Where(ceiling => InOption(ceiling, option)))
        {
            foreach (var z in FaceHeightsAt(ceiling, HostObjectUtils.GetBottomFaces(ceiling), point, baseZ))
            {
                if (z >= baseZ + M(1.5) && (best is null || z < best))
                    best = z;
            }
        }

        return best;
    }

    /// <summary>
    /// Acabamento feito à mão no ambiente: uma parede fina de acabamento (que não é do Bohrer) no contorno
    /// ou encostada nele. Nulo quando não há.
    /// </summary>
    public static Wall? FindManualFinish(Document document, Room room, IList<IList<BoundarySegment>> loops, FinishRules rules, ElementId? option)
    {
        var segments = loops.SelectMany(loop => loop).ToList();
        foreach (var segment in segments)
        {
            if (document.GetElement(segment.ElementId) is Wall wall && rules.IsFinishLayer(wall) && !FinishLayerStorage.IsBohrerLayer(wall))
                return wall;
        }

        if (room.Level is not { } level || Footprint(room, level.ProjectElevation, level.ProjectElevation + M(2), M(0.3)) is not { } outline)
            return null;

        var tolerance = rules.MaxLayerThickness + M(0.02);
        var curves = segments.Select(segment => segment.GetCurve()).ToList();
        var candidates = new FilteredElementCollector(document)
            .OfClass(typeof(Wall))
            .WherePasses(new BoundingBoxIntersectsFilter(outline))
            .Cast<Wall>()
            .Where(wall => rules.IsFinishLayer(wall) && !FinishLayerStorage.IsBohrerLayer(wall) && InOption(wall, option));

        foreach (var wall in candidates)
        {
            if (wall.Location is not LocationCurve { Curve: { } curve })
                continue;

            var middle = curve.Evaluate(0.5, true);
            foreach (var boundary in curves)
            {
                var z = boundary.GetEndPoint(0).Z;
                var projected = boundary.Project(new XYZ(middle.X, middle.Y, z));
                if (projected is not null && projected.Distance <= tolerance)
                    return wall;
            }
        }

        return null;
    }

    /// <summary>Elemento do Main Model ou da opção dada (as outras opções não contam para o ambiente).</summary>
    public static bool InOption(Element element, ElementId? option) =>
        element.DesignOption is null || element.DesignOption.Id == option;

    private static Outline? Footprint(Room room, double minZ, double maxZ, double margin = 0)
    {
        if (room.get_BoundingBox(null) is not { } box)
            return null;

        return new Outline(
            new XYZ(box.Min.X - margin, box.Min.Y - margin, minZ),
            new XYZ(box.Max.X + margin, box.Max.Y + margin, maxZ));
    }

    /// <summary>Cotas das faces que passam exatamente sobre (ou sob) o ponto, na vertical.</summary>
    private static IEnumerable<double> FaceHeightsAt(Element element, IList<Reference> faces, XYZ point, double probeZ)
    {
        const double horizontalTolerance = 0.005;
        foreach (var reference in faces)
        {
            if (element.GetGeometryObjectFromReference(reference) is not Face face)
                continue;

            var projected = face.Project(new XYZ(point.X, point.Y, probeZ));
            if (projected is null)
                continue;

            var hit = projected.XYZPoint;
            if (Math.Abs(hit.X - point.X) <= horizontalTolerance && Math.Abs(hit.Y - point.Y) <= horizontalTolerance)
                yield return hit.Z;
        }
    }
}
