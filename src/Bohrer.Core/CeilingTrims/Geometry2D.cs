namespace Bohrer.Core.CeilingTrims;

/// <summary>Ponto ou vetor no plano (planta).</summary>
public readonly record struct Vec2(double X, double Y)
{
    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);

    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);

    public static Vec2 operator *(Vec2 a, double k) => new(a.X * k, a.Y * k);

    public double Dot(Vec2 other) => X * other.X + Y * other.Y;

    /// <summary>Componente Z do produto vetorial: positivo quando <paramref name="other"/> gira para a esquerda.</summary>
    public double Cross(Vec2 other) => X * other.Y - Y * other.X;

    public double Length => Math.Sqrt(X * X + Y * Y);

    public Vec2 Normalized => Length > 0 ? this * (1 / Length) : this;

    /// <summary>Normal à esquerda (gira 90° no sentido anti-horário).</summary>
    public Vec2 Left => new(-Y, X);

    public double DistanceTo(Vec2 other) => (this - other).Length;
}

/// <summary>Ponto no espaço.</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
    public Vec2 Plan => new(X, Y);
}

/// <summary>Segmento no plano.</summary>
public readonly record struct Segment2(Vec2 A, Vec2 B)
{
    public double Length => A.DistanceTo(B);
}

/// <summary>Triângulo de uma malha (a superfície de um sólido, triangulada).</summary>
public readonly record struct Triangle3(Vec3 P0, Vec3 P1, Vec3 P2);

/// <summary>Corta a superfície de um sólido por um plano horizontal: o contorno do sólido naquela altura.</summary>
public static class MeshSlicer
{
    private const double Epsilon = 1e-9;

    /// <summary>Segmentos do contorno na altura <paramref name="z"/> (triângulos horizontais não contam).</summary>
    public static List<Segment2> Slice(IEnumerable<Triangle3> triangles, double z)
    {
        var result = new List<Segment2>();
        foreach (var t in triangles)
        {
            var d0 = t.P0.Z - z;
            var d1 = t.P1.Z - z;
            var d2 = t.P2.Z - z;
            if ((d0 > Epsilon && d1 > Epsilon && d2 > Epsilon) || (d0 < -Epsilon && d1 < -Epsilon && d2 < -Epsilon))
                continue;
            if (Math.Abs(d0) <= Epsilon && Math.Abs(d1) <= Epsilon && Math.Abs(d2) <= Epsilon)
                continue;

            var points = new List<Vec2>(3);
            void Edge(Vec3 a, double da, Vec3 b, double db)
            {
                if (Math.Abs(da) <= Epsilon)
                {
                    Add(a.Plan);
                }
                else if (da * db < 0 && Math.Abs(db) > Epsilon)
                {
                    var k = da / (da - db);
                    Add(new Vec2(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k));
                }
            }

            void Add(Vec2 p)
            {
                if (!points.Any(q => q.DistanceTo(p) < 1e-7))
                    points.Add(p);
            }

            Edge(t.P0, d0, t.P1, d1);
            Edge(t.P1, d1, t.P2, d2);
            Edge(t.P2, d2, t.P0, d0);
            if (points.Count == 2 && points[0].DistanceTo(points[1]) > 1e-7)
                result.Add(new Segment2(points[0], points[1]));
        }

        return result;
    }
}
