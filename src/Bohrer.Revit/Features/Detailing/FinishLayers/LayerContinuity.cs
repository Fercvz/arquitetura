using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Bohrer.Revit.Infrastructure.Logging;

namespace Bohrer.Revit.Features.Detailing.FinishLayers;

/// <summary>
/// Camada contínua na linha de separação de ambientes: duas camadas (reboco com reboco, pintura com pintura) de
/// ambientes vizinhos, na mesma face e encostadas ponta com ponta, viram uma parede só. Vale o tipo, a altura e o
/// rodapé do ambiente com a maior parte; a parede fica marcada como dos dois ambientes.
/// </summary>
internal sealed class LayerContinuity
{
    /// <summary>Ponta com ponta: até 1 cm de folga.</summary>
    private const double Touch = 0.01 / 0.3048;

    /// <summary>Faces de trás no mesmo plano: até 1 mm.</summary>
    private const double Coplanar = 0.001 / 0.3048;

    private readonly Document _document;
    private readonly FinishLayerBuilder _builder;

    public LayerContinuity(Document document, FinishLayerBuilder builder)
    {
        _document = document;
        _builder = builder;
    }

    /// <summary>Uma camada reta: plano da face de trás e trecho [U0, U1] ao longo dela.</summary>
    private sealed record Piece(Wall Wall, FinishLayerKind Kind, IReadOnlyList<string> Owners, XYZ Normal, XYZ Along, double Back, double U0, double U1, double Bottom, double Top, ElementId Option)
    {
        public double Length => U1 - U0;
    }

    /// <summary>
    /// Une as camadas criadas agora (<paramref name="seeds"/>) às vizinhas que continuam a mesma face em outro
    /// ambiente, já existentes ou criadas agora. Exige transação aberta.
    /// </summary>
    /// <returns>Uma linha por camada unida, para o resumo.</returns>
    public List<string> Merge(IReadOnlyCollection<ElementId> seeds, Func<string, Room?> roomOf, RoomFinishResult result)
    {
        var pieces = new FilteredElementCollector(_document)
            .OfClass(typeof(Wall))
            .WherePasses(FinishLayerStorage.Filter())
            .Cast<Wall>()
            .Select(ToPiece)
            .OfType<Piece>()
            .ToList();
        var byId = pieces.ToDictionary(piece => piece.Wall.Id);

        // Grupos de camadas encostadas em cadeia, a partir das criadas agora.
        var visited = new HashSet<ElementId>();
        var groups = new List<List<Piece>>();
        foreach (var seed in seeds)
        {
            if (!byId.TryGetValue(seed, out var start) || !visited.Add(seed))
                continue;

            var group = new List<Piece> { start };
            var queue = new Queue<Piece>(group);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var other in pieces.Where(other => !visited.Contains(other.Wall.Id) && Continues(current, other)))
                {
                    visited.Add(other.Wall.Id);
                    group.Add(other);
                    queue.Enqueue(other);
                }
            }

