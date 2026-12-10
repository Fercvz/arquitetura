using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Bohrer.Core.Finishes;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.Storage;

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

    /// <summary>Algum trecho do contorno ficou sem camada porque a parede está oculta na vista ativa.</summary>
    public bool HiddenWalls { get; set; }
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

    /// <summary>Pontas de camadas a até esta distância são o mesmo canto (ou a mesma emenda) e se unem.</summary>
    private static readonly double CornerReach = M(0.02);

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

    /// <summary>Ponto em planta, em cm, para o log.</summary>
    private static string P(XYZ point) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({point.X * 30.48:0.#};{point.Y * 30.48:0.#})");

    /// <summary>
    /// Log: paredes em pé dentro do ambiente que não estão no contorno dele (não delimitam ambiente, estão em outra
    /// opção ou mais baixas que a altura de cálculo).
    /// </summary>
    private void LogInside(Room room, ISet<ElementId> inBoundary)
    {
        if (room.get_BoundingBox(null) is not { } box || room.Level is not { } level)
            return;

        var z = level.ProjectElevation + M(1);
        var roomOption = OptionOf(room);
        var walls = new FilteredElementCollector(_document)
            .OfClass(typeof(Wall))
            .WherePasses(new BoundingBoxIntersectsFilter(new Outline(box.Min, box.Max)))
            .Cast<Wall>()
            .Where(wall => !inBoundary.Contains(wall.Id) && wall.WallType.Kind != WallKind.Curtain)
            .Where(wall => !_rules.IsFinishLayer(wall) && !FinishLayerStorage.IsBohrerLayer(wall))
            .Where(wall => (wall.DesignOption is null || wall.DesignOption.Id == roomOption) && Shown(wall));
        foreach (var wall in walls)
        {
            if (wall.Location is not LocationCurve { Curve: Line axis })
                continue;

            var inside = Enumerable.Range(0, 5)
                .Select(i => axis.Evaluate(i / 4.0, true))
                .Count(point => room.IsPointInRoom(new XYZ(point.X, point.Y, z)));
            if (inside == 0)
                continue;

            var bounding = wall.get_Parameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING)?.AsInteger() == 1;
            var wallBox = wall.get_BoundingBox(null);
            Log.Info($"Ambiente {room.Number}: parede {wall.Id.Value} ({wall.WallType.Name}) dentro do ambiente e fora do contorno " +
                     $"({inside}/5 pontos do eixo dentro; delimita: {(bounding ? "sim" : "não")}; opção {wall.DesignOption?.Name ?? "Main"}; " +
                     $"de {Cm((wallBox?.Min.Z ?? 0) - level.ProjectElevation)} a {Cm((wallBox?.Max.Z ?? 0) - level.ProjectElevation)} cm do nível; " +
                     $"eixo {P(axis.GetEndPoint(0))}>{P(axis.GetEndPoint(1))}, {Cm(wall.Width)} cm).");
        }
    }

    private readonly Document _document;
    private readonly FinishRules _rules;
    private readonly Dictionary<ElementId, List<(List<XYZ> Cut, List<XYZ> Body)>> _insertsByWall = new();
    private readonly List<(ElementId Wall, int End, XYZ Target)> _looseEnds = new();

    /// <summary>Linha calculada de cada camada reta criada (o Revit pode encurtá-la ao criar ou ao unir).</summary>
    private readonly Dictionary<long, Line> _planned = new();
    private readonly Dictionary<ElementId, double> _topUnderBeam = new();
    private readonly List<double> _storeyElevations;

    /// <summary>Numa parede reta criada sem "flip", o lado externo fica à esquerda da linha? Medido na primeira parede.</summary>
    private bool? _exteriorIsLeft;

    /// <summary>Design Option ativa (inválida = Main Model): tudo o que o Bohrer cria vai para ela.</summary>
    private readonly ElementId _activeOption;

    /// <summary>
    /// Paredes e pilares visíveis na vista ativa (nulo = todos). Os ocultos na vista (ocultar elemento, filtro,
    /// categoria, opção de projeto) não recebem camada nem cortam as dos outros.
    /// </summary>
    private readonly ISet<ElementId>? _visible;

    /// <summary>Trechos do contorno cuja parede ou pilar está oculto na vista ativa (ficaram sem camada).</summary>
    public int HiddenEdges { get; private set; }

    public FinishLayerBuilder(Document document, FinishRules rules, ISet<ElementId>? visible = null)
    {
        _document = document;
        _rules = rules;
        _visible = visible;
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
        _looseEnds.Clear();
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
        var hosts = new HashSet<ElementId>();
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
            edges = Relaxed(room, edges, interiorLeft);
            edges = WithInnerWalls(room, edges, interiorLeft);
            LogEdges(room, segments.Count, edges);
            result.HiddenWalls |= edges.Any(edge => edge.Missing == "oculta na vista");
            hosts.UnionWith(edges.Select(edge => edge.Host?.Id).OfType<ElementId>());
            Log.Info($"Ambiente {room.Number}, contorno {loopIndex}: " + string.Join(" | ", edges.Select(edge =>
                $"{(edge.Host is null ? "-" : edge.Host.Id.Value.ToString())}{(edge.UnderLine ? " (linha)" : string.Empty)} " +
                $"{P(edge.Curve.GetEndPoint(0))}>{P(edge.Curve.GetEndPoint(1))}")));
            if (edges.Count == 0)
                continue;

            var count = edges.Count;
            var inward = edges.Select(edge => InwardNormal(edge.Curve, interiorLeft)).ToList();
            var inLine = edges.Select((edge, i) => InLine(edges[(i + count - 1) % count], inward[(i + count - 1) % count], edge, inward[i])).ToList();

            // O que cada parede base recebe vem da aba Camadas das Configurações (padrão: tudo, menos reboco no drywall).
            var receives = edges.Select(edge => _rules.RuleFor(edge.Host)).ToList();
            foreach (var limited in edges.Select((edge, i) => (edge.Host, Rule: receives[i]))
                         .Where(item => item.Host is Wall && !item.Rule.SameAs(WallFinishRule.All))
                         .GroupBy(item => item.Host!.Id)
                         .Select(group => group.First()))
            {
                Log.Info($"Ambiente {room.Number}: parede {limited.Host!.Id.Value} ({((Wall)limited.Host).WallType.Name}) recebe só {limited.Rule}.");
            }

            // Reboco onde o tipo recebe (alvenaria, pilares); a ponta curta sem reboco em linha entre paredes rebocadas
            // também ganha, para a camada seguir reta.
            var plasterRule = PlasterRule.Apply(
                edges.Select((edge, i) => new PlasterEdge(edge.Curve.Length, edge.Host is not null, edge.Host is not null && !receives[i].Plaster, inLine[i])).ToList(),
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
            var paint = edges.Select((edge, i) => request.Paint is not null && receives[i].Paint && spans[i] is { } span
                    ? new FaceLayer(edge.Shift + (plaster[i] is not null ? plasterThickness : 0), paintThickness, span.Bottom, Limit(span.Top, span.Bottom, request.PaintHeight, ceilingZ))
                    : null)
                .ToList();

            // O rodapé vai na camada de fora: a pintura ou, onde a parede não recebe pintura, o reboco.
            var withBaseboard = request.Baseboard is not null;
            var plasterBaseboard = edges.Select((_, i) => withBaseboard && receives[i].Baseboard && paint[i] is null).ToList();
            var paintBaseboard = edges.Select((_, i) => withBaseboard && receives[i].Baseboard).ToList();

            if (request.Plaster is not null)
            {
                var created = CreateKind(request, FinishLayerKind.Plaster, request.Plaster, edges, inward, plaster, plasterBaseboard, level, result, joins);
                result.PlasterWalls += created.Count;
                baseboardHosts.AddRange(created.Where(item => item.StartsAtBase && item.Baseboard).Select(item => item.Wall));
            }

            if (request.Paint is not null)
            {
                var created = CreateKind(request, FinishLayerKind.Paint, request.Paint, edges, inward, paint, paintBaseboard, level, result, joins);
                result.PaintWalls += created.Count;
                baseboardHosts.AddRange(created.Where(item => item.StartsAtBase && item.Baseboard).Select(item => item.Wall));
            }
        }

        // Cantos: camadas do mesmo tipo se unem (junção a topo do Revit), sem fresta, e o rodapé dobra o canto junto.
        _document.Regenerate();
        CloseCorners(result, joins);

        if (request.Baseboard is not null && baseboardHosts.Count > 0)
        {
            _document.Regenerate();
            EnsureCutByInserts(request.Baseboard, result);
            foreach (var wall in baseboardHosts)
                CreateBaseboard(request, wall, level, result);
        }

        Log.Info($"Ambiente {room.Number}: {result.Created.Count} elementos criados (ids: {string.Join(";", result.Created)}).");
        LogInside(room, hosts);
        Log.Info($"Ambiente {room.Number}, camadas: " + string.Join(" | ", result.Created
            .Select(id => _document.GetElement(new ElementId(id)))
            .OfType<Wall>()
            .Where(wall => wall.Location is LocationCurve { Curve: Line })
            .Select(wall => $"{wall.Id.Value} {FinishLayerStorage.Kind(wall)} {P(((LocationCurve)wall.Location).Curve.GetEndPoint(0))}>{P(((LocationCurve)wall.Location).Curve.GetEndPoint(1))}")));
        if (result.Skipped > 0)
            result.Notes.Add(result.Skipped == 1 ? "1 trecho curto demais ignorado" : $"{result.Skipped} trechos curtos demais ignorados");

        return result;
    }

    /// <summary>
    /// Opção cujas paredes valem para o ambiente, além das do Main: a do próprio ambiente ou, para um ambiente do Main,
    /// a opção ativa (onde as camadas dele vão ser criadas). Nula: só o Main.
    /// </summary>
    /// <summary>A parede ou o pilar aparece na vista ativa?</summary>
    private bool Shown(Element element) => _visible is null || _visible.Contains(element.Id);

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
        BoundaryEdge[] Hidden()
        {
            HiddenEdges++;
            return Without("oculta na vista");
        }

        if (curve.Length <= MinPiece)
            return Without("curto");

        return _document.GetElement(segment.ElementId) switch
        {
            null => Without("sem elemento"),
            Wall { WallType.Kind: WallKind.Curtain } => Without("parede cortina"),
            Wall wall when _rules.IsFinishLayer(wall) => Without("parede de acabamento"),
            Wall wall when !Shown(wall) => Hidden(),
            FamilyInstance instance when !Shown(instance) && instance.Category?.BuiltInCategory is BuiltInCategory.OST_Columns or BuiltInCategory.OST_StructuralColumns
                => Hidden(),
            Wall wall => new[] { new BoundaryEdge(curve, wall, 0, false, null) },
            FamilyInstance instance when instance.Category?.BuiltInCategory is BuiltInCategory.OST_Columns or BuiltInCategory.OST_StructuralColumns
                => new[] { new BoundaryEdge(curve, instance, 0, false, null) },
            CurveElement => WallsUnder(room, curve, InwardNormal(curve, interiorLeft)),
            var other => Without(other.Category?.Name ?? other.GetType().Name),
        };
    }

    /// <summary>
    /// Segunda procura, depois de emendar as frestas entre faces alinhadas, nos trechos que continuam sem parede:
    /// <list type="bullet">
    /// <item>linha de separação até 5 cm fora da face (desenhada no alinhamento de um corredor, a 4 cm do drywall);</item>
    /// <item>trecho sem elemento (o Revit às vezes devolve assim o pedacinho de face no canto de uma caixa, onde a linha
    /// de separação encosta na parede): procura a parede embaixo, como numa linha de separação.</item>
    /// </list>
    /// </summary>
    private List<BoundaryEdge> Relaxed(Room room, List<BoundaryEdge> edges, bool interiorLeft) =>
        edges.SelectMany(edge =>
        {
            if (edge is not { Host: null, Curve: Line line, Missing: "linha de separação sem parede" or "sem elemento" } || line.Length <= MinPiece)
                return new[] { edge };

            var what = edge.Missing == "sem elemento" ? "trecho sem elemento" : "linha de separação (2ª procura, até 5 cm)";
            var found = WallsUnder(room, line, InwardNormal(line, interiorLeft), what, M(0.05));
            return found.Any(piece => piece.Host is not null)
                ? found.Select(piece => piece.Host is null ? piece with { Missing = edge.Missing } : piece).ToArray()
                : new[] { edge };
        }).ToList();

    /// <summary>
    /// Paredes sob uma linha de separação: retas, paralelas à linha e com a linha dentro da espessura delas (ou a até
    /// 2 cm da face). Também a ponta de uma parede que chega de frente na linha (a face da ponta é a face do ambiente,
    /// ex.: o canto em L de dois drywalls, em que a ponta de um fica em linha com a face do outro). Vale a parede do Main
    /// Model ou da mesma Design Option do ambiente. Se uma parede cobre quase toda a linha (90%), ela fica com a linha
    /// inteira; senão a linha é dividida, um trecho por parede, e o que não tem parede embaixo fica sem camada.
    /// </summary>
    private List<BoundaryEdge> WallsUnder(Room room, Curve curve, XYZ inward, string what = "linha de separação", double? slackFeet = null)
    {
        const string missing = "linha de separação sem parede";
        if (curve is not Line line)
            return new List<BoundaryEdge> { new(curve, null, 0, false, "linha de separação curva") };

        // Até 2 cm da face; a segunda procura (Relaxed) aceita até 5 cm.
        var slack = slackFeet ?? M(0.02);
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
        // Pontas de parede perdem para as paredes paralelas onde as duas cobrem a linha.
        var spans = new List<(double S0, double S1, Wall Wall, double Shift, double Gap)>();
        var ends = new HashSet<int>();
        var nearest = double.MaxValue;
        var candidates = new FilteredElementCollector(_document)
            .OfClass(typeof(Wall))
            .WherePasses(new BoundingBoxIntersectsFilter(outline))
            .Cast<Wall>()
            .Where(wall => wall.WallType.Kind != WallKind.Curtain && !_rules.IsFinishLayer(wall) && !FinishLayerStorage.IsBohrerLayer(wall))
            .Where(wall => wall.DesignOption is null || wall.DesignOption.Id == roomOption);
        var hiddenUnder = false;
        var missedEnds = new List<(Wall Wall, Line Axis)>();

        foreach (var wall in candidates)
        {
            if (wall.Location is not LocationCurve { Curve: Line axis })
                continue;

            if (Math.Abs(axis.Direction.DotProduct(direction)) < 0.001)
            {
                if (!Shown(wall))
                    continue;

                if (EndUnder(wall, axis, a, direction, inward, length, slack) is { } end)
                {
                    ends.Add(spans.Count);
                    spans.Add(end);
                }
                else
                {
                    missedEnds.Add((wall, axis));
                }

                continue;
            }

            if (Math.Abs(axis.Direction.DotProduct(direction)) < 0.999)
                continue;

            // Trecho ocupado pela face voltada para o ambiente, com as uniões nas pontas: o eixo pode parar antes da
            // geometria (parede unida a outra em linha ou em T) e deixaria uma fresta falsa entre duas paredes.
            var (t0, t1) = AlongExtent(wall, axis, a, direction, inward);
            var s0 = Math.Max(t0, 0);
            var s1 = Math.Min(t1, length);
            if (s1 - s0 <= MinPiece)
                continue;

            // Eixo da parede em relação à linha, medido para dentro do ambiente.
            var axisOffset = (Flat(axis.GetEndPoint(0)) - Flat(a)).DotProduct(inward);
            var halfWidth = wall.Width / 2;
            nearest = Math.Min(nearest, Math.Max(0, Math.Abs(axisOffset) - halfWidth));
            if (Math.Abs(axisOffset) > halfWidth + slack)
                continue;

            // Parede oculta na vista ativa: não recebe camada (o trecho fica sem parede).
            if (!Shown(wall))
            {
                hiddenUnder = true;
                continue;
            }

            // Face voltada para o ambiente: eixo + meia espessura (para dentro).
            spans.Add((s0, s1, wall, axisOffset + halfWidth, Math.Abs(axisOffset)));
        }

        if (spans.Count == 0 && hiddenUnder)
        {
            HiddenEdges++;
            return new List<BoundaryEdge> { new(curve, null, 0, false, "oculta na vista") };
        }

        if (spans.Count == 0)
        {
            Log.Info($"Ambiente {room.Number}: {what} de {Cm(length)} cm sem parede embaixo " +
                     (nearest < double.MaxValue ? $"(parede paralela mais perto a {Cm(nearest)} cm da face)." : "(nenhuma parede paralela).") +
                     (missedEnds.Count > 0 ? " " + Explain(spans, ends, missedEnds, a, direction, inward, length, slack) : string.Empty));
            return new List<BoundaryEdge> { new(curve, null, 0, false, missing) };
        }

        // Divide a linha onde começa ou termina uma parede; em cada pedaço fica a parede mais alinhada. Uma parede que
        // cobre quase tudo fica com a linha inteira (a linha costuma passar um pouco do fim da parede); frestas de até
        // 5 cm entre duas paredes não viram buraco na camada.
        var pieces = LineCover.Split(length, spans.Select(span => new LineSpan(span.S0, span.S1, span.Gap)).ToList(), M(0.05));
        if (pieces is [{ Span: < 0 }])
        {
            Log.Info($"Ambiente {room.Number}: {what} de {Cm(length)} cm sem parede embaixo " +
                     $"(as paredes alinhadas cobrem só {Cm(spans.Sum(span => span.S1 - span.S0))} cm). " +
                     Explain(spans, ends, missedEnds, a, direction, inward, length, slack));
            return new List<BoundaryEdge> { new(curve, null, 0, false, missing) };
        }

        // A ponta de parede fica só na espessura dela: a sobra da linha além da quina não vira camada solta para fora
        // da parede (ela ficaria desalinhada com a face do lado).
        pieces = pieces.SelectMany(piece => ends.Contains(piece.Span) ? Clamp(piece, spans[piece.Span].S0, spans[piece.Span].S1) : new[] { piece }).ToList();

        foreach (var end in pieces.Where(piece => ends.Contains(piece.Span)))
        {
            Log.Info($"Ambiente {room.Number}: ponta da parede {spans[end.Span].Wall.Id.Value} ({spans[end.Span].Wall.WallType.Name}) " +
                     $"sob a linha de separação, em {Cm(end.Length)} cm: recebe camada.");
        }

        if (pieces is [var single])
            return new List<BoundaryEdge> { new(curve, spans[single.Span].Wall, spans[single.Span].Shift, true, null) };

        var uncovered = pieces.Where(piece => piece.Span < 0).Sum(piece => piece.Length);
        Log.Info($"Ambiente {room.Number}: {what} de {Cm(length)} cm dividida em {pieces.Count} trechos " +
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
    /// Para o log, quando um trecho fica sem camada: o que cada parede cobre da linha (em cm, a partir do início) e as
    /// pontas de parede perpendicular perto da linha que não valeram (quanto passam da linha ou param antes dela).
    /// </summary>
    private static string Explain(
        List<(double S0, double S1, Wall Wall, double Shift, double Gap)> spans, ISet<int> ends, List<(Wall Wall, Line Axis)> missedEnds,
        XYZ origin, XYZ direction, XYZ inward, double length, double slack)
    {
        var parts = spans.Select((span, index) => ends.Contains(index)
            ? $"ponta de {span.Wall.Id.Value} de {Cm(span.S0)} a {Cm(span.S1)}"
            : $"{span.Wall.Id.Value} de {Cm(span.S0)} a {Cm(span.S1)}, eixo a {Cm(span.Gap)} da linha").ToList();

        foreach (var (wall, axis) in missedEnds)
        {
            var center = (Flat(axis.GetEndPoint(0)) - Flat(origin)).DotProduct(direction);
            if (center < -wall.Width / 2 || center > length + wall.Width / 2)
                continue;

            var (back, front) = AlongExtent(wall, axis, origin, inward, null);
            parts.Add(front > slack
                ? $"ponta de {wall.Id.Value} não vale: passa {Cm(front)} da linha para dentro do ambiente"
                : $"ponta de {wall.Id.Value} não vale: para a {Cm(-front)} da linha (de {Cm(-front)} a {Cm(-back)} atrás dela)");
        }

        return parts.Count == 0 ? string.Empty : "Embaixo: " + string.Join("; ", parts) + ".";
    }

    /// <summary>O pedaço dentro de [<paramref name="s0"/>, <paramref name="s1"/>]; as sobras (acima de 1 cm) ficam sem parede.</summary>
    private static IEnumerable<LinePiece> Clamp(LinePiece piece, double s0, double s1)
    {
        var start = Math.Max(piece.Start, s0);
        var end = Math.Min(piece.End, s1);
        if (end - start <= MinPiece)
        {
            yield return piece;
            yield break;
        }

        if (start - piece.Start > MinPiece)
            yield return new LinePiece(piece.Start, start, -1);
        yield return new LinePiece(start - piece.Start > MinPiece ? start : piece.Start, piece.End - end > MinPiece ? end : piece.End, piece.Span);
        if (piece.End - end > MinPiece)
            yield return new LinePiece(end, piece.End, -1);
    }

    /// <summary>
    /// Ponta de uma parede perpendicular à linha que chega nela por trás (fora do ambiente), com a face da ponta na
    /// linha (até <paramref name="slack"/>): cobre a largura da parede. Conta a geometria com as uniões, que levam a
    /// ponta até o canto. Nulo se a parede não chega na linha ou passa dela.
    /// </summary>
    private static (double S0, double S1, Wall Wall, double Shift, double Gap)? EndUnder(
        Wall wall, Line axis, XYZ origin, XYZ direction, XYZ inward, double length, double slack)
    {
        // Ao longo da parede (= para dentro do ambiente): a ponta da frente tem de estar na linha e o resto atrás dela.
        var (back, front) = AlongExtent(wall, axis, origin, inward, null);
        if (Math.Abs(front) > slack || front - back <= MinPiece)
            return null;

        var center = (Flat(axis.GetEndPoint(0)) - Flat(origin)).DotProduct(direction);
        var s0 = Math.Max(center - wall.Width / 2, 0);
        var s1 = Math.Min(center + wall.Width / 2, length);
        if (s1 - s0 <= MinPiece)
            return null;

        return (s0, s1, wall, front, EndRank + Math.Abs(front));
    }

    /// <summary>
    /// Paredes em pé dentro do ambiente que o Revit deixou fora do contorno, encostadas num trecho dele. Vale a parede
    /// do Main Model ou da opção do ambiente.
    /// <list type="bullet">
    /// <item>A 90° do trecho, terminando solta dentro do ambiente (a divisória entre o vaso e o box num banheiro
    /// desenhado com linhas de separação): o trecho é dividido nas faces dela, e as duas faces e a ponta entram no
    /// contorno. A camada para onde ela começa e a contorna.</item>
    /// <item>Paralela, colada na face e do piso ao forro (um drywall de revestimento na frente da alvenaria): a face
    /// dela passa a ser a face do ambiente. As camadas das paredes do lado param nela; se ela não cobre o trecho
    /// inteiro, as pontas dela também recebem camada.</item>
    /// </list>
    /// </summary>
    private List<BoundaryEdge> WithInnerWalls(Room room, List<BoundaryEdge> edges, bool interiorLeft)
    {
        if (room.Level is not { } level || room.get_BoundingBox(null) is not { } box)
            return edges;

        var levelZ = level.ProjectElevation;
        var z = levelZ + M(1);
        var slack = M(0.02);
        var roomOption = OptionOf(room);
        var hosts = edges.Select(edge => edge.Host?.Id).OfType<ElementId>().ToHashSet();
        var walls = new FilteredElementCollector(_document)
            .OfClass(typeof(Wall))
            .WherePasses(new BoundingBoxIntersectsFilter(new Outline(box.Min, box.Max)))
            .Cast<Wall>()
            .Where(wall => !hosts.Contains(wall.Id) && wall.WallType.Kind != WallKind.Curtain && Shown(wall))
            .Where(wall => !_rules.IsFinishLayer(wall) && !FinishLayerStorage.IsBohrerLayer(wall))
            .Where(wall => wall.DesignOption is null || wall.DesignOption.Id == roomOption)
            .ToList();

        bool InRoom(XYZ point) => room.IsPointInRoom(new XYZ(point.X, point.Y, z));

        foreach (var wall in walls)
        {
            if (wall.Location is not LocationCurve { Curve: Line axis })
                continue;

            for (var i = 0; i < edges.Count; i++)
            {
                if (edges[i] is not { Curve: Line line } edge)
                    continue;

                var dot = Math.Abs(axis.Direction.DotProduct(line.Direction));
                var perpendicular = dot <= 0.001;
                if (!perpendicular && dot < 0.999)
                    continue;

                var a = line.GetEndPoint(0);
                var direction = line.Direction;
                var inward = InwardNormal(line, interiorLeft);
                XYZ At(double along, double depth) => a + direction * along + inward * depth;
                double s0, s1, front;

                if (perpendicular)
                {
                    // Ao longo da parede (= para dentro do ambiente, a partir do trecho): começa na face do trecho (ou
                    // atrás dela) e entra no ambiente, com a ponta solta nele (não divide o ambiente em dois).
                    (var back, front) = AlongExtent(wall, axis, a, inward, null);
                    if (back > edge.Shift + slack || front <= edge.Shift + MinPiece)
                        continue;

                    var center = (Flat(axis.GetEndPoint(0)) - Flat(a)).DotProduct(direction);
                    s0 = center - wall.Width / 2;
                    s1 = center + wall.Width / 2;
                    if (s0 < -slack || s1 > line.Length + slack ||
                        !InRoom(At(center, (edge.Shift + front) / 2)) || !InRoom(At(center, front + M(0.05))))
                        continue;
                }
                else
                {
                    // Colada na face (a de trás até 2 cm dela), do piso (até 30 cm acima do nível) a pelo menos 2,10 m.
                    // Mais baixa, é uma sanca ou bancada: a camada é recortada nela (WallsInFront).
                    if (wall.get_BoundingBox(null) is not { } wallBox || wallBox.Min.Z > levelZ + M(0.3) || wallBox.Max.Z < levelZ + M(2.1))
                        continue;

                    var axisOffset = (Flat(axis.GetEndPoint(0)) - Flat(a)).DotProduct(inward);
                    front = axisOffset + wall.Width / 2;
                    if (Math.Abs(axisOffset - wall.Width / 2 - edge.Shift) > slack || front <= edge.Shift + MinPiece)
                        continue;

                    var (t0, t1) = AlongExtent(wall, axis, a, direction, inward);
                    s0 = Math.Max(t0, 0);
                    s1 = Math.Min(t1, line.Length);
                    if (s1 - s0 < M(0.2) || !InRoom(At((s0 + s1) / 2, front + M(0.05))))
                        continue;
                }

                var replacement = new List<BoundaryEdge>();
                var fromStart = !perpendicular && s0 <= MinPiece;
                var toEnd = !perpendicular && s1 >= line.Length - MinPiece;
                if (s0 > MinPiece)
                    replacement.Add(edge with { Curve = Line.CreateBound(a, At(Math.Min(s0, line.Length), 0)) });
                if (!fromStart)
                    replacement.Add(new BoundaryEdge(Line.CreateBound(At(s0, edge.Shift), At(s0, front)), wall, 0, false, null));
                replacement.Add(new BoundaryEdge(Line.CreateBound(At(Math.Max(s0, 0), front), At(Math.Min(s1, line.Length), front)), wall, 0, false, null));
                if (!toEnd)
                    replacement.Add(new BoundaryEdge(Line.CreateBound(At(s1, front), At(s1, edge.Shift)), wall, 0, false, null));
                if (line.Length - s1 > MinPiece)
                    replacement.Add(edge with { Curve = Line.CreateBound(At(Math.Max(s1, 0), 0), line.GetEndPoint(1)) });

                edges.RemoveAt(i);
                edges.InsertRange(i, replacement);
                var from = edge.Host is null ? "uma linha de separação" : $"{edge.Host.Id.Value}";
                Log.Info(perpendicular
                    ? $"Ambiente {room.Number}: parede {wall.Id.Value} ({wall.WallType.Name}) dentro do ambiente, fora do contorno do Revit, " +
                      $"saindo a 90° de {from} por {Cm(front - edge.Shift)} cm: a camada para nela e a contorna."
                    : $"Ambiente {room.Number}: parede {wall.Id.Value} ({wall.WallType.Name}) colada na face de {from}, do piso ao forro, " +
                      $"em {Cm(Math.Min(s1, line.Length) - Math.Max(s0, 0))} cm: a face dela passa a ser a do ambiente (camada nela, " +
                      "as dos lados param nela).");
                break;
            }
        }

        return edges;
    }

    /// <summary>Prioridade das pontas de parede na divisão da linha: depois de qualquer parede paralela.</summary>
    private const double EndRank = 100;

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

            // Sobra de até 1 cm no fim de um trecho com parede, em linha com ele (a parede para um pouco antes do
            // canto): vira parte do trecho, para a camada chegar ao canto e se unir à vizinha.
            if (gap.Missing == "curto" && gap.Curve is Line sliver)
            {
                if (previous is { Host: not null, Curve: Line ahead } && ahead.Direction.DotProduct(sliver.Direction) > 0.9999)
                {
                    edges[(i + edges.Count - 1) % edges.Count] = previous with { Curve = Line.CreateBound(ahead.GetEndPoint(0), sliver.GetEndPoint(1)) };
                }
                else if (next is { Host: not null, Curve: Line after } && after.Direction.DotProduct(sliver.Direction) > 0.9999)
                {
                    edges[(i + 1) % edges.Count] = next with { Curve = Line.CreateBound(sliver.GetEndPoint(0), after.GetEndPoint(1)) };
                }
                else
                {
                    continue;
                }

                Log.Info($"Ambiente {room.Number}: sobra de {Cm(gap.Curve.Length)} cm no canto somada ao trecho vizinho.");
                edges.RemoveAt(i);
                i--;
                continue;
            }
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
            .Where(element => (element.DesignOption is null || element.DesignOption.Id == roomOption) && Shown(element))
            .FirstOrDefault(element => element switch
            {
                Wall { WallType.Kind: WallKind.Curtain } => false,
                Wall wall when _rules.IsFinishLayer(wall) || FinishLayerStorage.IsBohrerLayer(wall) => false,
                Wall { Location: LocationCurve { Curve: Line axis } } wall => Inside(wall, axis, probe),
                Wall => false,
                _ => true,
            });
    }

    /// <summary>
    /// O ponto (em planta) está dentro da faixa da parede: até meia espessura do eixo e, ao longo dele, entre as pontas
    /// da geometria (com as uniões, que podem passar do eixo).
    /// </summary>
    internal static bool Inside(Wall wall, Line axis, XYZ point)
    {
        var start = Flat(axis.GetEndPoint(0));
        var direction = (Flat(axis.GetEndPoint(1)) - start).Normalize();
        var along = (point - start).DotProduct(direction);
        var across = Math.Abs((point - start).DotProduct(XYZ.BasisZ.CrossProduct(direction)));
        if (across > wall.Width / 2 + Tolerance)
            return false;

        var (t0, t1) = AlongExtent(wall, axis, start, direction, null);
        return along >= t0 - Tolerance && along <= t1 + Tolerance;
    }

    /// <summary>
    /// Até onde a parede vai ao longo de <paramref name="direction"/>, medido a partir de <paramref name="origin"/>: o
    /// eixo, alargado pelas faces laterais (as uniões do Revit estendem a geometria além do eixo, ex.: drywall de
    /// 12 cm em linha com um de 21 cm). Com <paramref name="inward"/>, vale só a face voltada para esse lado (a do
    /// ambiente); sem, as duas.
    /// </summary>
    internal static (double T0, double T1) AlongExtent(Wall wall, Line axis, XYZ origin, XYZ direction, XYZ? inward)
    {
        var t0 = (Flat(axis.GetEndPoint(0)) - Flat(origin)).DotProduct(direction);
        var t1 = (Flat(axis.GetEndPoint(1)) - Flat(origin)).DotProduct(direction);
        var min = Math.Min(t0, t1);
        var max = Math.Max(t0, t1);
        try
        {
            foreach (var side in new[] { ShellLayerType.Interior, ShellLayerType.Exterior })
            {
                foreach (var reference in HostObjectUtils.GetSideFaces(wall, side))
                {
                    if (wall.GetGeometryObjectFromReference(reference) is not PlanarFace face ||
                        inward is not null && face.FaceNormal.DotProduct(inward) < 0.9)
                        continue;

                    foreach (var vertex in face.Triangulate().Vertices)
                    {
                        var t = (Flat(vertex) - Flat(origin)).DotProduct(direction);
                        min = Math.Min(min, t);
                        max = Math.Max(max, t);
                    }
                }
            }
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            // Sem face legível: vale o eixo.
        }

        return (min, max);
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
    /// camada vai até o encontro com a vizinha. <paramref name="baseboard"/>: o trecho leva rodapé nesta camada (trechos
    /// com e sem rodapé não viram a mesma parede, porque o rodapé corre a parede inteira).
    /// </summary>
    private List<(Wall Wall, bool StartsAtBase, bool Baseboard)> CreateKind(
        RoomFinishRequest request, FinishLayerKind kind, WallType type, List<BoundaryEdge> edges, List<XYZ> inward,
        List<FaceLayer?> layers, List<bool> baseboard, Level level, RoomFinishResult result, List<(Wall Wall, XYZ Point)> joins)
    {
        var created = new List<(Wall, bool, bool)>();
        var count = edges.Count;
        var axes = edges.Select((edge, i) => layers[i] is { } layer ? OffsetOne(edge.Curve, inward[i], layer.Axis) : null).ToList();

        bool Continues(int a, int b) =>
            layers[a] is { } la && layers[b] is { } lb && axes[a] is Line x && axes[b] is Line y && baseboard[a] == baseboard[b] &&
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
                    created.Add((curved, true, baseboard[head]));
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
            created.AddRange(pieces.Select(piece => (piece.Wall, piece.StartsAtBase, baseboard[head])));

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
            // Cada parede na frente segue a regra do tipo dela; na pintura, a face com reboco já o ganhou no passo anterior.
            var frontRule = _rules.RuleFor(front.Wall);
            var wallPlaster = request.Plaster is not null && frontRule.Plaster;
            if ((kind == FinishLayerKind.Plaster && !wallPlaster) || (kind == FinishLayerKind.Paint && !frontRule.Paint))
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
            .Where(wall => (wall.DesignOption is null || wall.DesignOption.Id == roomOption) && Shown(wall));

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
    /// Fecha os cantos do rodapé. As duas pontas de camadas do mesmo tipo que se encontram no ambiente (canto ou emenda
    /// em linha, a até 2 cm) ficam liberadas: com uma só liberada, o Revit unia essa ponta à parede do modelo atrás e o
    /// rodapé ficava solto no canto. Uma ponta que encosta no meio de outra camada (T) também é liberada. No fim, a
    /// ponta que o Revit uniu a uma parede do modelo (e não a outra camada) volta a ficar solta, para não mexer nas
    /// paredes do projeto.
    /// </summary>
    private void CloseCorners(RoomFinishResult result, List<(Wall Wall, XYZ Point)> cornerJoins)
    {
        var layers = result.Created
            .Select(id => _document.GetElement(new ElementId(id)))
            .OfType<Wall>()
            .Where(wall => wall.IsValidObject && wall.Location is LocationCurve { Curve: Line })
            .ToList();

        // Pontas como saíram do cálculo. Uma ponta que cai dentro de uma parede do modelo (sanca no canto) o Revit
        // encurta até a face dela já ao criar, mesmo sem união: volta para o canto. Ao unir, o mesmo.
        var original = layers.ToDictionary(
            wall => wall.Id.Value,
            wall => _planned.TryGetValue(wall.Id.Value, out var planned) ? planned : (Line)((LocationCurve)wall.Location).Curve);
        foreach (var wall in layers)
        {
            for (var end = 0; end < 2; end++)
            {
                var target = original[wall.Id.Value].GetEndPoint(end);
                if (Restore(wall, end, target) is not (var moved and > 0))
                    continue;

                _looseEnds.Add((wall.Id, end, target));
                Log.Info($"Ponta {end} da camada {wall.Id.Value} encurtada pelo Revit ao criar: volta {Cm(moved)} cm para o canto.");
            }
        }

        if (cornerJoins.Count > 0)
            JoinCorners(cornerJoins);

        var opened = new Dictionary<(long Id, int End), Wall>();
        foreach (var (wall, point) in cornerJoins)
        {
            if (wall.IsValidObject && wall.Location is LocationCurve { Curve: Line line })
                opened[(wall.Id.Value, Flat(line.GetEndPoint(0)).DistanceTo(Flat(point)) <= Flat(line.GetEndPoint(1)).DistanceTo(Flat(point)) ? 0 : 1)] = wall;
        }

        void Open(Wall wall, int end)
        {
            if (!opened.TryAdd((wall.Id.Value, end), wall))
                return;

            try
            {
                if (!WallUtils.IsWallJoinAllowedAtEnd(wall, end))
                    WallUtils.AllowWallJoinAtEnd(wall, end);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                Log.Warn($"Ponta {end} da camada {wall.Id.Value} não liberada: {ex.Message}");
            }
        }

        for (var i = 0; i < layers.Count; i++)
        {
            for (var j = i + 1; j < layers.Count; j++)
            {
                var a = layers[i];
                var b = layers[j];
                if (FinishLayerStorage.Kind(a) != FinishLayerStorage.Kind(b) || !OverlapInHeight(a, b))
                    continue;

                var lineA = (Line)((LocationCurve)a.Location).Curve;
                var lineB = (Line)((LocationCurve)b.Location).Curve;

                // Paralelas desencontradas (degrau entre faces): unir deformaria as duas.
                var parallel = Math.Abs(lineA.Direction.DotProduct(lineB.Direction)) > 0.9999;
                if (parallel && DistanceToLine(Flat(lineB.GetEndPoint(0)), lineA) > Tolerance)
                    continue;

                var closed = false;
                for (var endA = 0; endA < 2 && !closed; endA++)
                {
                    for (var endB = 0; endB < 2 && !closed; endB++)
                    {
                        if (Flat(lineA.GetEndPoint(endA)).DistanceTo(Flat(lineB.GetEndPoint(endB))) > CornerReach)
                            continue;

                        Open(a, endA);
                        Open(b, endB);
                        closed = true;
                    }
                }

                if (closed || parallel)
                    continue;

                // T: a ponta de uma encosta no meio da outra.
                for (var end = 0; end < 2; end++)
                {
                    if (DistanceToSegment(Flat(lineA.GetEndPoint(end)), lineB) <= Tolerance)
                        Open(a, end);
                    if (DistanceToSegment(Flat(lineB.GetEndPoint(end)), lineA) <= Tolerance)
                        Open(b, end);
                }
            }
        }

        if (opened.Count == 0)
            return;

        _document.Regenerate();
        var released = new List<(Wall Wall, int End, XYZ Target, Element Foreign)>();
        var releasedKeys = new HashSet<(long, int)>();
        void Release(Wall wall, int end, Element foreign)
        {
            if (!releasedKeys.Add((wall.Id.Value, end)) || wall.Location is not LocationCurve { Curve: Line line })
                return;

            var target = original.TryGetValue(wall.Id.Value, out var before) ? before.GetEndPoint(end) : line.GetEndPoint(end);
            try
            {
                WallUtils.DisallowWallJoinAtEnd(wall, end);
                released.Add((wall, end, target, foreign));
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                Log.Warn($"Ponta {end} da camada {wall.Id.Value} não solta: {ex.Message}");
            }
        }

        foreach (var ((_, end), wall) in opened)
        {
            if (!wall.IsValidObject || wall.Location is not LocationCurve location)
                continue;

            List<Element> others;
            try
            {
                others = location.get_ElementsAtJoin(end).Cast<Element>().Where(element => element.Id != wall.Id).ToList();
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                continue;
            }

            if (others.FirstOrDefault(element => !FinishLayerStorage.IsBohrerLayer(element)) is not { } foreign)
                continue;

            var point = location.Curve.GetEndPoint(end);
            Release(wall, end, foreign);

            // As camadas do mesmo encontro se soltam junto: com um lado só solto, o Revit acusa "Can't keep elements
            // joined" ao gravar e desune do jeito dele, puxando a ponta.
            foreach (var partner in others.OfType<Wall>().Where(FinishLayerStorage.IsBohrerLayer))
            {
                if (PartnerEnd(partner, wall.Id, point) is { } partnerEnd)
                    Release(partner, partnerEnd, foreign);
            }
        }

        if (released.Count == 0)
            return;

        // Ao soltar, o Revit deixa a ponta onde a união a tinha posto (na face ou no eixo da parede do modelo).
        _document.Regenerate();
        foreach (var (wall, end, target, foreign) in released)
        {
            var moved = Restore(wall, end, target);
            _looseEnds.Add((wall.Id, end, target));
            Log.Info($"Ponta {end} da camada {wall.Id.Value} unida pelo Revit à {foreign.Category?.Name} {foreign.Id.Value} do modelo: fica solta" +
                     (moved > 0 ? $" e volta {Cm(moved)} cm para o canto." : "."));
        }
    }

    /// <summary>Ponta de <paramref name="partner"/> que está no mesmo encontro (unida à parede ou a até 2 cm do ponto).</summary>
    private static int? PartnerEnd(Wall partner, ElementId wall, XYZ point)
    {
        if (partner.Location is not LocationCurve { Curve: Line line } location)
            return null;

        for (var end = 0; end < 2; end++)
        {
            try
            {
                if (location.get_ElementsAtJoin(end).Cast<Element>().Any(element => element.Id == wall))
                    return end;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
            }
        }

        var nearest = Flat(line.GetEndPoint(0)).DistanceTo(Flat(point)) <= Flat(line.GetEndPoint(1)).DistanceTo(Flat(point)) ? 0 : 1;
        return Flat(line.GetEndPoint(nearest)).DistanceTo(Flat(point)) <= CornerReach ? nearest : null;
    }

    /// <summary>
    /// Pontas do último ambiente que o Revit encurtou ou que foram soltas das paredes do modelo: se o Revit as moveu de
    /// novo ao gravar (ao desunir as camadas), voltam ao canto. Chamar logo depois de gravar, numa transação nova.
    /// </summary>
    public bool HasLooseEnds => _looseEnds.Count > 0;

    /// <inheritdoc cref="HasLooseEnds"/>
    public void RestoreLooseEnds(string when)
    {
        foreach (var (id, end, target) in _looseEnds)
        {
            if (_document.GetElement(id) is Wall { IsValidObject: true } wall && Restore(wall, end, target) is var moved and > 0)
                Log.Info($"Ponta {end} da camada {id.Value} movida pelo Revit ({when}): volta {Cm(moved)} cm para o canto.");
        }
    }

    /// <summary>Devolve a ponta à posição calculada (o Revit a move ao unir). Retorna quanto ela andou.</summary>
    private static double Restore(Wall wall, int end, XYZ target)
    {
        if (wall.Location is not LocationCurve { Curve: Line now } location)
            return 0;

        var current = now.GetEndPoint(end);
        var moved = Flat(current).DistanceTo(Flat(target));
        if (moved < 1e-6)
            return 0;

        try
        {
            var point = new XYZ(target.X, target.Y, current.Z);
            location.Curve = end == 0 ? Line.CreateBound(point, now.GetEndPoint(1)) : Line.CreateBound(now.GetEndPoint(0), point);
            return moved;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            Log.Warn($"Ponta {end} da camada {wall.Id.Value} não voltou ao canto: {ex.Message}");
            return 0;
        }
    }

    private static bool OverlapInHeight(Element a, Element b) =>
        a.get_BoundingBox(null) is { } boxA && b.get_BoundingBox(null) is { } boxB &&
        Math.Min(boxA.Max.Z, boxB.Max.Z) - Math.Max(boxA.Min.Z, boxB.Min.Z) > Tolerance;

    private static double DistanceToLine(XYZ point, Line line)
    {
        var origin = Flat(line.GetEndPoint(0));
        var direction = Flat(line.Direction).Normalize();
        var offset = point - origin;
        return (offset - direction * offset.DotProduct(direction)).GetLength();
    }

    private static double DistanceToSegment(XYZ point, Line line)
    {
        var a = Flat(line.GetEndPoint(0));
        var ab = Flat(line.GetEndPoint(1)) - a;
        var t = Math.Clamp((point - a).DotProduct(ab) / ab.DotProduct(ab), 0, 1);
        return point.DistanceTo(a + ab * t);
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
            if (curve is Line planned)
                _planned[wall.Id.Value] = planned;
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
        {
            Log.Info($"Rodapé não criado na camada {wall.Id.Value}: o Revit não aceita moldura nela.");
            return;
        }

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

    /// <summary>Marca como camada do Bohrer (do ambiente e dos donos) e copia os parâmetros do ambiente.</summary>
    internal void Adopt(Element element, Room room, IReadOnlyList<string> owners, FinishLayerKind kind)
    {
        FinishLayerStorage.Mark(element, owners, kind);
        CopyRoomParameters(room, element);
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
