using Bohrer.Core.Finishes;

namespace Bohrer.Core.Tests;

public class LayerPartitionTests
{
    private const double Tol = 0.005;
    private const double Min = 0.01;

    // Parede de 4 m com camada de 0 a 2,80 m.
    private static readonly LayerRect Wall = new(0, 4, 0, 2.8);

    private static IReadOnlyList<LayerPiece> Split(params LayerRect[] openings) => LayerPartition.Split(Wall, openings, Tol, Min);

    [Fact]
    public void Sem_vaos_vira_um_pedaco_com_rodape()
    {
        var piece = Assert.Single(Split());

        Assert.Equal(Wall, piece.Rect);
        Assert.True(piece.StartsAtBase);
        Assert.Empty(piece.Holes);
    }

    [Fact]
    public void Porta_vira_recorte_e_a_camada_segue_inteira()
    {
        var door = new LayerRect(1, 1.8, -0.05, 2.1);

        var piece = Assert.Single(Split(door));

        Assert.Equal(Wall, piece.Rect);
        Assert.True(piece.StartsAtBase);
        Assert.Equal(new LayerRect(1, 1.8, 0, 2.1), Assert.Single(piece.Holes));
    }

    [Fact]
    public void Janela_com_peitoril_vira_recorte()
    {
        var window = new LayerRect(2, 3.2, 1.1, 2.1);

        var piece = Assert.Single(Split(window));

        Assert.Equal(window, Assert.Single(piece.Holes));
    }

    [Fact]
    public void Janela_ate_o_topo_vira_recorte_encostado_no_topo()
    {
        var window = new LayerRect(2, 3, 1.1, 3.0);

        var piece = Assert.Single(Split(window));

        Assert.Equal(new LayerRect(2, 3, 1.1, 2.8), Assert.Single(piece.Holes));
    }

    [Fact]
    public void Porta_mais_alta_que_a_camada_separa_em_duas_paredes()
    {
        var door = new LayerRect(1, 1.8, 0, 2.1);
        var plaster = new LayerRect(0, 4, 0, 1.0); // reboco até 1 m

        var pieces = LayerPartition.Split(plaster, new[] { door }, Tol, Min);

        Assert.Equal(2, pieces.Count);
        Assert.Contains(pieces, p => p.Rect == new LayerRect(0, 1, 0, 1.0) && p.Holes.Count == 0);
        Assert.Contains(pieces, p => p.Rect == new LayerRect(1.8, 4, 0, 1.0) && p.Holes.Count == 0);
    }

    [Fact]
    public void Fresta_acima_da_porta_some_e_a_porta_separa()
    {
        var door = new LayerRect(1, 1.8, 0, 2.792); // 8 mm abaixo do topo da camada

        var pieces = Split(door);

        Assert.Equal(2, pieces.Count);
        Assert.All(pieces, p => Assert.Empty(p.Holes));
    }

    [Fact]
    public void Fresta_entre_porta_e_canto_some_e_o_recorte_encosta_na_ponta()
    {
        var door = new LayerRect(0.006, 0.8, 0, 2.1); // 6 mm do canto

        var piece = Assert.Single(Split(door));

        Assert.Equal(new LayerRect(0, 0.8, 0, 2.1), Assert.Single(piece.Holes));
    }

    [Fact]
    public void Portas_sobrepostas_viram_um_recorte_so()
    {
        var a = new LayerRect(1, 1.8, 0, 2.1);
        var b = new LayerRect(1.7, 2.5, 0, 2.2);

        var piece = Assert.Single(Split(a, b));

        Assert.Equal(new LayerRect(1, 2.5, 0, 2.2), Assert.Single(piece.Holes));
    }

    [Fact]
    public void Duas_portas_viram_dois_recortes_na_mesma_parede()
    {
        var a = new LayerRect(0.5, 1.3, 0, 2.1);
        var b = new LayerRect(2.5, 3.3, 0, 2.1);

        var piece = Assert.Single(Split(a, b));

        Assert.Equal(2, piece.Holes.Count);
    }

    [Fact]
    public void Vao_que_ocupa_a_largura_toda_divide_em_cima_e_embaixo()
    {
        var narrow = new LayerRect(0, 1, 0, 2.8);
        var window = new LayerRect(-0.1, 1.1, 1.0, 2.0);

        var pieces = LayerPartition.Split(narrow, new[] { window }, Tol, Min);

        Assert.Equal(2, pieces.Count);
        Assert.Contains(pieces, p => p.Rect == new LayerRect(0, 1, 0, 1.0) && p.StartsAtBase);
        Assert.Contains(pieces, p => p.Rect == new LayerRect(0, 1, 2.0, 2.8) && !p.StartsAtBase);
    }

    [Fact]
    public void Vao_fora_da_faixa_e_ignorado()
    {
        var aboveCeiling = new LayerRect(1, 2, 3.0, 3.5);

        var piece = Assert.Single(Split(aboveCeiling));

        Assert.Empty(piece.Holes);
    }
}
