using Bohrer.Core.CeilingTrims;

namespace Bohrer.Core.Tests;

public class TrimLayoutTests
{
    // Medidas em cm.
    private static readonly TrimOptions Options = new(DistanceTolerance: 2, GapFill: 2, MinLength: 2);

    private const double Deg45 = Math.PI / 4;

    private static Vec2 P(double x, double y) => new(x, y);

    private static IReadOnlyList<Vec2> Rectangle(double w, double h) => new[] { P(0, 0), P(w, 0), P(w, h), P(0, h) };

    /// <summary>Face de parede encostada em cada lado do contorno (a parede fica do lado de fora).</summary>
    private static List<Segment2> WallsAround(IReadOnlyList<Vec2> loop, double offset = 0)
    {
        var walls = new List<Segment2>();
        for (var i = 0; i < loop.Count; i++)
        {
            var a = loop[i];
            var b = loop[(i + 1) % loop.Count];
            var outward = (b - a).Normalized.Left * -offset;
            walls.Add(new Segment2(a + outward, b + outward));
        }

        return walls;
    }

    [Fact]
    public void Forro_entre_quatro_paredes_tem_quatro_pecas_em_meia_esquadria()
    {
        var loop = Rectangle(400, 300);

        var pieces = TrimLayout.Layout(new[] { loop }, WallsAround(loop), Options);

        Assert.Equal(4, pieces.Count);
        // Cada peça vai de canto a canto, com as duas pontas cortadas a 45°.
        Assert.Equal(1400, pieces.Sum(p => p.Length), 6);
        Assert.Equal(P(0, 0), pieces[0].Start);
        Assert.Equal(P(400, 0), pieces[0].End);
        Assert.All(pieces, p =>
        {
            Assert.Equal(Deg45, p.StartMiter, 6);
            Assert.Equal(Deg45, p.EndMiter, 6);
        });
    }

    [Fact]
    public void Parede_na_metade_da_aresta_gera_peca_so_nessa_metade()
    {
        var loop = Rectangle(400, 300);
        var walls = new List<Segment2> { new(P(100, -0.5), P(300, -0.5)) };

        var piece = Assert.Single(TrimLayout.Layout(new[] { loop }, walls, Options));

        Assert.Equal(P(100, 0), piece.Start);
        Assert.Equal(P(300, 0), piece.End);
        // Pontas no meio da aresta: corte reto.
        Assert.Equal(0, piece.StartMiter);
        Assert.Equal(0, piece.EndMiter);
    }

    [Fact]
    public void Borda_sem_parede_nao_recebe_peca()
    {
        var loop = Rectangle(400, 300);
        var farWall = new List<Segment2> { new(P(0, -15), P(400, -15)) };

        Assert.Empty(TrimLayout.Layout(new[] { loop }, farWall, Options));
    }

    [Fact]
    public void Fresta_pequena_entre_paredes_nao_corta_a_peca()
    {
        var loop = Rectangle(400, 300);
        var walls = new List<Segment2> { new(P(0, 0), P(199.5, 0)), new(P(200.5, 0), P(400, 0)) };

        var piece = Assert.Single(TrimLayout.Layout(new[] { loop }, walls, Options));

        Assert.Equal(400, piece.Length, 6);
    }

    [Fact]
    public void Vao_sem_parede_divide_a_peca()
    {
        var loop = Rectangle(400, 300);
        var walls = new List<Segment2> { new(P(0, 0), P(150, 0)), new(P(250, 0), P(400, 0)) };

        var pieces = TrimLayout.Layout(new[] { loop }, walls, Options);

        Assert.Equal(2, pieces.Count);
        Assert.Equal(150, pieces[0].Length, 6);
        Assert.Equal(150, pieces[1].Length, 6);
    }

    [Fact]
    public void Aresta_dividida_em_varios_pedacos_vira_uma_peca()
    {
        var loop = new[] { P(0, 0), P(150, 0), P(400, 0), P(400, 300), P(0, 300) };
        var walls = new List<Segment2> { new(P(0, 0), P(400, 0)) };

        var piece = Assert.Single(TrimLayout.Layout(new[] { (IReadOnlyList<Vec2>)loop }, walls, Options));

        Assert.Equal(400, piece.Length, 6);
    }

