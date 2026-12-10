using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Bohrer.Revit.Infrastructure.Logging;

namespace Bohrer.Revit.Features.Detailing.FinishLayers;

/// <summary>
/// Quinas entre ambientes, depois de criar as camadas de todos. Cada ambiente leva a camada até a quina e para:
/// <list type="bullet">
/// <item>Quina (canto para fora) com uma face em cada ambiente, como a caixa de um shaft com a porta para a varanda e o
/// lado para a sala: as duas camadas param no plano da outra face e falta o quadradinho da quina. Elas avançam até se
/// encontrar e se unem; o rodapé dobra junto.</item>
/// <item>Ponta de parede fora do contorno de qualquer ambiente (entre duas linhas de separação, ou com a linha passando
/// longe dela): as camadas dos dois lados param na ponta. A ponta ganha a camada (reboco, pintura e rodapé dos lados),
/// unida às dos lados.</item>
/// </list>
/// </summary>
internal sealed class LayerCorners
{
    /// <summary>Até onde uma camada avança além da ponta para fechar a quina (10 cm).</summary>
    private static readonly double Reach = M(0.10);

    /// <summary>Ponta a menos que isto (1 mm) de outra camada já está unida a ela.</summary>
    private static readonly double Touch = M(0.001);

    private readonly Document _document;
    private readonly FinishLayerBuilder _builder;
    private readonly FinishRules _rules;

    public LayerCorners(Document document, FinishLayerBuilder builder, FinishRules rules)
    {
        _document = document;
        _builder = builder;
        _rules = rules;
    }

    private static double M(double meters) => meters / 0.3048;

    private static string Cm(double feet) => (feet * 30.48).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

    private static XYZ Flat(XYZ point) => new(point.X, point.Y, 0);

    /// <summary>Camada reta: o lado do ambiente (<c>Normal</c>), a faixa de altura e a opção.</summary>
    private sealed record Layer(Wall Wall, FinishLayerKind Kind, IReadOnlyList<string> Owners, XYZ Normal, double Bottom, double Top, ElementId Option)
    {
        public Line Line => (Line)((LocationCurve)Wall.Location).Curve;

        public XYZ End(int end) => Flat(Line.GetEndPoint(end));

        /// <summary>Para onde a ponta aponta (de dentro da camada para fora).</summary>
        public XYZ Out(int end) => (End(end) - End(1 - end)).Normalize();

        public XYZ Direction => (End(1) - End(0)).Normalize();

        /// <summary>Um ponto da face de trás (a que encosta na parede ou no reboco), na ponta.</summary>
        public XYZ Back(int end) => End(end) - Normal * (Wall.Width / 2);
    }

    /// <summary>Fecha as quinas e reveste as pontas em volta das camadas criadas agora. Exige transação aberta.</summary>
    /// <returns>Linhas para o resumo.</returns>
    public List<string> Close(IReadOnlyCollection<ElementId> seeds, Func<string, Room?> roomOf, RoomFinishResult result)
    {
        var layers = new FilteredElementCollector(_document)
            .OfClass(typeof(Wall))
            .WherePasses(FinishLayerStorage.Filter())
            .Cast<Wall>()
            .Select(ToLayer)
            .OfType<Layer>()
            .ToList();
        var seedIds = seeds.ToHashSet();
        var fromSeeds = layers.Where(layer => seedIds.Contains(layer.Wall.Id)).ToList();
        var used = new HashSet<(long, int)>();

        var corners = OuterCorners(fromSeeds, layers, used);
        var ends = WallEnds(fromSeeds, layers, used);

        var touched = new List<(Wall Wall, int End, XYZ Target)>();
        foreach (var (a, endA, b, endB, corner) in corners)
        {
            var movedA = Move(a.Wall, endA, corner);
            var movedB = Move(b.Wall, endB, corner);
            touched.Add((a.Wall, endA, corner));
            touched.Add((b.Wall, endB, corner));
            Log.Info($"Quina entre ambientes ({a.Kind}): camadas {a.Wall.Id.Value} e {b.Wall.Id.Value} avançam {Cm(movedA)} e {Cm(movedB)} cm e se unem.");
        }

        var created = 0;
        foreach (var end in ends)
            created += CoverEnd(end, roomOf, result, touched);

        if (touched.Count == 0)
            return new List<string>();

        foreach (var (wall, end, _) in touched)
            Allow(wall, end);

        _document.Regenerate();
        ReleaseForeign(touched);

        var lines = new List<string>();
        if (corners.Count > 0)
            lines.Add($"✓ quinas entre ambientes: {Count(corners.Count, "quina fechada", "quinas fechadas")}");
        if (created > 0)
            lines.Add($"✓ pontas de parede sem ambiente: {Count(created, "camada criada", "camadas criadas")} na face da ponta");
        return lines;
    }

