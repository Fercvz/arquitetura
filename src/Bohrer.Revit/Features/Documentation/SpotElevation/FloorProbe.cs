using Autodesk.Revit.DB;
using Bohrer.Core.Documentation;

namespace Bohrer.Revit.Features.Documentation.SpotElevation;

/// <summary>Um piso na vertical do ponto: base e topo ali, e a face de cima (onde a cota se apoia).</summary>
internal sealed record FloorHit(Floor Floor, FloorSlice Slice, Reference TopFace, XYZ TopPoint);

/// <summary>Pisos cortados pela vertical de um ponto da planta.</summary>
internal static class FloorProbe
{
    private const double Reach = 0.01; // pés: meia largura da caixa de busca em volta do ponto

    /// <summary>
    /// Pisos do modelo (sem vínculos) visíveis na vista que passam pelo ponto, com base e topo medidos na vertical
    /// dele. Pisos ocultos na vista ficam de fora (a cota não se apoia em elemento oculto).
    /// </summary>
    public static List<FloorHit> At(Document document, View view, XYZ point)
    {
        var outline = new Outline(new XYZ(point.X - Reach, point.Y - Reach, -1e5), new XYZ(point.X + Reach, point.Y + Reach, 1e5));
        var floors = new FilteredElementCollector(document, view.Id)
            .OfClass(typeof(Floor))
            .WherePasses(new BoundingBoxIntersectsFilter(outline))
            .Cast<Floor>();

        var hits = new List<FloorHit>();
        foreach (var floor in floors)
        {
            if (Measure(floor, point) is { } hit)
                hits.Add(hit);
        }

        return hits;
    }

    /// <summary>Topo e base do piso na vertical do ponto; nulo se a vertical não passa por ele (vão, recorte).</summary>
    public static FloorHit? Measure(Floor floor, XYZ point)
    {
        if (floor.get_BoundingBox(null) is not { } box)
            return null;

        var line = Line.CreateBound(new XYZ(point.X, point.Y, box.Min.Z - 1), new XYZ(point.X, point.Y, box.Max.Z + 1));
        var options = new Options { ComputeReferences = true, DetailLevel = ViewDetailLevel.Fine };
        (double Z, Reference Face, XYZ Point)? top = null;
        double? bottom = null;

        foreach (var solid in (floor.get_Geometry(options) ?? Enumerable.Empty<GeometryObject>()).OfType<Solid>().Where(solid => solid.Volume > 0))
        {
            foreach (Face face in solid.Faces)
            {
                if (face.Intersect(line, out var results) != SetComparisonResult.Overlap || results is null)
                    continue;

                foreach (IntersectionResult result in results)
                {
                    var normal = face.ComputeNormal(result.UVPoint);
                    var z = result.XYZPoint.Z;
                    if (normal.Z > 0.01 && (top is null || z > top.Value.Z) && face.Reference is { } reference)
                        top = (z, reference, result.XYZPoint);
                    else if (normal.Z < -0.01 && (bottom is null || z < bottom))
                        bottom = z;
                }
            }
        }

        if (top is not { } t || bottom is not { } b || t.Z <= b)
            return null;

        var typeName = floor.Document.GetElement(floor.GetTypeId())?.Name ?? floor.Name;
        return new FloorHit(floor, new FloorSlice(floor.Id.Value, typeName, b, t.Z), t.Face, t.Point);
    }
}