            if (group.Count > 1)
                groups.Add(group);
        }

        var lines = new List<string>();
        foreach (var group in groups)
        {
            try
            {
                lines.Add(MergeGroup(group, roomOf, result));
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                Log.Warn($"Camadas {string.Join(", ", group.Select(piece => piece.Wall.Id))} não unidas: {ex.Message}");
                lines.Add("⚠ uma camada contínua não pôde ser unida (detalhes no log)");
            }
        }

        return lines;
    }

    private Piece? ToPiece(Wall wall)
    {
        var kind = FinishLayerStorage.Kind(wall);
        if (kind is not (FinishLayerKind.Plaster or FinishLayerKind.Paint) ||
            wall.Location is not LocationCurve { Curve: Line line } || wall.get_BoundingBox(null) is not { } box)
            return null;

        var owners = FinishLayerStorage.Owners(wall);
        if (owners.Count == 0)
            return null;

        // Face externa = lado do ambiente (o Bohrer cria assim); a face de trás encosta na parede ou no reboco.
        var normal = new XYZ(wall.Orientation.X, wall.Orientation.Y, 0).Normalize();
        var along = new XYZ(-normal.Y, normal.X, 0);
        var a = line.GetEndPoint(0);
        var b = line.GetEndPoint(1);
        var back = normal.X * a.X + normal.Y * a.Y - wall.Width / 2;
        var ua = along.X * a.X + along.Y * a.Y;
        var ub = along.X * b.X + along.Y * b.Y;
        return new Piece(wall, kind.Value, owners, normal, along, back, Math.Min(ua, ub), Math.Max(ua, ub),
            box.Min.Z, box.Max.Z, wall.DesignOption?.Id ?? ElementId.InvalidElementId);
    }

    /// <summary>Mesma camada, mesma face, outro ambiente, ponta com ponta e na mesma faixa de altura.</summary>
    private static bool Continues(Piece a, Piece b) =>
        a.Kind == b.Kind &&
        a.Option == b.Option &&
        a.Normal.DotProduct(b.Normal) > 0.9999 &&
        Math.Abs(a.Back - b.Back) < Coplanar &&
        (Math.Abs(a.U1 - b.U0) < Touch || Math.Abs(b.U1 - a.U0) < Touch) &&
        Math.Min(a.Top, b.Top) - Math.Max(a.Bottom, b.Bottom) > Touch &&
        !a.Owners.Intersect(b.Owners).Any();

    private string MergeGroup(List<Piece> group, Func<string, Room?> roomOf, RoomFinishResult result)
    {
        // Ambiente com a maior parte: fica com a parede (tipo, altura e parâmetros dele).
        var main = group.GroupBy(piece => piece.Owners[0]).MaxBy(owner => owner.Sum(piece => piece.Length))!.Key;
        var keeper = group.Where(piece => piece.Owners[0] == main).MaxBy(piece => piece.Length)!;
        var first = group.MinBy(piece => piece.U0)!;
        var last = group.MaxBy(piece => piece.U1)!;
        var u0 = first.U0;
        var u1 = last.U1;
        var joinAtU0 = JoinAllowed(first, u0);
        var joinAtU1 = JoinAllowed(last, u1);

        var ids = group.Select(piece => piece.Wall.Id).ToHashSet();
        var openings = new FilteredElementCollector(_document)
            .OfClass(typeof(Opening))
            .Cast<Opening>()
            .Where(opening => opening.Host is { } host && ids.Contains(host.Id))
            .ToList();
        var holes = openings.Where(opening => opening.IsRectBoundary).Select(opening => (opening.BoundaryRect[0], opening.BoundaryRect[1])).ToList();
        var sweeps = new FilteredElementCollector(_document)
            .OfClass(typeof(WallSweep))
            .Cast<WallSweep>()
            .Where(sweep => sweep.GetHostIds().Any(ids.Contains))
            .ToList();

        // Rodapé do ambiente principal; se ele não tem, o do trecho mais comprido que tenha.
        var baseboardType = sweeps
            .OrderByDescending(sweep => sweep.GetHostIds().Contains(keeper.Wall.Id))
            .ThenByDescending(sweep => group.Where(piece => sweep.GetHostIds().Contains(piece.Wall.Id)).Select(piece => piece.Length).DefaultIfEmpty().Max())
            .Select(sweep => sweep.GetTypeId())
            .FirstOrDefault();

        var owners = new[] { main }.Concat(group.SelectMany(piece => piece.Owners)).Distinct().ToList();
        var others = group.Where(piece => piece != keeper).Select(piece => piece.Wall.Id).ToList();
        var label = $"{string.Join(" + ", owners.Select(owner => roomOf(owner)?.Number ?? "?"))}";
        Log.Info($"Camada contínua ({keeper.Kind}): paredes {string.Join(", ", group.Select(piece => piece.Wall.Id))} viram a {keeper.Wall.Id}, " +
                 $"{(u1 - u0) * 30.48:0.#} cm, ambientes {label}.");

        var toDelete = sweeps.Select(sweep => sweep.Id)
            .Concat(openings.Where(opening => opening.Host.Id == keeper.Wall.Id).Select(opening => opening.Id))
            .Concat(others)
            .ToList();
        _document.Delete(toDelete);

        var wall = keeper.Wall;
        var location = (LocationCurve)wall.Location;
        var line = (Line)location.Curve;
        var reference = line.GetEndPoint(0);
        var offset = keeper.Along.X * reference.X + keeper.Along.Y * reference.Y;
        var startPoint = reference + keeper.Along * (u0 - offset);
        var endPoint = reference + keeper.Along * (u1 - offset);
        var forward = line.Direction.DotProduct(keeper.Along) > 0;
        WallUtils.DisallowWallJoinAtEnd(wall, 0);
        WallUtils.DisallowWallJoinAtEnd(wall, 1);
        location.Curve = forward ? Line.CreateBound(startPoint, endPoint) : Line.CreateBound(endPoint, startPoint);
        if (joinAtU0)
            WallUtils.AllowWallJoinAtEnd(wall, forward ? 0 : 1);
        if (joinAtU1)
            WallUtils.AllowWallJoinAtEnd(wall, forward ? 1 : 0);

        _document.Regenerate();
        foreach (var (a, b) in holes)
        {
            try
            {
                _document.Create.NewOpening(wall, a, b);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                Log.Warn($"Vão não refeito na camada contínua {wall.Id}: {ex.Message}");
            }
        }

        FinishLayerStorage.Mark(wall, owners, keeper.Kind);
        if (baseboardType is { } typeId && typeId != ElementId.InvalidElementId &&
            _document.GetElement(wall.LevelId) is Level level && roomOf(main) is { } room)
        {
            _document.Regenerate();
            _builder.CreateBaseboard(wall, typeId, level, room, owners, result);
        }

        return $"✓ camada contínua entre {label}: {group.Count} trechos viraram 1 ({(u1 - u0) * 30.48:0.#} cm)";
    }

    /// <summary>A ponta da camada nesse lado estava liberada para unir no canto?</summary>
    private static bool JoinAllowed(Piece piece, double u)
    {
        var line = (Line)((LocationCurve)piece.Wall.Location).Curve;
        var a = line.GetEndPoint(0);
        var ua = piece.Along.X * a.X + piece.Along.Y * a.Y;
        var end = Math.Abs(ua - u) < Touch ? 0 : 1;
        return WallUtils.IsWallJoinAllowedAtEnd(piece.Wall, end);
    }
}