    private static string Count(int count, string one, string many) => count == 1 ? $"1 {one}" : $"{count} {many}";

    private static Layer? ToLayer(Wall wall)
    {
        if (FinishLayerStorage.Kind(wall) is not (FinishLayerKind.Plaster or FinishLayerKind.Paint) ||
            wall.Location is not LocationCurve { Curve: Line } || wall.get_BoundingBox(null) is not { } box)
            return null;

        var owners = FinishLayerStorage.Owners(wall);
        if (owners.Count == 0)
            return null;

        return new Layer(wall, FinishLayerStorage.Kind(wall)!.Value, owners, new XYZ(wall.Orientation.X, wall.Orientation.Y, 0).Normalize(),
            box.Min.Z, box.Max.Z, wall.DesignOption?.Id ?? ElementId.InvalidElementId);
    }

    private static bool Partners(Layer a, Layer b) =>
        a.Wall.Id != b.Wall.Id && a.Kind == b.Kind && a.Option == b.Option &&
        Math.Min(a.Top, b.Top) - Math.Max(a.Bottom, b.Bottom) > M(0.01);

    /// <summary>A ponta não encosta em outra camada do mesmo tipo (canto ou emenda já fechados).</summary>
    private static bool Free(Layer layer, int end, List<Layer> layers)
    {
        var point = layer.End(end);
        return !layers.Any(other => Partners(layer, other) && DistanceToSegment(point, other.End(0), other.End(1)) <= Touch);
    }

    /// <summary>
    /// Quinas: duas camadas a 90°, de ambientes vizinhos (ou do mesmo), com as pontas soltas a até 5 cm do encontro
    /// dos eixos e o lado do ambiente de cada uma voltado para onde a outra avança (canto para fora).
    /// </summary>
    private List<(Layer A, int EndA, Layer B, int EndB, XYZ Corner)> OuterCorners(List<Layer> seeds, List<Layer> layers, HashSet<(long, int)> used)
    {
        var found = new List<(Layer, int, Layer, int, XYZ)>();
        foreach (var a in seeds)
        {
            for (var endA = 0; endA < 2; endA++)
            {
                if (used.Contains((a.Wall.Id.Value, endA)) || !Free(a, endA, layers))
                    continue;

                var pa = a.End(endA);
                var ua = a.Out(endA);
                foreach (var b in layers.Where(other => Partners(a, other) && Math.Abs(other.Direction.DotProduct(a.Direction)) < 0.01))
                {
                    var match = -1;
                    XYZ? corner = null;
                    for (var endB = 0; endB < 2 && match < 0; endB++)
                    {
                        var pb = b.End(endB);
                        if (used.Contains((b.Wall.Id.Value, endB)) || pa.DistanceTo(pb) > 2 * Reach)
                            continue;

                        var x = Intersection(pa, a.Direction, pb, b.Direction);
                        if (x is null)
                            continue;

                        var ub = b.Out(endB);
                        var ta = (x - pa).DotProduct(ua);
                        var tb = (x - pb).DotProduct(ub);
                        if (ta < -Touch || ta > Reach || tb < -Touch || tb > Reach || ta + tb < Touch)
                            continue;

                        // O encontro fica a milímetros da quina da parede (pintura de 0,5 cm): testa 1 cm mais para fora.
                        if (a.Normal.DotProduct(ub) < 0.9 || b.Normal.DotProduct(ua) < 0.9 || !Free(b, endB, layers) ||
                            Blocked(x + (ua + ub).Normalize() * M(0.01), a))
                            continue;

                        match = endB;
                        corner = x;
                    }

                    if (match < 0)
                        continue;

                    found.Add((a, endA, b, match, corner!));
                    used.Add((a.Wall.Id.Value, endA));
                    used.Add((b.Wall.Id.Value, match));
                    break;
                }
            }
        }

        return found;
    }

    /// <summary>Ponta de parede com camadas dos dois lados terminando nela e a face da ponta descoberta.</summary>
    private sealed record WallEnd(Wall Host, XYZ Point, XYZ Out, XYZ Across, List<(Layer A, int EndA, Layer B, int EndB)> Pairs);

