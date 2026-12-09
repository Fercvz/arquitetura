using Bohrer.Core.Finishes;

namespace Bohrer.Core.Tests;

public class PlasterRuleTests
{
    private const double Bridge = 0.15;

    private static PlasterEdge Masonry(double length, bool inLine = false) => new(length, true, false, inLine);

    private static PlasterEdge Drywall(double length, bool inLine = false) => new(length, true, true, inLine);

    [Fact]
    public void Alvenaria_recebe_e_drywall_nao()
    {
        var result = PlasterRule.Apply(new[] { Masonry(3), Drywall(4), Masonry(3), Drywall(4) }, Bridge);

        Assert.Equal(new[] { true, false, true, false }, result);
    }

    [Fact]
    public void Ponta_de_drywall_em_linha_entre_paredes_rebocadas_recebe()
    {
        // Corredor: parede com porta, ponta de drywall de 9,5 cm, parede com porta, e o resto do contorno.
        var result = PlasterRule.Apply(new[] { Masonry(2), Drywall(0.095, inLine: true), Masonry(2, inLine: true), Masonry(1.2), Masonry(4.1), Masonry(1.2) }, Bridge);

        Assert.True(result[1]);
    }

    [Fact]
    public void Drywall_longo_em_linha_continua_sem_reboco()
    {
        var result = PlasterRule.Apply(new[] { Masonry(2), Drywall(1.5, inLine: true), Masonry(2, inLine: true), Masonry(1.2) }, Bridge);

        Assert.False(result[1]);
    }

    [Fact]
    public void Ponta_de_drywall_num_canto_nao_recebe()
    {
        var result = PlasterRule.Apply(new[] { Masonry(2), Drywall(0.095), Masonry(2), Masonry(1.2) }, Bridge);

        Assert.False(result[1]);
    }

    [Fact]
    public void Ponta_de_drywall_ao_lado_de_outro_drywall_nao_recebe()
    {
        var result = PlasterRule.Apply(new[] { Masonry(2), Drywall(0.095, inLine: true), Drywall(2, inLine: true), Masonry(1.2) }, Bridge);

        Assert.False(result[1]);
    }

    [Fact]
    public void Trecho_sem_parede_nao_recebe()
    {
        var result = PlasterRule.Apply(new[] { Masonry(2), new PlasterEdge(0.5, false, false, false), Masonry(2) }, Bridge);

        Assert.False(result[1]);
    }
}
