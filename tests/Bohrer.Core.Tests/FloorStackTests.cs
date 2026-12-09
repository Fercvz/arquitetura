using Bohrer.Core.Documentation;

namespace Bohrer.Core.Tests;

public class FloorStackTests
{
    private static readonly FloorStackRules Rules = new(new[] { "CONTRAPISO" }, new[] { "REVESTIMENTO", "PISO" }, 0.05 / 0.3048);

    private static double Cm(double centimeters) => centimeters / 30.48;

    private static FloorSlice Slice(long id, string type, double bottomCm, double topCm) => new(id, type, Cm(bottomCm), Cm(topCm));

    // Pavimento a +300 cm: laje de 12 cm, contrapiso de 4 cm e porcelanato de 1 cm.
    private static readonly FloorSlice Slab = Slice(1, "LAJE 12cm", 283, 295);
    private static readonly FloorSlice Screed = Slice(2, "Contrapiso 4cm", 295, 299);
    private static readonly FloorSlice Tile = Slice(3, "PISO - PORCELANATO 60x60", 299, 300);

    [Fact]
    public void Acha_revestimento_e_contrapiso_e_ignora_a_laje()
    {
        var result = FloorStack.Find(new[] { Tile, Slab, Screed }, Tile.Id, Rules);

        Assert.True(result.Found);
        Assert.Equal(Tile, result.Finish);
        Assert.Equal(Screed, result.Screed);
    }

    [Fact]
    public void Pavimento_de_baixo_nao_entra_no_pacote()
    {
        var below = new[] { Slice(10, "Contrapiso 4cm", -5, -1), Slice(11, "PISO - PORCELANATO", -1, 0) };

        var result = FloorStack.Find(below.Concat(new[] { Slab, Tile }).ToList(), Tile.Id, Rules);

        Assert.Equal(FloorStackProblem.NoScreed, result.Problem);
        Assert.DoesNotContain(result.Stack, slice => slice.Id >= 10);
    }

    [Fact]
    public void So_um_piso_no_ponto()
    {
        var result = FloorStack.Find(new[] { Screed }, Screed.Id, Rules);

        Assert.Equal(FloorStackProblem.SingleFloor, result.Problem);
    }

    [Fact]
    public void Contrapiso_sem_revestimento_em_cima()
    {
        var result = FloorStack.Find(new[] { Slab, Screed }, Screed.Id, Rules);

        Assert.Equal(FloorStackProblem.NoFinish, result.Problem);
    }

    [Fact]
    public void Contrapiso_tem_prioridade_sobre_a_palavra_piso()
    {
        Assert.True(Rules.IsScreed("CONTRAPISO"));
        Assert.False(Rules.IsFinish("CONTRAPISO"));
        Assert.True(Rules.IsFinish("Revestimento cerâmico"));
    }

    [Fact]
    public void Palavras_sem_diferenca_de_acento_ou_maiuscula()
    {
        var rules = Rules with { FinishKeywords = new[] { "CERÂMICA" } };

        Assert.True(rules.IsFinish("piso ceramica 45x45"));
    }

    [Fact]
    public void Folga_entre_revestimento_e_contrapiso_dentro_do_limite()
    {
        var floating = Slice(3, "PISO VINÍLICO", 300, 300.5);

        var result = FloorStack.Find(new[] { Slab, Screed, floating }, floating.Id, Rules);

        Assert.True(result.Found);
        Assert.Equal(Screed, result.Screed);
    }

    [Fact]
    public void Dois_contrapisos_usa_o_mais_baixo()
    {
        var regularization = Slice(4, "CONTRAPISO REGULARIZAÇÃO", 293, 295);

        var result = FloorStack.Find(new[] { Slab, regularization, Screed, Tile }, Tile.Id, Rules);

        Assert.Equal(regularization, result.Screed);
    }

    [Fact]
    public void Clique_no_contrapiso_tambem_acha_o_par()
    {
        var result = FloorStack.Find(new[] { Slab, Screed, Tile }, Screed.Id, Rules);

        Assert.True(result.Found);
        Assert.Equal(Tile, result.Finish);
    }
}