    private List<WallEnd> WallEnds(List<Layer> seeds, List<Layer> layers, HashSet<(long, int)> used)
    {
        var found = new Dictionary<(long, long), WallEnd>();
        foreach (var a in seeds)
        {
            for (var endA = 0; endA < 2; endA++)
            {
                if (used.Contains((a.Wall.Id.Value, endA)) || !Free(a, endA, layers))
                    continue;

                var pa = a.End(endA);
                var ua = a.Out(endA);
                foreach (var b in layers.Where(other => Partners(a, other) && other.Normal.DotProduct(a.Normal) < -0.99))
                {
                    var endB = Enumerable.Range(0, 2).FirstOrDefault(end => b.Out(end).DotProduct(ua) > 0.99, -1);
                    if (endB < 0 || used.Contains((b.Wall.Id.Value, endB)) || Math.Abs((b.End(endB) - pa).DotProduct(ua)) > Reach ||
                        !Free(b, endB, layers))
                        continue;

                    var thickness = (a.Back(endA) - b.Back(endB)).DotProduct(a.Normal);
                    if (thickness < M(0.04) || thickness > M(0.6))
                        continue;

                    if (HostEnd(a, endA, b, endB) is not { } host || Covered(host.Point, ua, a.Normal, thickness, layers) || Blocked(host.Point + ua * M(0.03), a))
                        continue;

                    var key = (host.Wall.Id.Value, (long)Math.Round(host.Point.X * 1000) * 1_000_003 + (long)Math.Round(host.Point.Y * 1000));
                    if (!found.TryGetValue(key, out var wallEnd))
                        found[key] = wallEnd = new WallEnd(host.Wall, host.Point, ua, a.Normal, new List<(Layer, int, Layer, int)>());
                    if (wallEnd.Pairs.Any(pair => pair.A.Kind == a.Kind))
                        continue;

                    wallEnd.Pairs.Add((a, endA, b, endB));
                    used.Add((a.Wall.Id.Value, endA));
                    used.Add((b.Wall.Id.Value, endB));
                    break;
                }
            }
        }

        return found.Values.ToList();
    }

    /// <summary>
    /// A parede do modelo entre as faces de trás das duas camadas, paralela a elas e terminando onde elas terminam
    /// (até 5 cm): a parede e o ponto da face da ponta, no meio da espessura.
    /// </summary>
    private (Wall Wall, XYZ Point)? HostEnd(Layer a, int endA, Layer b, int endB)
    {
        var backA = a.Back(endA);
        var backB = b.Back(endB);
        var middle = (backA + backB) / 2;
        var ua = a.Out(endA);
        var z = (Math.Max(a.Bottom, b.Bottom) + Math.Min(a.Top, b.Top)) / 2;
        var reach = backA.DistanceTo(backB) / 2 + M(0.1);
        var outline = new Outline(new XYZ(middle.X - reach, middle.Y - reach, z - M(0.5)), new XYZ(middle.X + reach, middle.Y + reach, z + M(0.5)));

        foreach (var wall in new FilteredElementCollector(_document)
                     .OfClass(typeof(Wall))
                     .WherePasses(new BoundingBoxIntersectsFilter(outline))
                     .Cast<Wall>()
                     .Where(wall => wall.WallType.Kind != WallKind.Curtain && !_rules.IsFinishLayer(wall) && !FinishLayerStorage.IsBohrerLayer(wall))
                     .Where(wall => wall.DesignOption is null || wall.DesignOption.Id == a.Option))
        {
            if (wall.Location is not LocationCurve { Curve: Line axis } || Math.Abs(axis.Direction.DotProduct(ua)) < 0.999)
                continue;

            // Cada face de trás na face da parede ou logo à frente (o reboco entre elas, até 4 cm).
            var start = Flat(axis.GetEndPoint(0));
            var gapA = (backA - start).DotProduct(a.Normal) - wall.Width / 2;
            var gapB = (backB - start).DotProduct(b.Normal) - wall.Width / 2;
            if (gapA < -M(0.003) || gapA > M(0.04) || gapB < -M(0.003) || gapB > M(0.04))
                continue;

            var (_, front) = FinishLayerBuilder.AlongExtent(wall, axis, middle, ua, null);
            if (Math.Abs(front) > Reach)
                continue;

            var across = (start - middle).DotProduct(a.Normal);
            return (wall, middle + ua * front + a.Normal * across);
        }

        return null;
    }

