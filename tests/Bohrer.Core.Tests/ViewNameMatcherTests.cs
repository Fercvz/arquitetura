using Bohrer.Core.Storeys;

namespace Bohrer.Core.Tests;

public class ViewNameMatcherTests
{
    private static readonly string[] TypicalTower =
    {
        "COBERTURA", "27º PAV. TIPO", "26º PAV. TIPO", "3º PAV. TIPO", "2º PAV. TIPO", "1º PAV. TIPO",
    };

    private static string? Find(string viewName, params string[] storeys)
    {
        var index = ViewNameMatcher.FindStorey(viewName, storeys);
        return index < 0 ? null : storeys[index];
    }

    [Theory]
    [InlineData("3D-IFC-PAV02-OPC01", "2º PAV. TIPO")]
    [InlineData("3D-IFC-PAV03-OPC02", "3º PAV. TIPO")]
    [InlineData("3D-IFC-PAV27-OPC01", "27º PAV. TIPO")]
    [InlineData("3D IFC - 2 PAV", "2º PAV. TIPO")]
    [InlineData("3D-IFC-Cobertura", "COBERTURA")]
    public void Nome_abreviado_com_numero_encontra_o_pavimento(string viewName, string expected) =>
        Assert.Equal(expected, Find(viewName, TypicalTower));

    [Fact]
    public void Nome_por_extenso_vence_o_mais_longo() =>
        Assert.Equal("Forro Térreo", Find("3D-IFC - Forro Terreo", "Térreo", "Forro Térreo", "1º Pavimento"));

    [Fact]
    public void Acentos_e_ordinal_nao_atrapalham() =>
        Assert.Equal("1º Pavimento", Find("3D-IFC - 1 PAVIMENTO", "Térreo", "1º Pavimento"));

    [Fact]
    public void Numeros_soltos_do_nome_nao_contam()
    {
        // "3D" e "OPC01" têm números, mas não estão ao lado de uma palavra do pavimento.
        Assert.Null(Find("3D-IFC-GERAL-OPC01", TypicalTower));
    }

    [Fact]
    public void Dois_pavimentos_possiveis_nao_sugere_nenhum() =>
        Assert.Null(Find("3D-PAV02", "2º PAVIMENTO", "2º PAV. GARAGEM"));

    [Fact]
    public void Vista_sem_relacao_nao_sugere_nada() =>
        Assert.Null(Find("{3D}", TypicalTower));
}
