using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Bohrer.Core.Finishes;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure.Logging;

namespace Bohrer.Revit.Features.Detailing.FinishLayers;

/// <summary>O que criar num ambiente. Alturas em pés (unidade interna); nulas = acompanham a parede.</summary>
internal sealed record RoomFinishRequest(
    Room Room,
    WallType? Plaster,
    double? PlasterHeight,
    WallType? Paint,
    bool PaintToCeiling,
    double? PaintHeight,
    ElementType? Baseboard);

internal sealed class RoomFinishResult
{
    public int PlasterWalls { get; set; }

    public int PaintWalls { get; set; }

    public int Baseboards { get; set; }

    public int Openings { get; set; }

    public int Removed { get; set; }

    /// <summary>Trechos que não viraram camada (curtos demais ou sem geometria no Revit).</summary>
    public int Skipped { get; set; }

    public List<string> Notes { get; } = new();

    /// <summary>Paredes e rodapés criados (para o log: dá para selecionar no Revit por id).</summary>
    public List<long> Created { get; } = new();
}

/// <summary>
/// Cria as camadas de um ambiente: reboco colado na face da parede, pintura colada no reboco e rodapé (moldura)
/// na base da pintura. As camadas seguem o contorno do ambiente, nascem em cima do piso, param nos vãos de portas
/// e janelas e não delimitam ambientes.
/// </summary>
internal sealed class FinishLayerBuilder
{
    private const double Tolerance = 0.01; // pés (3 mm)

    /// <summary>Menor comprimento ou altura de uma camada (1 cm). Frestas menores não viram parede.</summary>
    private static readonly double MinPiece = M(0.01);

    /// <summary>
    /// Degrau entre faces paralelas que ainda conta como a mesma face (1 cm). Duas paredes encostadas com as faces quase
    /// alinhadas recebem uma camada só, em vez de duas peças que não se juntam (e um vão dividido entre elas).
    /// </summary>
    private static readonly double MaxStep = M(0.01);

    /// <summary>
    /// Ponta de parede que chega na face de outras duas, em linha com elas (até 30 cm): quando o contorno ali é uma linha
    /// de separação, o trecho dela fica sem parede paralela embaixo e a camada passa reto por cima.
    /// </summary>
    private static readonly double MaxWallEnd = M(0.3);

    /// <summary>Até onde um canto pode ser estendido ou aparado no encontro de dois trechos (30 cm).</summary>
    private static readonly double MaxCornerShift = M(0.3);

    /// <summary>Ponta de drywall em linha entre paredes rebocadas que recebe reboco junto (até 15 cm).</summary>
    private static readonly double MaxBridge = M(0.15);

    /// <summary>
    /// Faixa, a partir da face da parede, em que a geometria de uma porta ou janela conta como alizar ou guarnição
    /// (5 cm para dentro da parede, 15 cm para dentro do ambiente). O que está fora (persiana do lado de fora) não conta.
    /// </summary>
    private static readonly (double Behind, double Front) TrimBand = (M(0.05), M(0.15));

    private static double M(double meters) => meters / 0.3048;

    private static string Cm(double feet) => (feet * 30.48).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

    private readonly Document _document;
    private readonly FinishRules _rules;
    private readonly Dictionary<ElementId, List<(List<XYZ> Cut, List<XYZ> Body)>> _insertsByWall = new();
    private readonly Dictionary<ElementId, double> _topUnderBeam = new();
    private readonly List<double> _storeyElevations;

    /// <summary>Numa parede reta criada sem "flip", o lado externo fica à esquerda da linha? Medido na primeira parede.</summary>
    private bool? _exteriorIsLeft;

    /// <summary>Design Option ativa (inválida = Main Model): tudo o que o Bohrer cria vai para ela.</summary>
    private readonly ElementId _activeOption;