    /// <summary>Já há camada na face da ponta (o contorno de algum ambiente passa por ela).</summary>
    private static bool Covered(XYZ point, XYZ outward, XYZ across, double thickness, List<Layer> layers) =>
        layers.Any(layer =>
            Math.Abs(layer.Direction.DotProduct(outward)) < 0.01 &&
            (layer.End(0) - point).DotProduct(outward) is var depth && depth > -M(0.005) && depth < Reach &&
            Math.Min((layer.End(0) - point).DotProduct(across), (layer.End(1) - point).DotProduct(across)) < thickness / 4 &&
            Math.Max((layer.End(0) - point).DotProduct(across), (layer.End(1) - point).DotProduct(across)) > -thickness / 4);

    /// <summary>Parede ou pilar do modelo no ponto (a 1 m da base da camada): a quina ou a ponta não estão livres.</summary>
    private bool Blocked(XYZ point, Layer near)
    {
        var z = near.Bottom + M(1);
        var size = M(0.005);
        var outline = new Outline(new XYZ(point.X - size, point.Y - size, z - size), new XYZ(point.X + size, point.Y + size, z + size));
        return new FilteredElementCollector(_document)
            .WherePasses(new ElementMulticategoryFilter(new[] { BuiltInCategory.OST_Walls, BuiltInCategory.OST_Columns, BuiltInCategory.OST_StructuralColumns }))
            .WhereElementIsNotElementType()
            .WherePasses(new BoundingBoxIntersectsFilter(outline))
            .Where(element => element.DesignOption is null || element.DesignOption.Id == near.Option)
            .Any(element => element switch
            {
                Wall { WallType.Kind: WallKind.Curtain } => false,
                Wall wall when _rules.IsFinishLayer(wall) || FinishLayerStorage.IsBohrerLayer(wall) => false,
                Wall { Location: LocationCurve { Curve: Line axis } } wall => FinishLayerBuilder.Inside(wall, axis, Flat(point)),
                Wall => false,
                _ => true,
            });
    }

    /// <summary>
    /// Cria a camada da face da ponta para cada tipo que os dois lados têm (reboco por baixo, pintura por cima), leva
    /// as camadas dos lados até ela e põe o rodapé se os lados têm. Retorna quantas camadas criou.
    /// </summary>
    private int CoverEnd(WallEnd end, Func<string, Room?> roomOf, RoomFinishResult result, List<(Wall Wall, int End, XYZ Target)> touched)
    {
        var created = 0;
        var depth = 0.0;
        foreach (var (a, endA, b, endB) in end.Pairs.OrderBy(pair => pair.A.Kind == FinishLayerKind.Plaster ? 0 : 1))
        {
            var room = roomOf(a.Owners[0]);
            if (room is null || _document.GetElement(a.Wall.LevelId) is not Level level)
                continue;

            var thickness = a.Wall.Width;
            var axisPoint = end.Point + end.Out * (depth + thickness / 2);
            var atA = axisPoint + end.Across * (a.End(endA) - axisPoint).DotProduct(end.Across);
            var atB = axisPoint + end.Across * (b.End(endB) - axisPoint).DotProduct(end.Across);
            var bottom = Math.Max(a.Bottom, b.Bottom);
            var top = Math.Min(a.Top, b.Top);
            var z = a.Line.GetEndPoint(0).Z;

            Wall? wall = null;
            try
            {
                wall = Wall.Create(_document, Line.CreateBound(new XYZ(atA.X, atA.Y, z), new XYZ(atB.X, atB.Y, z)), a.Wall.GetTypeId(), level.Id,
                    top - bottom, bottom - level.ProjectElevation, false, false);
                wall.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM)?.Set((int)WallLocationLine.WallCenterline);
                wall.get_Parameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING)?.Set(0);
                WallUtils.DisallowWallJoinAtEnd(wall, 0);
                WallUtils.DisallowWallJoinAtEnd(wall, 1);
                _document.Regenerate();
                if (wall.Orientation.DotProduct(end.Out) < 0)
                    wall.Flip();

                _builder.Adopt(wall, room, a.Owners, a.Kind);
                result.Created.Add(wall.Id.Value);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                if (wall is { IsValidObject: true })
                    _document.Delete(wall.Id);
                Log.Warn($"Ponta da parede {end.Host.Id.Value}: camada ({a.Kind}) não criada. {ex.Message}");
                continue;
            }

            Move(a.Wall, endA, atA);
            Move(b.Wall, endB, atB);
            touched.Add((a.Wall, endA, atA));
            touched.Add((b.Wall, endB, atB));
            touched.Add((wall, 0, atA));
            touched.Add((wall, 1, atB));
            depth += thickness;
            created++;

