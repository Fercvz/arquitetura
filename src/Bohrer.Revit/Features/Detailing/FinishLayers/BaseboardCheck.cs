using Autodesk.Revit.DB;
using Bohrer.Revit.Infrastructure.Logging;

namespace Bohrer.Revit.Features.Detailing.FinishLayers;

/// <summary>
/// Confere os encontros dos rodapés de um ambiente: duas camadas com rodapé do mesmo ambiente cujas pontas se
/// encontram sem estarem unidas. Encostadas, o rodapé fecha o canto a topo (sem meia-esquadria); com folga, fica
/// uma fresta. Só registra no log.
/// </summary>
internal static class BaseboardCheck
{
    private static readonly double Reach = 0.05 / 0.3048;
    private static readonly double Touch = 0.001 / 0.3048;

    /// <returns><c>Gaps</c>: encontros com fresta; <c>Butt</c>: encostados sem união (fechados a topo).</returns>
    public static (int Gaps, int Butt) Run(Document document, IEnumerable<ElementId> layerIds)
    {
        var hosts = layerIds
            .Select(document.GetElement)
            .OfType<WallSweep>()
            .SelectMany(sweep => sweep.GetHostIds())
            .Distinct()
            .Select(document.GetElement)
            .OfType<Wall>()
            .Where(wall => wall.Location is LocationCurve { Curve: Line })
            .ToList();
        var owners = hosts.ToDictionary(wall => wall.Id, wall => FinishLayerStorage.Owners(wall).ToHashSet());

        var seen = new HashSet<(long, long)>();
        var loose = 0;
        var butt = 0;
        foreach (var wall in hosts)
        {
            var location = (LocationCurve)wall.Location;
            var line = (Line)location.Curve;
            for (var end = 0; end < 2; end++)
            {
                var point = Flat(line.GetEndPoint(end));
                HashSet<ElementId> joined;
                try
                {
                    joined = location.get_ElementsAtJoin(end).Cast<Element>().Select(element => element.Id).ToHashSet();
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException)
                {
                    joined = new HashSet<ElementId>();
                }

                foreach (var other in hosts)
                {
                    if (other.Id == wall.Id || joined.Contains(other.Id) || !owners[wall.Id].Overlaps(owners[other.Id]))
                        continue;

                    // Unida em T (a ponta da outra entra no meio desta): o canto está fechado.
                    if (JoinedAnywhere((LocationCurve)other.Location, wall.Id) || JoinedAnywhere(location, other.Id))
                        continue;

                    var otherLine = (Line)((LocationCurve)other.Location).Curve;
                    var a = Flat(otherLine.GetEndPoint(0));
                    var b = Flat(otherLine.GetEndPoint(1));
                    var distance = DistanceToSegment(point, a, b);
                    if (distance > Reach)
                        continue;

                    var key = wall.Id.Value < other.Id.Value ? (wall.Id.Value, other.Id.Value) : (other.Id.Value, wall.Id.Value);
                    if (!seen.Add(key))
                        continue;

                    // A ponta chega à face da outra (ou entra nela): o rodapé fecha o canto, só sem meia-esquadria.
                    if (distance - other.Width / 2 <= Touch)
                    {
                        butt++;
                        continue;
                    }

                    var angle = Math.Acos(Math.Min(1, Math.Abs(line.Direction.DotProduct(otherLine.Direction)))) * 180 / Math.PI;
                    var tips = Math.Min(point.DistanceTo(a), point.DistanceTo(b));
                    var otherJoins = Joined((LocationCurve)other.Location);
                    Log.Info($"Rodapé solto: camada {wall.Id.Value} ({FinishLayerStorage.Kind(wall)}, {wall.WallType.Name}, ponta {end} " +
                             $"{(WallUtils.IsWallJoinAllowedAtEnd(wall, end) ? "liberada" : "travada")}) encontra a camada {other.Id.Value} " +
                             $"({FinishLayerStorage.Kind(other)}, {other.WallType.Name}{otherJoins}) sem união: a {Cm(distance)} cm, " +
                             $"pontas a {Cm(tips)} cm, ângulo {angle:0}°, em ({point.X * 0.3048:0.00}; {point.Y * 0.3048:0.00}) m. " +
                             $"{Describe(document, wall)} | {Describe(document, other)}");
                    loose++;
                }
            }
        }

        return (loose, butt);
    }

    private static bool JoinedAnywhere(LocationCurve location, ElementId id)
    {
        for (var end = 0; end < 2; end++)
        {
            try
            {
                if (location.get_ElementsAtJoin(end).Cast<Element>().Any(element => element.Id == id))
                    return true;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
            }
        }

        return false;
    }

    /// <summary>"9977235: (-12,345; 5,400)-(-10,1; 5,4) m, 226 cm, z 0-280 cm, ambientes 1780+1781, 1 vão".</summary>
    private static string Describe(Document document, Wall wall)
    {
        var line = (Line)((LocationCurve)wall.Location).Curve;
        var a = line.GetEndPoint(0);
        var b = line.GetEndPoint(1);
        var box = wall.get_BoundingBox(null);
        var rooms = FinishLayerStorage.Owners(wall)
            .Select(id => document.GetElement(id) as Autodesk.Revit.DB.Architecture.Room)
            .Select(room => room?.Number ?? "?");
        return $"{wall.Id.Value}: ({a.X * 0.3048:0.000}; {a.Y * 0.3048:0.000})-({b.X * 0.3048:0.000}; {b.Y * 0.3048:0.000}) m, " +
               $"{Cm(line.Length)} cm, z {Cm(box?.Min.Z ?? 0)}-{Cm(box?.Max.Z ?? 0)} cm, ambientes {string.Join("+", rooms)}, " +
               $"{wall.FindInserts(true, false, false, false).Count} vãos";
    }

    private static string Joined(LocationCurve location)
    {
        var parts = new List<string>();
        for (var end = 0; end < 2; end++)
        {
            try
            {
                var ids = location.get_ElementsAtJoin(end).Cast<Element>().Select(element => element.Id.Value).ToList();
                parts.Add($"ponta {end}: {(ids.Count == 0 ? "-" : string.Join(",", ids))}");
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                parts.Add($"ponta {end}: ?");
            }
        }

        return "; " + string.Join(" / ", parts);
    }

    private static XYZ Flat(XYZ point) => new(point.X, point.Y, 0);

    private static string Cm(double feet) => (feet * 30.48).ToString("0.#");

    private static double DistanceToSegment(XYZ point, XYZ a, XYZ b)
    {
        var ab = b - a;
        var length = ab.GetLength();
        if (length < 1e-9)
            return point.DistanceTo(a);

        var t = Math.Clamp((point - a).DotProduct(ab) / (length * length), 0, 1);
        return point.DistanceTo(a + ab * t);
    }
}
