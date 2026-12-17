using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Bohrer.Core.CeilingTrims;

namespace Bohrer.Revit.Features.Detailing.CeilingTrims;

/// <summary>
/// A forma de um forro para as peças: contornos da face de cima (com o forro à esquerda), alturas da face de cima e de
/// baixo e um ponto dentro dele. Comprimentos em pés.
/// </summary>
internal sealed class CeilingShape
{
    private const double MaxSagitta = 0.3 / 30.48;

    private CeilingShape(Ceiling ceiling, List<IReadOnlyList<Vec2>> loops, double topZ, double bottomZ, XYZ interior)
    {
        Ceiling = ceiling;
        Loops = loops;
        TopZ = topZ;
        BottomZ = bottomZ;
        Interior = interior;
        Fingerprint = TrimLayout.Fingerprint(loops, topZ, 0.1 / 30.48);
    }

    public Ceiling Ceiling { get; }

    public IReadOnlyList<IReadOnlyList<Vec2>> Loops { get; }

    public double TopZ { get; }

    public double BottomZ { get; }

    /// <summary>Ponto dentro do forro, na face de baixo.</summary>
    public XYZ Interior { get; }

    public string Fingerprint { get; }

    /// <summary>Nulo se o forro não tem face de cima horizontal (forro inclinado ou sem geometria).</summary>
    public static CeilingShape? Read(Ceiling ceiling)
    {
        var solids = Solids(ceiling.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine })).ToList();
        PlanarFace? top = null, bottom = null;
        foreach (var solid in solids)
        {
            foreach (Face face in solid.Faces)
            {
                if (face is not PlanarFace planar)
                    continue;
                if (planar.FaceNormal.Z > 0.9999 && (top == null || planar.Area > top.Area))
                    top = planar;
                else if (planar.FaceNormal.Z < -0.9999 && (bottom == null || planar.Area > bottom.Area))
                    bottom = planar;
            }
        }

        if (top == null || bottom == null)
            return null;

        var loops = new List<IReadOnlyList<Vec2>>();
        foreach (EdgeArray edgeLoop in top.EdgeLoops)
        {
            var points = new List<Vec2>();
            foreach (Edge edge in edgeLoop)
            {
                var curve = edge.AsCurveFollowingFace(top);
                var tessellated = Tessellate(curve);
                for (var i = 0; i < tessellated.Count - 1; i++)
                    points.Add(new Vec2(tessellated[i].X, tessellated[i].Y));
            }

            if (points.Count >= 3)
                loops.Add(points);
        }

        return new CeilingShape(ceiling, loops, top.Origin.Z, bottom.Origin.Z, InteriorPoint(bottom));
    }

    private static List<XYZ> Tessellate(Curve curve)
    {
        if (curve is Line)
            return new List<XYZ> { curve.GetEndPoint(0), curve.GetEndPoint(1) };
        if (curve is Arc arc)
        {
            var angle = Math.Abs(curve.GetEndParameter(1) - curve.GetEndParameter(0));
            var step = 2 * Math.Acos(Math.Max(-1, Math.Min(1, 1 - MaxSagitta / arc.Radius)));
            var count = Math.Max(1, (int)Math.Ceiling(angle / Math.Max(step, 1e-3)));
            return Enumerable.Range(0, count + 1).Select(i => curve.Evaluate((double)i / count, true)).ToList();
        }

        return curve.Tessellate().ToList();
    }

    private static XYZ InteriorPoint(PlanarFace face)
    {
        var mesh = face.Triangulate();
        XYZ best = face.Origin;
        var bestArea = -1.0;
        for (var i = 0; i < mesh.NumTriangles; i++)
        {
            var t = mesh.get_Triangle(i);
            var a = t.get_Vertex(0);
            var b = t.get_Vertex(1);
            var c = t.get_Vertex(2);
            var area = (b - a).CrossProduct(c - a).GetLength() / 2;
            if (area > bestArea)
            {
                bestArea = area;
                best = (a + b + c) / 3;
            }
        }

        return best;
    }

    /// <summary>Ambiente embaixo do forro (nulo se não houver).</summary>
    public Room? FindRoom(RoomFinder rooms) => rooms.Find(this);

    public static IEnumerable<Solid> Solids(GeometryElement? geometry)
    {
        if (geometry == null)
            yield break;
        foreach (var obj in geometry)
        {
            if (obj is Solid { Volume: > 0 } solid)
            {
                yield return solid;
            }
            else if (obj is GeometryInstance instance)
            {
                foreach (var inner in Solids(instance.GetInstanceGeometry()))
                    yield return inner;
            }
        }
    }
}

/// <summary>
/// Acha o ambiente embaixo de um forro, olhando a Design Option do forro: vale o ambiente da mesma opção, o do Main Model
/// e, para forro do Main Model, o da opção principal. (O GetRoomAtPoint do Revit só enxerga a opção ativa: com outra
/// opção ativa, o forro ficava sem ambiente.)
/// </summary>
internal sealed class RoomFinder
{
    private readonly List<(Room Room, XYZ Min, XYZ Max)> _rooms;

    public RoomFinder(Document document)
    {
        _rooms = new FilteredElementCollector(document)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<Room>()
            .Where(room => room.Area > 0)
            .Select(room => (Room: room, Box: room.get_BoundingBox(null)))
            .Where(item => item.Box != null)
            .Select(item => (item.Room, item.Box!.Min, item.Box.Max))
            .ToList();
    }

    public Room? Find(CeilingShape shape)
    {
        var ceilingOption = shape.Ceiling.DesignOption;
        foreach (var drop in new[] { 0.5, 1.5, 3.0 })
        {
            var point = new XYZ(shape.Interior.X, shape.Interior.Y, shape.BottomZ - drop);
            foreach (var (room, min, max) in _rooms)
            {
                if (point.X < min.X || point.X > max.X || point.Y < min.Y || point.Y > max.Y || point.Z < min.Z || point.Z > max.Z)
                    continue;
                if (room.DesignOption is { } option
                    && !(ceilingOption != null && option.Id == ceilingOption.Id)
                    && !(ceilingOption == null && option.IsPrimary))
                    continue;
                if (room.IsPointInRoom(point))
                    return room;
            }
        }

        return null;
    }
}