    public FinishLayerBuilder(Document document, FinishRules rules)
    {
        _document = document;
        _rules = rules;
        _activeOption = DesignOption.GetActiveDesignOptionId(document);

        var levels = new FilteredElementCollector(document).OfClass(typeof(Level)).Cast<Level>().ToList();
        var storeys = levels.Where(level => level.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY)?.AsInteger() == 1).ToList();
        _storeyElevations = (storeys.Count > 0 ? storeys : levels).Select(level => level.ProjectElevation).OrderBy(z => z).ToList();
    }

    /// <summary>
    /// Apaga as camadas que o Bohrer criou no ambiente, na Design Option ativa (ou no Main, se ele estiver ativo).
    /// Um ambiente do Main pode ter camadas em várias opções: as das outras ficam. Exige transação aberta.
    /// </summary>
    public int Remove(Room room, IReadOnlyDictionary<string, List<ElementId>> layersByRoom)
    {
        if (!layersByRoom.TryGetValue(room.UniqueId, out var ids))
            return 0;

        var existing = ids
            .Distinct()
            .Select(id => _document.GetElement(id))
            .Where(element => element is not null && (element.DesignOption?.Id ?? ElementId.InvalidElementId) == _activeOption)
            .Select(element => element!.Id)
            .ToList();
        if (existing.Count > 0)
            _document.Delete(existing);
        return existing.Count;
    }

    /// <summary>Cria as camadas do ambiente. Exige transação aberta.</summary>
    public RoomFinishResult Build(RoomFinishRequest request)
    {
        var room = request.Room;
        var result = new RoomFinishResult();
        if (room.Level is not { } level)
            throw new UserMessageException("O ambiente não tem nível.");

        var levelZ = level.ProjectElevation;
        var probe = RoomInspector.InteriorPoint(room, levelZ + M(1))
                    ?? throw new UserMessageException("Não encontrei um ponto dentro do ambiente (ele está fechado?).");

        var baseZ = RoomInspector.FloorTop(_document, room, probe, levelZ, OptionOf(room)) ?? levelZ + room.BaseOffset;
        double? ceilingZ = null;
        if (request.Paint is not null && request.PaintToCeiling)
        {
            ceilingZ = RoomInspector.CeilingBottom(_document, room, probe, baseZ, OptionOf(room));
            if (ceilingZ is null)
                result.Notes.Add("sem forro: a pintura segue a altura informada ou a parede");
        }

        // As camadas não passam do pavimento de cima, mesmo que a parede suba mais.
        var ceilingOfStorey = _storeyElevations.Where(z => z > levelZ + M(1)).Cast<double?>().FirstOrDefault() ?? double.MaxValue;
        var baseboardHosts = new List<Wall>();
        var joins = new List<(Wall Wall, XYZ Point)>();

        var loops = RoomInspector.Boundary(room).Where(loop => loop.Count > 0).ToList();
        var areas = loops.Select(loop => SignedArea(loop.Select(segment => segment.GetCurve()))).ToList();
        var outerIndex = areas.Count == 0 ? -1 : areas.IndexOf(areas.OrderByDescending(Math.Abs).First());

        for (var loopIndex = 0; loopIndex < loops.Count; loopIndex++)
        {
            // Contorno externo anti-horário (ou ilha horária, como um pilar solto): o ambiente fica à esquerda.
            var interiorLeft = loopIndex == outerIndex ? areas[loopIndex] > 0 : areas[loopIndex] < 0;
            var segments = loops[loopIndex].ToList();

            // Trechos do contorno com a parede (ou pilar) de cada um. Uma linha de separação sobre várias paredes
            // vira vários trechos, um por parede.
            var edges = WithoutGaps(room, segments.SelectMany(segment => Edges(room, segment, interiorLeft)).ToList(), interiorLeft);
            LogEdges(room, segments.Count, edges);
            if (edges.Count == 0)
                continue;

            var count = edges.Count;
            var inward = edges.Select(edge => InwardNormal(edge.Curve, interiorLeft)).ToList();
            var inLine = edges.Select((edge, i) => InLine(edges[(i + count - 1) % count], inward[(i + count - 1) % count], edge, inward[i])).ToList();

            // Reboco na alvenaria e nos pilares; drywall só pintura, salvo a ponta curta em linha entre paredes rebocadas.
            var plasterRule = PlasterRule.Apply(
                edges.Select((edge, i) => new PlasterEdge(edge.Curve.Length, edge.Host is not null, edge.Host is Wall wall && _rules.IsNoPlaster(wall), inLine[i])).ToList(),
                MaxBridge);

            // Do piso ao topo da parede (ou da viga em cima dela), sem passar do pavimento de cima.
            var spans = edges.Select(edge => HostSpan(edge.Host, baseZ, ceilingOfStorey)).ToList();

            // Profundidade de cada camada, a partir do contorno: "Shift" leva o contorno até a face da parede quando ele
            // é uma linha de separação desenhada no eixo (ou fora da face) da parede.
            var plasterThickness = request.Plaster?.Width ?? 0;
            var paintThickness = request.Paint?.Width ?? 0;
            var plaster = edges.Select((edge, i) => request.Plaster is not null && plasterRule[i] && spans[i] is { } span
                    ? new FaceLayer(edge.Shift, plasterThickness, span.Bottom, Limit(span.Top, span.Bottom, request.PlasterHeight, null))
                    : null)
                .ToList();
            var paint = edges.Select((edge, i) => request.Paint is not null && spans[i] is { } span
                    ? new FaceLayer(edge.Shift + (plaster[i] is not null ? plasterThickness : 0), paintThickness, span.Bottom, Limit(span.Top, span.Bottom, request.PaintHeight, ceilingZ))
                    : null)
                .ToList();

            if (request.Plaster is not null)
            {
                var created = CreateKind(request, FinishLayerKind.Plaster, request.Plaster, edges, inward, plaster, level, result, joins);
                result.PlasterWalls += created.Count;
                if (request.Paint is null)
                    baseboardHosts.AddRange(created.Where(item => item.StartsAtBase).Select(item => item.Wall));
            }

            if (request.Paint is not null)
            {
                var created = CreateKind(request, FinishLayerKind.Paint, request.Paint, edges, inward, paint, level, result, joins);
                result.PaintWalls += created.Count;
                baseboardHosts.AddRange(created.Where(item => item.StartsAtBase).Select(item => item.Wall));
            }
        }

        // Cantos: camadas do mesmo tipo se unem (junção a topo do Revit), sem fresta, e o rodapé dobra o canto junto.
        if (joins.Count > 0)
        {
            _document.Regenerate();
            JoinCorners(joins);
        }

        if (request.Baseboard is not null && baseboardHosts.Count > 0)
        {
            _document.Regenerate();
            EnsureCutByInserts(request.Baseboard, result);
            foreach (var wall in baseboardHosts)
                CreateBaseboard(request, wall, level, result);
        }

        Log.Info($"Ambiente {room.Number}: {result.Created.Count} elementos criados (ids: {string.Join(";", result.Created)}).");
        if (result.Skipped > 0)
            result.Notes.Add(result.Skipped == 1 ? "1 trecho curto demais ignorado" : $"{result.Skipped} trechos curtos demais ignorados");

        return result;
    }

    /// <summary>
    /// Opção cujas paredes valem para o ambiente, além das do Main: a do próprio ambiente ou, para um ambiente do Main,
    /// a opção ativa (onde as camadas dele vão ser criadas). Nula: só o Main.
    /// </summary>
    private ElementId? OptionOf(Room room) =>
        room.DesignOption?.Id ?? (_activeOption == ElementId.InvalidElementId ? null : _activeOption);

    /// <summary>Área com sinal do contorno (positiva quando anti-horário, visto de cima).</summary>
    private static double SignedArea(IEnumerable<Curve> curves)
    {
        var points = curves.SelectMany(curve => curve.Tessellate().Take(curve.Tessellate().Count - 1)).ToList();
        var area = 0.0;
        for (var i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            area += a.X * b.Y - b.X * a.Y;
        }

        return area / 2;
    }

    /// <summary>Topo da camada: o da parede, limitado pelo forro e pela altura informada (a partir do piso).</summary>
    private static double Limit(double hostTop, double bottom, double? height, double? ceiling)
    {
        var top = hostTop;
        if (ceiling is { } ceilingZ && ceilingZ > bottom)
            top = Math.Min(top, ceilingZ);
        else if (height is { } value)
            top = Math.Min(top, bottom + value);
        return top;
    }

    /// <summary>
    /// Trecho do contorno e o elemento que recebe a camada (parede ou pilar). <c>Shift</c>: quanto o trecho anda para
    /// dentro do ambiente até a face da parede (zero quando o trecho já é a face). <c>Missing</c>: por que não tem camada.
    /// </summary>
    private sealed record BoundaryEdge(Curve Curve, Element? Host, double Shift, bool UnderLine, string? Missing);

    /// <summary>
    /// Trechos de um segmento do contorno. Parede (não de acabamento, não cortina) ou pilar: o próprio segmento.
    /// Linha de separação de ambientes: as paredes que estão embaixo dela, um trecho por parede.
    /// </summary>
    private IEnumerable<BoundaryEdge> Edges(Room room, BoundarySegment segment, bool interiorLeft)
    {
        var curve = segment.GetCurve();
        BoundaryEdge[] Without(string reason) => new[] { new BoundaryEdge(curve, null, 0, false, reason) };

        if (curve.Length <= MinPiece)
            return Without("curto");

        return _document.GetElement(segment.ElementId) switch
        {
            null => Without("sem elemento"),
            Wall { WallType.Kind: WallKind.Curtain } => Without("parede cortina"),
            Wall wall when _rules.IsFinishLayer(wall) => Without("parede de acabamento"),
            Wall wall => new[] { new BoundaryEdge(curve, wall, 0, false, null) },
            FamilyInstance instance when instance.Category?.BuiltInCategory is BuiltInCategory.OST_Columns or BuiltInCategory.OST_StructuralColumns
                => new[] { new BoundaryEdge(curve, instance, 0, false, null) },
            CurveElement => WallsUnder(room, curve, InwardNormal(curve, interiorLeft)),
            var other => Without(other.Category?.Name ?? other.GetType().Name),
        };
    }

    /// <summary>
    /// Paredes sob uma linha de separação: retas, paralelas à linha e com a linha dentro da espessura delas (ou a até
    /// 2 cm da face). Vale a parede do Main Model ou da mesma Design Option do ambiente. Se uma parede cobre quase toda a
    /// linha (90%), ela fica com a linha inteira; senão a linha é dividida, um trecho por parede, e o que não tem parede
    /// embaixo fica sem camada.
    /// </summary>
    private List<BoundaryEdge> WallsUnder(Room room, Curve curve, XYZ inward)
    {
        const string missing = "linha de separação sem parede";
        if (curve is not Line line)
            return new List<BoundaryEdge> { new(curve, null, 0, false, "linha de separação curva") };

        var slack = M(0.02);
        var a = line.GetEndPoint(0);
        var b = line.GetEndPoint(1);
        var direction = line.Direction;
        var length = line.Length;
        var levelZ = room.Level?.ProjectElevation ?? a.Z;
        var reach = M(0.5);
        var outline = new Outline(
            new XYZ(Math.Min(a.X, b.X) - reach, Math.Min(a.Y, b.Y) - reach, levelZ + M(0.3)),
            new XYZ(Math.Max(a.X, b.X) + reach, Math.Max(a.Y, b.Y) + reach, levelZ + M(1.5)));
        var roomOption = OptionOf(room);

        // Trecho [S0, S1] da linha coberto por cada parede alinhada; Gap = distância do eixo à linha (a menor ganha).
        var spans = new List<(double S0, double S1, Wall Wall, double Shift, double Gap)>();
        var nearest = double.MaxValue;
        var candidates = new FilteredElementCollector(_document)
            .OfClass(typeof(Wall))
            .WherePasses(new BoundingBoxIntersectsFilter(outline))
            .Cast<Wall>()
            .Where(wall => wall.WallType.Kind != WallKind.Curtain && !_rules.IsFinishLayer(wall) && !FinishLayerStorage.IsBohrerLayer(wall))
            .Where(wall => wall.DesignOption is null || wall.DesignOption.Id == roomOption);

        foreach (var wall in candidates)
        {
            if (wall.Location is not LocationCurve { Curve: Line axis } || Math.Abs(axis.Direction.DotProduct(direction)) < 0.999)
                continue;

            var t0 = (Flat(axis.GetEndPoint(0)) - Flat(a)).DotProduct(direction);
            var t1 = (Flat(axis.GetEndPoint(1)) - Flat(a)).DotProduct(direction);
            var s0 = Math.Max(Math.Min(t0, t1), 0);
            var s1 = Math.Min(Math.Max(t0, t1), length);
            if (s1 - s0 <= MinPiece)
                continue;

            // Eixo da parede em relação à linha, medido para dentro do ambiente.
            var axisOffset = (Flat(axis.GetEndPoint(0)) - Flat(a)).DotProduct(inward);
            var halfWidth = wall.Width / 2;
            nearest = Math.Min(nearest, Math.Max(0, Math.Abs(axisOffset) - halfWidth));
            if (Math.Abs(axisOffset) > halfWidth + slack)
                continue;

            // Face voltada para o ambiente: eixo + meia espessura (para dentro).
            spans.Add((s0, s1, wall, axisOffset + halfWidth, Math.Abs(axisOffset)));
        }

        if (spans.Count == 0)
        {
            Log.Info($"Ambiente {room.Number}: linha de separação de {Cm(length)} cm sem parede embaixo " +
                     (nearest < double.MaxValue ? $"(parede paralela mais perto a {Cm(nearest)} cm da face)." : "(nenhuma parede paralela)."));
            return new List<BoundaryEdge> { new(curve, null, 0, false, missing) };
        }

        // Divide a linha onde começa ou termina uma parede; em cada pedaço fica a parede mais alinhada. Uma parede que
        // cobre quase tudo fica com a linha inteira (a linha costuma passar um pouco do fim da parede); frestas de até
        // 5 cm entre duas paredes não viram buraco na camada.
        var pieces = LineCover.Split(length, spans.Select(span => new LineSpan(span.S0, span.S1, span.Gap)).ToList(), M(0.05));
        if (pieces is [{ Span: < 0 }])
        {
            Log.Info($"Ambiente {room.Number}: linha de separação de {Cm(length)} cm sem parede embaixo " +
                     $"(as paredes alinhadas cobrem só {Cm(spans.Sum(span => span.S1 - span.S0))} cm).");
            return new List<BoundaryEdge> { new(curve, null, 0, false, missing) };
        }

        if (pieces is [var single])
            return new List<BoundaryEdge> { new(curve, spans[single.Span].Wall, spans[single.Span].Shift, true, null) };

        var uncovered = pieces.Where(piece => piece.Span < 0).Sum(piece => piece.Length);
        Log.Info($"Ambiente {room.Number}: linha de separação de {Cm(length)} cm dividida em {pieces.Count} trechos " +
                 $"({pieces.Count(piece => piece.Span >= 0)} com parede embaixo" +
                 (uncovered > 0 ? $", {Cm(uncovered)} cm sem parede)." : ")."));

        return pieces
            .Select(piece => new BoundaryEdge(
                Line.CreateBound(piece.Start <= 0 ? a : a + direction * piece.Start, piece.End >= length ? b : a + direction * piece.End),
                piece.Span < 0 ? null : spans[piece.Span].Wall,
                piece.Span < 0 ? 0 : spans[piece.Span].Shift,
                piece.Span >= 0,
                piece.Span < 0 ? missing : null))
            .ToList();
    }

    /// <summary>
    /// Tira do contorno o trecho sem parede entre duas faces alinhadas, para as duas ficarem vizinhas e receberem uma
    /// camada só: o degrau (até 1 cm) entre faces quase alinhadas e a ponta de uma parede que chega na face, em linha
    /// com ela (até 30 cm, só em linha de separação; com a parede no contorno a ponta já é um trecho com parede). A
    /// ponta só é coberta se houver parede ou pilar logo atrás do trecho; sem nada atrás é um vão e fica sem camada.
    /// </summary>
    private List<BoundaryEdge> WithoutGaps(Room room, List<BoundaryEdge> edges, bool interiorLeft)
    {
        for (var i = 0; edges.Count > 3 && i < edges.Count; i++)
        {
            var gap = edges[i];
            if (gap.Host is not null)
                continue;

            var previous = edges[(i + edges.Count - 1) % edges.Count];
            var next = edges[(i + 1) % edges.Count];
            var step = gap.Curve.Length <= MaxStep * 1.5;
            var wallEnd = !step && gap.Missing is "linha de separação sem parede" or "sem elemento" &&
                          gap.Curve.Length <= MaxWallEnd && gap.Curve is Line line && previous.Curve is Line before &&
                          line.Direction.DotProduct(before.Direction) > 0.9999;
            if (!step && !wallEnd ||
                !InLine(previous, InwardNormal(previous.Curve, interiorLeft), next, InwardNormal(next.Curve, interiorLeft)))
                continue;

            if (wallEnd)
            {
                if (Behind(room, (Line)gap.Curve, InwardNormal(gap.Curve, interiorLeft)) is not { } behind)
                {
                    Log.Info($"Ambiente {room.Number}: trecho de {Cm(gap.Curve.Length)} cm sem parede entre faces alinhadas e sem nada atrás: é um vão, fica sem camada.");
                    continue;
                }

                Log.Info($"Ambiente {room.Number}: trecho de {Cm(gap.Curve.Length)} cm sem parede entre faces alinhadas, com " +
                         $"{behind.Category?.Name ?? behind.GetType().Name} {behind.Id} atrás (ponta de parede): a camada passa por cima.");
            }
            else
            {
                Log.Info($"Ambiente {room.Number}: degrau de {Cm(gap.Curve.Length)} cm entre faces alinhadas ignorado.");
            }

            edges.RemoveAt(i);
            i--;
        }

        return edges;
    }

    /// <summary>
    /// Parede ou pilar logo atrás do meio do trecho (3 cm para fora do ambiente, a 1 m do piso), do Main Model ou da
    /// opção do ambiente. Parede: o ponto tem de cair dentro da espessura dela; pilar: dentro da caixa.
    /// </summary>
    private Element? Behind(Room room, Line gap, XYZ inward)
    {
        var probe = Flat(gap.Evaluate(0.5, true)) - inward * M(0.03);
        var z = (room.Level?.ProjectElevation ?? gap.GetEndPoint(0).Z) + M(1.0);
        var near = M(0.01);
        var outline = new Outline(new XYZ(probe.X - near, probe.Y - near, z - near), new XYZ(probe.X + near, probe.Y + near, z + near));
        var roomOption = OptionOf(room);

        return new FilteredElementCollector(_document)
            .WherePasses(new ElementMulticategoryFilter(new[]
                { BuiltInCategory.OST_Walls, BuiltInCategory.OST_Columns, BuiltInCategory.OST_StructuralColumns }))
            .WhereElementIsNotElementType()
            .WherePasses(new BoundingBoxIntersectsFilter(outline))
            .Where(element => element.DesignOption is null || element.DesignOption.Id == roomOption)
            .FirstOrDefault(element => element switch
            {
                Wall { WallType.Kind: WallKind.Curtain } => false,
                Wall wall when _rules.IsFinishLayer(wall) || FinishLayerStorage.IsBohrerLayer(wall) => false,
                Wall { Location: LocationCurve { Curve: Line axis } } wall => Inside(axis, wall.Width, probe),
                Wall => false,
                _ => true,
            });
    }

    /// <summary>O ponto (em planta) está dentro da faixa da parede: ao longo do eixo e a até meia espessura dele.</summary>
    private static bool Inside(Line axis, double width, XYZ point)
    {
        var start = Flat(axis.GetEndPoint(0));
        var direction = (Flat(axis.GetEndPoint(1)) - start).Normalize();
        var along = (point - start).DotProduct(direction);
        var across = Math.Abs((point - start).DotProduct(XYZ.BasisZ.CrossProduct(direction)));
        return along >= -Tolerance && along <= axis.Length + Tolerance && across <= width / 2 + Tolerance;
    }

    /// <summary>Uma linha no log por contorno: quantos trechos recebem camada e por que os outros não.</summary>
    private static void LogEdges(Room room, int segmentCount, List<BoundaryEdge> edges)
    {
        var reasons = edges
            .Where(edge => edge.Host is null)
            .GroupBy(edge => edge.Missing ?? "?")
            .Select(group => $"{group.Count()} {group.Key}")
            .ToList();

        var underLines = edges.Count(edge => edge.UnderLine);
        Log.Info($"Ambiente {room.Number}: {segmentCount} trechos no contorno" +
                 (edges.Count != segmentCount ? $" ({edges.Count} depois de dividir as linhas)" : string.Empty) +
                 $", {edges.Count(edge => edge.Host is not null)} com parede ou pilar" +
                 (underLines > 0 ? $" ({underLines} sob linha de separação)" : string.Empty) +
                 (reasons.Count > 0 ? $"; sem camada: {string.Join(", ", reasons)}." : "."));
    }

    /// <summary>Normal horizontal que aponta para dentro do ambiente, no meio do trecho.</summary>
    private static XYZ InwardNormal(Curve curve, bool interiorLeft)
    {
        var tangent = curve.ComputeDerivatives(0.5, true).BasisX.Normalize();
        var left = XYZ.BasisZ.CrossProduct(tangent).Normalize();
        return interiorLeft ? left : -left;
    }

    /// <summary>Camada num trecho: começa a <c>In</c> do contorno (para dentro), com a espessura e as alturas dadas.</summary>
    private sealed record FaceLayer(double In, double Thickness, double Bottom, double Top)
    {
        public double Axis => In + Thickness / 2;
    }

    /// <summary>Os dois trechos têm parede e as faces delas estão na mesma reta, no mesmo sentido.</summary>
    private static bool InLine(BoundaryEdge previous, XYZ previousInward, BoundaryEdge edge, XYZ inward)
    {
        if (previous.Host is null || edge.Host is null || previous.Curve is not Line a || edge.Curve is not Line b)
            return false;

        if (a.Direction.DotProduct(b.Direction) < 0.9999)
            return false;

        var faceA = Flat(a.GetEndPoint(0)) + previousInward * previous.Shift;
        var faceB = Flat(b.GetEndPoint(0)) + inward * edge.Shift;
        return Math.Abs((faceB - faceA).DotProduct(inward)) <= MaxStep;
    }

    /// <summary>
    /// Altura do trecho: do piso ao topo da parede ou pilar, sem passar do pavimento de cima. Parede embaixo de uma
    /// viga sobe até a laje (ou o topo da viga): a camada passa na frente da viga.
    /// </summary>
    private (double Bottom, double Top)? HostSpan(Element? host, double baseZ, double storeyTop)
    {
        if (host?.get_BoundingBox(null) is not { } box)
            return null;

        var top = host is Wall wall ? TopUnderBeam(wall, box.Max.Z) : box.Max.Z;
        return (Math.Max(baseZ, box.Min.Z), Math.Min(top, storeyTop));
    }

    /// <summary>
    /// Topo da parede, ou, se há uma viga apoiada nela (paralela, a até 5 cm do topo), a face de baixo da laje sobre a
    /// viga (ou o topo da viga, se não houver laje).
    /// </summary>
    private double TopUnderBeam(Wall wall, double wallTop)
    {
        if (_topUnderBeam.TryGetValue(wall.Id, out var cached))
            return cached;

        var top = wallTop;
        if (wall.Location is LocationCurve { Curve: Line axis })
        {
            var a = axis.GetEndPoint(0);
            var b = axis.GetEndPoint(1);
            var across = XYZ.BasisZ.CrossProduct(axis.Direction).Normalize();
            var reach = wall.Width / 2 + M(0.05);
            Outline Around(double z0, double z1) => new(
                new XYZ(Math.Min(a.X, b.X) - reach, Math.Min(a.Y, b.Y) - reach, z0),
                new XYZ(Math.Max(a.X, b.X) + reach, Math.Max(a.Y, b.Y) + reach, z1));

            var beams = new FilteredElementCollector(_document)
                .OfCategory(BuiltInCategory.OST_StructuralFraming)
                .WhereElementIsNotElementType()
                .WherePasses(new BoundingBoxIntersectsFilter(Around(wallTop - M(0.02), wallTop + M(0.05))))
                .Where(beam => beam.Location is LocationCurve { Curve: Line beamAxis } &&
                               Math.Abs(beamAxis.Direction.DotProduct(axis.Direction)) > 0.98 &&
                               Math.Abs((Flat(beamAxis.GetEndPoint(0)) - Flat(a)).DotProduct(across)) <= reach + M(0.15))
                .Select(beam => beam.get_BoundingBox(null))
                .Where(box => box is not null)
                .ToList();

            if (beams.Count > 0)
            {
                var beamTop = beams.Max(box => box!.Max.Z);
                var slabBottom = new FilteredElementCollector(_document)
                    .OfClass(typeof(Floor))
                    .WherePasses(new BoundingBoxIntersectsFilter(Around(wallTop, beamTop + M(0.05))))
                    .Select(floor => floor.get_BoundingBox(null)?.Min.Z)
                    .Where(z => z is not null && z > wallTop + M(0.01))
                    .DefaultIfEmpty(beamTop)
                    .Min() ?? beamTop;

                top = Math.Max(wallTop, Math.Min(beamTop, slabBottom));
                Log.Info($"Parede {wall.Id.Value} embaixo de viga: camada sobe de {Cm(wallTop)} até {Cm(top)} cm (cota).");
            }
        }

        _topUnderBeam[wall.Id] = top;
        return top;
    }

    /// <summary>
    /// Cria um tipo de camada (reboco ou pintura) num contorno. Trechos em linha, na mesma face e com as mesmas
    /// alturas viram uma camada só, mesmo passando por várias paredes; os vãos são recortados nela. Nos cantos a
    /// camada vai até o encontro com a vizinha.
    /// </summary>
    private List<(Wall Wall, bool StartsAtBase)> CreateKind(
        RoomFinishRequest request, FinishLayerKind kind, WallType type, List<BoundaryEdge> edges, List<XYZ> inward,
        List<FaceLayer?> layers, Level level, RoomFinishResult result, List<(Wall Wall, XYZ Point)> joins)
    {
        var created = new List<(Wall, bool)>();
        var count = edges.Count;
        var axes = edges.Select((edge, i) => layers[i] is { } layer ? OffsetOne(edge.Curve, inward[i], layer.Axis) : null).ToList();

        bool Continues(int a, int b) =>
            layers[a] is { } la && layers[b] is { } lb && axes[a] is Line x && axes[b] is Line y &&
            x.Direction.DotProduct(y.Direction) > 0.9999 &&
            Math.Abs((Flat(y.GetEndPoint(0)) - Flat(x.GetEndPoint(0))).DotProduct(inward[a])) <= MaxStep &&
            Math.Abs(la.Bottom - lb.Bottom) < M(0.01) && Math.Abs(la.Top - lb.Top) < M(0.01);

        // O contorno é fechado: começa num trecho que não continua o anterior.
        var first = Enumerable.Range(0, count).FirstOrDefault(i => !Continues((i + count - 1) % count, i));
        var runs = new List<List<int>>();
        for (var k = 0; k < count; k++)
        {
            var i = (first + k) % count;
            if (layers[i] is null)
                continue;

            if (runs.Count > 0 && runs[^1][^1] == (i + count - 1) % count && Continues(runs[^1][^1], i))
                runs[^1].Add(i);
            else
                runs.Add(new List<int> { i });
        }

        foreach (var run in runs)
        {
            var head = run[0];
            var tail = run[^1];
            var layer = layers[head]! with { Bottom = run.Max(i => layers[i]!.Bottom), Top = run.Min(i => layers[i]!.Top) };
            if (layer.Top - layer.Bottom < MinPiece)
                continue;

            if (axes[head] is not Line headAxis || axes[tail] is not Line tailAxis)
            {
                // Trecho curvo: uma parede só, sem recorte de vãos.
                if (CreateWall(request, kind, type, AtHeight(axes[head]!, level.ProjectElevation), edges[head].Host!, inward[head], level, layer.Bottom, layer.Top, result) is { } curved)
                {
                    created.Add((curved, true));
                    result.Notes.Add("trecho curvo sem recorte de vãos");
                }

                continue;
            }

            // Faces quase alinhadas (degrau de até 1 cm): a camada fica na que avança mais para dentro do ambiente.
            var offsets = run.Select(i => axes[i] is Line axis ? (Flat(axis.GetEndPoint(0)) - Flat(headAxis.GetEndPoint(0))).DotProduct(inward[head]) : 0).ToList();
            var runStart = headAxis.GetEndPoint(0) + inward[head] * offsets.Max();
            var runLine = Line.CreateBound(runStart, runStart + headAxis.Direction * (tailAxis.GetEndPoint(1) - runStart).DotProduct(headAxis.Direction));
            if (offsets.Max() - offsets.Min() > Tolerance)
                Log.Info($"Ambiente {request.Room.Number}: {kind} contínua sobre faces com degrau de {Cm(offsets.Max() - offsets.Min())} cm.");
            var previous = (head + count - 1) % count;
            var next = (tail + 1) % count;
            var (start, joinStart) = Corner(runLine, edges[previous], inward[previous], layers[previous], axes[previous], edges[head].Curve.GetEndPoint(0));
            var (end, joinEnd) = Corner(runLine, edges[next], inward[next], layers[next], axes[next], edges[tail].Curve.GetEndPoint(1));
            start ??= runLine.GetEndPoint(0);
            end ??= runLine.GetEndPoint(1);
            if ((end - start).DotProduct(runLine.Direction) <= MinPiece)
            {
                result.Skipped++;
                continue;
            }

            var pieces = CreateRun(request, kind, type, start, end, layer, run, edges, inward, level, result);
            created.AddRange(pieces.Select(piece => (piece.Wall, piece.StartsAtBase)));

            // Só a parede que chega ao canto se une à vizinha.
            if (joinStart && pieces.FirstOrDefault(piece => piece.FromStart) is { Wall: { } atStart })
                joins.Add((atStart, start));
            if (joinEnd && pieces.FirstOrDefault(piece => piece.ToEnd) is { Wall: { } atEnd })
                joins.Add((atEnd, end));
        }

        return created;
    }

    /// <summary>
    /// Ponta da camada no canto com o trecho vizinho. Vizinho com a mesma camada: o encontro dos eixos das duas, que
    /// se unem (<c>Join</c>). Vizinho com parede mas sem essa camada (drywall, sem reboco): a face da parede vizinha.
    /// Nulo para manter a ponta (vizinho sem parede, em linha ou curvo).
    /// </summary>
    private static (XYZ? Point, bool Join) Corner(Line runLine, BoundaryEdge neighbor, XYZ neighborInward, FaceLayer? neighborLayer, Curve? neighborAxis, XYZ vertex)
    {
        if (neighbor.Host is null || neighbor.Curve is not Line neighborLine)
            return (null, false);

        var join = neighborLayer is not null && neighborAxis is Line;
        var target = join ? (Line)neighborAxis! : (Line)OffsetOne(neighborLine, neighborInward, neighbor.Shift);
        if (Intersection(runLine, target) is not { } corner || Flat(corner).DistanceTo(Flat(vertex)) > MaxCornerShift)
            return (null, false);

        return (new XYZ(corner.X, corner.Y, runLine.GetEndPoint(0).Z), join);
    }

    /// <summary>
    /// Cria as paredes de uma camada reta de <paramref name="start"/> a <paramref name="end"/>, com os vãos das
    /// paredes do trecho recortados. Só um vão da altura toda da camada a separa em duas paredes.
    /// </summary>
    private List<(Wall Wall, bool StartsAtBase, bool FromStart, bool ToEnd)> CreateRun(
        RoomFinishRequest request, FinishLayerKind kind, WallType type, XYZ start, XYZ end, FaceLayer layer, List<int> run,
        List<BoundaryEdge> edges, List<XYZ> inward, Level level, RoomFinishResult result)
    {
        var created = new List<(Wall, bool, bool, bool)>();
        var levelZ = level.ProjectElevation;
        var origin = new XYZ(start.X, start.Y, levelZ);
        var direction = (Flat(end) - Flat(start)).Normalize();
        var length = Flat(end).DistanceTo(Flat(start));
        var host = edges[run[0]].Host!;

        var openings = run
            .Where(i => edges[i].Host is Wall)
            .SelectMany(i => Openings((Wall)edges[i].Host!, edges[i], inward[i], origin, direction))
            .ToList();

        // Sanca ou fechamento na frente da face: a camada não passa por dentro dele, segue na face dele.
        var fronts = WallsInFront(request, run.Select(i => edges[i].Host?.Id).OfType<ElementId>().ToHashSet(), inward[run[0]], origin, direction, length, layer);
        openings.AddRange(fronts.Select(front => front.Rect));

        var area = new LayerRect(0, length, layer.Bottom, layer.Top);
        foreach (var piece in LayerPartition.Split(area, openings, Tolerance, MinPiece))
        {
            var pieceLine = Line.CreateBound(origin + direction * piece.Rect.U0, origin + direction * piece.Rect.U1);
            if (CreateWall(request, kind, type, pieceLine, host, inward[run[0]], level, piece.Rect.V0, piece.Rect.V1, result) is not { } wall)
                continue;

            created.Add((wall, piece.StartsAtBase, piece.Rect.U0 <= Tolerance, piece.Rect.U1 >= length - Tolerance));
            foreach (var hole in piece.Holes)
            {
                try
                {
                    _document.Create.NewOpening(
                        wall,
                        new XYZ(0, 0, hole.V0) + Flat(origin + direction * hole.U0),
                        new XYZ(0, 0, hole.V1) + Flat(origin + direction * hole.U1));
                    result.Openings++;
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    result.Notes.Add("um vão não pôde ser recortado");
                    Log.Warn($"Vão não recortado na camada {wall.Id} ({Cm(hole.Width)} × {Cm(hole.Height)} cm): {ex.Message}");
                }
            }
        }

        foreach (var front in fronts)
        {
            // Drywall não recebe reboco; na pintura, a face da alvenaria na frente já ganhou reboco no passo anterior.
            var wallPlaster = request.Plaster is not null && !_rules.IsNoPlaster(front.Wall);
            if (kind == FinishLayerKind.Plaster && !wallPlaster)
                continue;

            var depth = front.Face + (kind == FinishLayerKind.Paint && wallPlaster ? request.Plaster!.Width : 0) + layer.Thickness / 2;
            var frontLine = Line.CreateBound(
                origin + direction * front.Rect.U0 + inward[run[0]] * depth,
                origin + direction * front.Rect.U1 + inward[run[0]] * depth);
            if (CreateWall(request, kind, type, frontLine, front.Wall, inward[run[0]], level, front.Rect.V0, front.Rect.V1, result) is { } wall)
                created.Add((wall, front.Rect.V0 <= layer.Bottom + Tolerance, false, false));
        }

        return created;
    }

    /// <summary>
    /// Paredes que invadem a camada pela frente: uma sanca ou um fechamento de drywall que não chega ao piso e por
    /// isso não entra no contorno do ambiente (o Revit calcula o contorno numa altura só). Paralelas à camada, com a
    /// face de trás dentro da espessura dela e a da frente além. <c>Rect</c>: o trecho invadido (U, V);
    /// <c>Face</c>: a face da frente, medida do eixo da camada para dentro do ambiente.
    /// </summary>
    private List<(LayerRect Rect, double Face, Wall Wall)> WallsInFront(
        RoomFinishRequest request, ISet<ElementId> hosts, XYZ inward, XYZ origin, XYZ direction, double length, FaceLayer layer)
    {
        var found = new List<(LayerRect, double, Wall)>();
        var end = origin + direction * length;
        var reach = M(0.5);
        var outline = new Outline(
            new XYZ(Math.Min(origin.X, end.X) - reach, Math.Min(origin.Y, end.Y) - reach, layer.Bottom + Tolerance),
            new XYZ(Math.Max(origin.X, end.X) + reach, Math.Max(origin.Y, end.Y) + reach, layer.Top - Tolerance));
        var roomOption = OptionOf(request.Room);
        var half = layer.Thickness / 2;

        var candidates = new FilteredElementCollector(_document)
            .OfClass(typeof(Wall))
            .WherePasses(new BoundingBoxIntersectsFilter(outline))
            .Cast<Wall>()
            .Where(wall => !hosts.Contains(wall.Id) && wall.WallType.Kind != WallKind.Curtain)
            .Where(wall => !_rules.IsFinishLayer(wall) && !FinishLayerStorage.IsBohrerLayer(wall))
            .Where(wall => wall.DesignOption is null || wall.DesignOption.Id == roomOption);

        foreach (var wall in candidates)
        {
            if (wall.Location is not LocationCurve { Curve: Line axis } || Math.Abs(axis.Direction.DotProduct(direction)) < 0.999)
                continue;

            var depth = (Flat(axis.GetEndPoint(0)) - Flat(origin)).DotProduct(inward);
            var halfWidth = wall.Width / 2;
            if (depth - halfWidth >= half - Tolerance || depth + halfWidth <= half + Tolerance)
                continue;

            var t0 = (Flat(axis.GetEndPoint(0)) - Flat(origin)).DotProduct(direction);
            var t1 = (Flat(axis.GetEndPoint(1)) - Flat(origin)).DotProduct(direction);
            var u0 = Math.Max(Math.Min(t0, t1), 0);
            var u1 = Math.Min(Math.Max(t0, t1), length);
            if (u1 - u0 <= MinPiece || wall.get_BoundingBox(null) is not { } box)
                continue;

            var v0 = Math.Max(box.Min.Z, layer.Bottom);
            var v1 = Math.Min(box.Max.Z, layer.Top);
            if (v1 - v0 <= MinPiece)
                continue;

            found.Add((new LayerRect(u0, u1, v0, v1), depth + halfWidth, wall));
            Log.Info($"Parede {wall.Id.Value} na frente da camada (ambiente {request.Room.Number}): camada recortada de " +
                     $"{Cm(v0 - layer.Bottom)} a {Cm(v1 - layer.Bottom)} cm do piso, em {Cm(u1 - u0)} cm, e seguindo na face dela.");
        }

        return found;
    }

    /// <summary>Um trecho deslocado para dentro do ambiente. Arcos viram arcos concêntricos.</summary>
    private static Curve OffsetOne(Curve curve, XYZ inward, double distance)
    {
        if (Math.Abs(distance) < 1e-9)
            return curve;

        if (curve is not Line)
        {
            try
            {
                foreach (var signed in new[] { distance, -distance })
                {
                    var offset = curve.CreateOffset(signed, XYZ.BasisZ);
                    if ((offset.Evaluate(0.5, true) - curve.Evaluate(0.5, true)).DotProduct(inward) > 0)
                        return offset;
                }
            }
            catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or Autodesk.Revit.Exceptions.ArgumentException)
            {
                Log.Info($"Trecho curvo não pôde ser deslocado; usando translação. {ex.Message}");
            }
        }

        return curve.CreateTransformed(Transform.CreateTranslation(inward * distance));
    }

    /// <summary>Encontro, em planta, das retas que passam pelos dois trechos. Nulo se forem (quase) paralelas.</summary>
    private static XYZ? Intersection(Line a, Line b)
    {
        var p = a.GetEndPoint(0);
        var q = b.GetEndPoint(0);
        var da = a.Direction;
        var db = b.Direction;

        var cross = da.X * db.Y - da.Y * db.X;
        if (Math.Abs(cross) < 0.02) // menos de ~1°
            return null;

        var t = ((q.X - p.X) * db.Y - (q.Y - p.Y) * db.X) / cross;
        return new XYZ(p.X + da.X * t, p.Y + da.Y * t, p.Z);
    }

    /// <summary>
    /// Libera a união na ponta de cada camada que chega a um canto com a vizinha do mesmo tipo: o Revit une as duas
    /// (a topo, uma passa e a outra para nela) e o rodapé dobra o canto.
    /// </summary>
    private void JoinCorners(List<(Wall Wall, XYZ Point)> joins)
    {
        foreach (var (wall, point) in joins)
        {
            if (!wall.IsValidObject || wall.Location is not LocationCurve location)
                continue;

            var end = Flat(location.Curve.GetEndPoint(0)).DistanceTo(Flat(point)) <= Flat(location.Curve.GetEndPoint(1)).DistanceTo(Flat(point)) ? 0 : 1;
            try
            {
                WallUtils.AllowWallJoinAtEnd(wall, end);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                Log.Warn($"Canto da camada {wall.Id} não unido: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// O rodapé para nas portas só se o tipo dele for "cortado por inserções". Liga a opção no tipo, se estiver
    /// desligada, e avisa.
    /// </summary>
    private void EnsureCutByInserts(ElementType baseboard, RoomFinishResult result)
    {
        if (baseboard.get_Parameter(BuiltInParameter.WALL_SWEEP_CUT_BY_INSERTS_PARAM) is not { IsReadOnly: false } parameter || parameter.AsInteger() == 1)
            return;

        parameter.Set(1);
        result.Notes.Add($"o tipo de rodapé \"{baseboard.Name}\" passou a ser cortado pelas portas");
        Log.Info($"Tipo de rodapé {baseboard.Name}: 'Cortado por inserções' ligado.");
    }

    /// <summary>
    /// Cria uma parede da camada. Se o Revit não conseguir montar a parede (fresta, geometria degenerada),
    /// apaga o que sobrou, conta como trecho ignorado e segue com o resto do ambiente.
    /// </summary>
    private Wall? CreateWall(
        RoomFinishRequest request, FinishLayerKind kind, WallType type, Curve curve, Element host, XYZ inward, Level level,
        double bottom, double top, RoomFinishResult result)
    {
        Wall? wall = null;
        try
        {
            wall = Wall.Create(_document, curve, type.Id, level.Id, top - bottom, bottom - level.ProjectElevation, false, false);
            wall.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM)?.Set((int)WallLocationLine.WallCenterline);
            wall.get_Parameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING)?.Set(0);

            // Sem união: a camada não altera a parede nem as camadas vizinhas.
            WallUtils.DisallowWallJoinAtEnd(wall, 0);
            WallUtils.DisallowWallJoinAtEnd(wall, 1);

            // Face externa voltada para o ambiente: é nela que o rodapé é colocado.
            if (ExteriorDirection(wall, curve).DotProduct(inward) < 0)
                wall.Flip();

            FinishLayerStorage.Mark(wall, request.Room.UniqueId, kind);
            result.Created.Add(wall.Id.Value);
            CopyRoomParameters(request.Room, wall);
            return wall;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            if (wall is { IsValidObject: true })
                _document.Delete(wall.Id);

            result.Skipped++;
            Log.Warn($"Camada ({kind}) não criada no ambiente {request.Room.Number}: parede {host.Id.Value}, " +
                     $"trecho {Cm(curve.Length)} × {Cm(top - bottom)} cm ({curve.GetType().Name}). {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Lado externo da parede nova. O Revit calcula <c>Orientation</c> pela face, que numa parede recém-criada ainda
    /// não existe (era o erro "Can not get face"): seria preciso regenerar o modelo a cada parede. Como numa parede
    /// reta o lado externo é sempre o mesmo em relação ao sentido da linha, mede uma vez (regenerando) e reaproveita.
    /// </summary>
    private XYZ ExteriorDirection(Wall wall, Curve curve)
    {
        if (curve is Line line && _exteriorIsLeft is { } exteriorIsLeft)
        {
            var left = XYZ.BasisZ.CrossProduct(line.Direction).Normalize();
            return exteriorIsLeft ? left : -left;
        }

        XYZ orientation;
        try
        {
            orientation = wall.Orientation;
        }
        catch (Autodesk.Revit.Exceptions.InvalidOperationException)
        {
            _document.Regenerate();
            orientation = wall.Orientation; // sem face nem depois de regenerar: parede sem geometria (exceção)
        }

        if (curve is Line measured)
            _exteriorIsLeft = orientation.DotProduct(XYZ.BasisZ.CrossProduct(measured.Direction)) > 0;
        return orientation;
    }

    private void CreateBaseboard(RoomFinishRequest request, Wall wall, Level level, RoomFinishResult result) =>
        CreateBaseboard(wall, request.Baseboard!.Id, level, request.Room, new[] { request.Room.UniqueId }, result);

    /// <summary>Rodapé (moldura) na base da face da camada voltada para o ambiente.</summary>
    /// <param name="room">Ambiente de onde vêm os parâmetros copiados.</param>
    /// <param name="owners">Ambientes donos do rodapé (o primeiro é o principal).</param>
    public void CreateBaseboard(Wall wall, ElementId baseboardType, Level level, Room room, IReadOnlyList<string> owners, RoomFinishResult result)
    {
        if (!WallSweep.WallAllowsWallSweep(wall))
            return;

        var info = new WallSweepInfo(WallSweepType.Sweep, false)
        {
            Distance = 0,
            DistanceMeasuredFrom = DistanceMeasuredFrom.Base,
            WallSide = WallSide.Exterior,
        };

        try
        {
            var sweep = WallSweep.Create(wall, baseboardType, info);

            // A posição informada na criação é ignorada pelo Revit: fixa a altura pelo nível da camada.
            var wallBase = wall.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET)?.AsDouble() ?? 0;
            sweep.get_Parameter(BuiltInParameter.WALL_SWEEP_LEVEL_PARAM)?.Set(level.Id);
            sweep.get_Parameter(BuiltInParameter.WALL_SWEEP_OFFSET_PARAM)?.Set(wallBase);

            FinishLayerStorage.Mark(sweep, owners, FinishLayerKind.Baseboard);
            result.Created.Add(sweep.Id.Value);
            CopyRoomParameters(room, sweep);
            result.Baseboards++;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            result.Notes.Add("um rodapé não pôde ser criado");
            Log.Warn($"Rodapé não criado na camada {wall.Id}: {ex.Message}");
        }
    }

    /// <summary>Copia PL-SETOR, PL-APARTAMENTO e PL-AMBIENTE (ou o nome do ambiente) para a camada.</summary>
    private void CopyRoomParameters(Room room, Element target)
    {
        foreach (var name in _rules.CopyParameters)
        {
            var value = room.LookupParameter(name) is { HasValue: true } source
                ? source.StorageType == StorageType.String ? source.AsString() : source.AsValueString()
                : null;
            if (string.IsNullOrEmpty(value) && name.Contains("AMBIENTE", StringComparison.OrdinalIgnoreCase))
                value = room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString();

            if (!string.IsNullOrEmpty(value) && target.LookupParameter(name) is { IsReadOnly: false, StorageType: StorageType.String } parameter)
                parameter.Set(value);
        }
    }

    /// <summary>
    /// Vãos de uma parede do trecho, medidos ao longo da camada (U a partir de <paramref name="origin"/>, V = cota).
    /// Cada vão vai até a borda do alizar ou guarnição da porta ou janela, do lado do ambiente. Parede vista de
    /// topo (a ponta de uma parede que chega) não tem vão nesta face.
    /// </summary>
    private IEnumerable<LayerRect> Openings(Wall wall, BoundaryEdge edge, XYZ inward, XYZ origin, XYZ direction)
    {
        if (wall.Location is not LocationCurve { Curve: Line axis } || Math.Abs(axis.Direction.DotProduct(direction)) < 0.99)
            yield break;

        var face = Flat(edge.Curve.GetEndPoint(0)) + inward * edge.Shift;
        foreach (var (cut, body) in Inserts(wall))
        {
            var trim = body.Where(point =>
            {
                var depth = (Flat(point) - face).DotProduct(inward);
                return depth >= -TrimBand.Behind && depth <= TrimBand.Front;
            });
            yield return ToLayerRect(cut.Concat(trim).ToList(), origin, direction);
        }
    }

    /// <summary>
    /// Portas, janelas e aberturas que recortam a parede: os pontos do recorte (faces que o vão abre na parede) e os
    /// pontos da geometria da própria porta ou janela (batente, alizar, peitoril).
    /// </summary>
    private List<(List<XYZ> Cut, List<XYZ> Body)> Inserts(Wall wall)
    {
        if (_insertsByWall.TryGetValue(wall.Id, out var cached))
            return cached;

        var inserts = wall.FindInserts(true, false, true, false).ToHashSet();
        var points = new Dictionary<ElementId, List<XYZ>>();
        if (inserts.Count > 0 && wall.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine }) is { } geometry)
        {
            foreach (var solid in geometry.OfType<Solid>().Where(solid => solid.Faces.Size > 0))
            {
                foreach (Face face in solid.Faces)
                {
                    foreach (var id in wall.GetGeneratingElementIds(face).Where(inserts.Contains))
                    {
                        if (!points.TryGetValue(id, out var list))
                            points[id] = list = new List<XYZ>();
                        foreach (EdgeArray edges in face.EdgeLoops)
                        {
                            foreach (Edge edge in edges)
                                list.AddRange(edge.Tessellate());
                        }
                    }
                }
            }
        }

        // Só vãos que recortam a parede de fato (um quadro elétrico hospedado não conta).
        var result = points
            .Where(pair => pair.Value.Count > 0)
            .Select(pair => (pair.Value, BodyPoints(_document.GetElement(pair.Key))))
            .ToList();
        _insertsByWall[wall.Id] = result;
        return result;
    }

    /// <summary>Vértices dos sólidos de um elemento (com as famílias aninhadas).</summary>
    private static List<XYZ> BodyPoints(Element? element)
    {
        var points = new List<XYZ>();
        if (element?.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine }) is not { } geometry)
            return points;

        void Collect(GeometryElement items)
        {
            foreach (var item in items)
            {
                switch (item)
                {
                    case Solid { Volume: > 0 } solid:
                        foreach (Edge edge in solid.Edges)
                            points.AddRange(edge.Tessellate());
                        break;
                    case GeometryInstance instance:
                        Collect(instance.GetInstanceGeometry());
                        break;
                }
            }
        }

        Collect(geometry);
        return points;
    }

    private static LayerRect ToLayerRect(List<XYZ> points, XYZ start, XYZ direction)
    {
        var flatStart = Flat(start);
        var along = points.Select(point => (Flat(point) - flatStart).DotProduct(direction)).ToList();
        return new LayerRect(along.Min(), along.Max(), points.Min(point => point.Z), points.Max(point => point.Z));
    }

    private static XYZ Flat(XYZ point) => new(point.X, point.Y, 0);

    private static Curve AtHeight(Curve curve, double z)
    {
        var current = curve.GetEndPoint(0).Z;
        return Math.Abs(current - z) < 1e-9 ? curve : curve.CreateTransformed(Transform.CreateTranslation(new XYZ(0, 0, z - current)));
    }
}
