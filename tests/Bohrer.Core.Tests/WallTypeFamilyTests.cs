using Bohrer.Core.Finishes;

namespace Bohrer.Core.Tests;

public class WallTypeFamilyTests
{
    private const double Max = 5;

    [Theory]
    [InlineData("ENCHIMENTO - 2cm", "ENCHIMENTO")]
    [InlineData("ENCHIMENTO - 5.5cm", "ENCHIMENTO")]
    [InlineData("DRYWALL - 9,5 cm", "DRYWALL")]
    [InlineData("PINTURA COR BRANCO - 0.5cm", "PINTURA COR BRANCO")]
    [InlineData("ALVENARIA DE BLOCO CERAMICO - 19cm", "ALVENARIA DE BLOCO CERAMICO")]
    [InlineData("Parede 15 mm gesso", "PAREDE GESSO")]
    [InlineData("12cm", "")]
    public void Familia_e_o_nome_sem_as_medidas(string name, string key) =>
        Assert.Equal(key, WallTypeFamily.Key(name));

    [Fact]
    public void Tipo_fino_de_familia_com_tipo_grosso_e_parede_base()
    {
        var thin = WallTypeFamily.ThinBases(new[]
        {
            ("ENCHIMENTO - 2cm", 2.0),
            ("ENCHIMENTO - 5cm", 5.0),
            ("ENCHIMENTO - 20cm", 20.0),
            ("REBOCO - 1.5cm", 1.5),
            ("REBOCO - 2.5cm", 2.5),
            ("PINTURA COR BRANCO - 0.5cm", 0.5),
            ("ALVENARIA - 14cm", 14.0),
        }, Max);

        Assert.Equal(new[] { "ENCHIMENTO - 2cm", "ENCHIMENTO - 5cm" }, thin.OrderBy(name => name));
    }

    [Fact]
    public void Nome_so_de_medida_nao_forma_familia()
    {
        var thin = WallTypeFamily.ThinBases(new[] { ("2cm", 2.0), ("20cm", 20.0) }, Max);

        Assert.Empty(thin);
    }
}