    [Fact]
    public void Quina_de_parede_corta_as_duas_pecas_para_o_outro_lado()
    {
        // Forro em L (anti-horário): o canto (200,150) é a quina de uma parede entrando no forro.
        var loop = new[] { P(0, 0), P(400, 0), P(400, 150), P(200, 150), P(200, 300), P(0, 300) };
        var walls = new List<Segment2> { new(P(400, 150), P(200, 150)), new(P(200, 150), P(200, 300)) };

        var pieces = TrimLayout.Layout(new[] { (IReadOnlyList<Vec2>)loop }, walls, Options);

        Assert.Equal(2, pieces.Count);
        // As duas chegam à quina; o contorno vira para a direita, então o corte é negativo (o lado do forro fica mais comprido).
        Assert.Equal(P(200, 150), pieces[0].End);
        Assert.Equal(P(200, 150), pieces[1].Start);
        Assert.Equal(-Deg45, pieces[0].EndMiter, 6);
        Assert.Equal(-Deg45, pieces[1].StartMiter, 6);
        // As pontas sem peça do outro lado ficam retas.
        Assert.Equal(0, pieces[0].StartMiter);
        Assert.Equal(0, pieces[1].EndMiter);
    }

    [Fact]
    public void Canto_aberto_corta_na_bissetriz_e_canto_muito_fechado_fica_no_limite()
    {
        Assert.Equal(Math.PI / 8, TrimLayout.Miter(Math.PI / 4, 60), 9);
        Assert.Equal(-Math.PI / 3, TrimLayout.Miter(-Math.PI * 0.9, 60), 9);
    }

    [Fact]
    public void Furo_com_pilar_recebe_peca_em_volta()
    {
        var outer = Rectangle(400, 300);
        // Furo de um pilar (sentido horário: o forro fica à esquerda).
        var hole = new[] { P(100, 100), P(100, 130), P(130, 130), P(130, 100) };
        var column = WallsAround(hole);

        var pieces = TrimLayout.Layout(new[] { outer, (IReadOnlyList<Vec2>)hole }, column, Options);

        Assert.Equal(4, pieces.Count);
        Assert.All(pieces, p => Assert.Equal(1, p.Loop));
        // Quinas do pilar (vistas do forro): cada peça vai de quina a quina, cortada a -45°.
        Assert.All(pieces, p => Assert.Equal(30, p.Length, 6));
        Assert.All(pieces, p => Assert.Equal(-Deg45, p.EndMiter, 6));
    }

    [Fact]
    public void Contorno_do_solido_cortado_na_altura_pedida()
    {
        // Caixa de 0 a 10 em X, 0 a 2 em Y, 0 a 5 em Z: duas faces laterais (4 triângulos) cortadas em z = 2.
        var a = new Vec3(0, 0, 0);
        var b = new Vec3(10, 0, 0);
        var c = new Vec3(10, 0, 5);
        var d = new Vec3(0, 0, 5);
        var triangles = new[] { new Triangle3(a, b, c), new Triangle3(a, c, d), new Triangle3(a, b, new Vec3(5, 2, 0)) };

        var segments = MeshSlicer.Slice(triangles, 2);

        Assert.Equal(2, segments.Count);
        Assert.Equal(10, segments.Sum(s => s.Length), 6);
    }

    [Fact]
    public void Marca_do_forro_muda_quando_o_contorno_muda()
    {
        var one = TrimLayout.Fingerprint(new[] { Rectangle(400, 300) }, 250, 0.01);
        var same = TrimLayout.Fingerprint(new[] { Rectangle(400, 300) }, 250, 0.01);
        var other = TrimLayout.Fingerprint(new[] { Rectangle(400, 310) }, 250, 0.01);

        Assert.Equal(one, same);
        Assert.NotEqual(one, other);
    }
}

public class TrimLayoutFreeEdgeTests
{
    private static readonly TrimOptions Options = new(2, 2, 2, IncludeFreeEdges: true);

    private static Vec2 P(double x, double y) => new(x, y);

    [Fact]
    public void Borda_livre_recebe_peca_menos_onde_encosta_em_outro_forro_na_mesma_altura()
    {
        IReadOnlyList<Vec2> loop = new[] { P(0, 0), P(400, 0), P(400, 300), P(0, 300) };
        // Outro forro na mesma altura encostado no lado de cima (y = 300), só na metade.
        var neighbours = new List<Segment2> { new(P(400, 300), P(200, 300)) };

        var pieces = TrimLayout.Layout(new[] { loop }, new List<Segment2>(), Options, neighbours);

        // Três lados inteiros e meio lado de cima: total = 400 + 300 + 200 + 300.
        Assert.Equal(4, pieces.Count);
        Assert.Equal(1200, pieces.Sum(p => p.Length), 6);
        Assert.Contains(pieces, p => p.Start == P(200, 300) && p.End == P(0, 300) || p.End == P(0, 300) && Math.Abs(p.Start.X - 200) < 1e-6);
    }

    [Fact]
    public void Sem_a_opcao_borda_livre_continua_sem_peca()
    {
        IReadOnlyList<Vec2> loop = new[] { P(0, 0), P(400, 0), P(400, 300), P(0, 300) };

        var pieces = TrimLayout.Layout(new[] { loop }, new List<Segment2>(), Options with { IncludeFreeEdges = false });

        Assert.Empty(pieces);
    }
}