            if ((BaseboardType(a.Wall) ?? BaseboardType(b.Wall)) is { } baseboard)
            {
                _document.Regenerate();
                _builder.CreateBaseboard(wall, baseboard, level, room, a.Owners, result);
            }

            Log.Info($"Ponta da parede {end.Host.Id.Value} ({end.Host.WallType.Name}) fora do contorno dos ambientes: camada {a.Kind} " +
                     $"{wall.Id.Value} de {Cm(atA.DistanceTo(atB))} cm na face da ponta, unida às camadas {a.Wall.Id.Value} e {b.Wall.Id.Value}.");
        }

        return created;
    }

    /// <summary>Tipo do rodapé do Bohrer na camada (nulo se ela não tem).</summary>
    private ElementId? BaseboardType(Wall wall) =>
        new FilteredElementCollector(_document)
            .OfClass(typeof(WallSweep))
            .Cast<WallSweep>()
            .Where(sweep => sweep.GetHostIds().Contains(wall.Id) && FinishLayerStorage.Kind(sweep) == FinishLayerKind.Baseboard)
            .Select(sweep => sweep.GetTypeId())
            .FirstOrDefault();

    /// <summary>Leva a ponta da camada ao ponto (em planta). Retorna quanto ela andou.</summary>
    private static double Move(Wall wall, int end, XYZ target)
    {
        var location = (LocationCurve)wall.Location;
        var line = (Line)location.Curve;
        var current = line.GetEndPoint(end);
        var point = new XYZ(target.X, target.Y, current.Z);
        var moved = Flat(current).DistanceTo(Flat(point));
        if (moved < 1e-6)
            return 0;

        location.Curve = end == 0 ? Line.CreateBound(point, line.GetEndPoint(1)) : Line.CreateBound(line.GetEndPoint(0), point);
        return moved;
    }

    private static void Allow(Wall wall, int end)
    {
        try
        {
            if (wall.IsValidObject && !WallUtils.IsWallJoinAllowedAtEnd(wall, end))
                WallUtils.AllowWallJoinAtEnd(wall, end);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            Log.Warn($"Ponta {end} da camada {wall.Id.Value} não liberada para unir: {ex.Message}");
        }
    }

    /// <summary>
    /// Ponta que o Revit uniu a uma parede do modelo (e não a outra camada): fica solta e volta ao ponto calculado,
    /// para não mexer nas paredes do projeto.
    /// </summary>
    private void ReleaseForeign(List<(Wall Wall, int End, XYZ Target)> touched)
    {
        var released = new List<(Wall, int, XYZ)>();
        foreach (var (wall, end, target) in touched)
        {
            if (!wall.IsValidObject || wall.Location is not LocationCurve location)
                continue;

            try
            {
                var foreign = location.get_ElementsAtJoin(end).Cast<Element>()
                    .FirstOrDefault(element => element.Id != wall.Id && !FinishLayerStorage.IsBohrerLayer(element));
                if (foreign is null)
                    continue;

                WallUtils.DisallowWallJoinAtEnd(wall, end);
                released.Add((wall, end, target));
                Log.Info($"Ponta {end} da camada {wall.Id.Value} unida pelo Revit à {foreign.Category?.Name} {foreign.Id.Value} do modelo: fica solta.");
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
            }
        }

        if (released.Count == 0)
            return;

        _document.Regenerate();
        foreach (var (wall, end, target) in released)
            Move(wall, end, target);
    }

    /// <summary>Encontro, em planta, das retas por <paramref name="p"/> e <paramref name="q"/>. Nulo se paralelas.</summary>
    private static XYZ? Intersection(XYZ p, XYZ dp, XYZ q, XYZ dq)
    {
        var cross = dp.X * dq.Y - dp.Y * dq.X;
        if (Math.Abs(cross) < 0.02)
            return null;

        var t = ((q.X - p.X) * dq.Y - (q.Y - p.Y) * dq.X) / cross;
        return new XYZ(p.X + dp.X * t, p.Y + dp.Y * t, 0);
    }

    private static double DistanceToSegment(XYZ point, XYZ a, XYZ b)
    {
        var ab = b - a;
        var length = ab.DotProduct(ab);
        var t = length < 1e-12 ? 0 : Math.Clamp((point - a).DotProduct(ab) / length, 0, 1);
        return point.DistanceTo(a + ab * t);
    }
}
