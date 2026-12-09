using System.Text.Json;
using Bohrer.Core.Parameters;

namespace Bohrer.Core.Tests;

public class CategorySelectionTests
{
    [Fact]
    public void Padrao_marca_so_onde_a_categoria_tem_o_parametro()
    {
        var selection = new CategorySelection();

        Assert.True(selection.IsChecked("PL-MATERIAL", "OST_Floors", hasParameter: true));
        Assert.False(selection.IsChecked("PL-MATERIAL", "OST_Doors", hasParameter: false));
    }

    [Fact]
    public void Desmarcar_onde_tem_o_parametro_guarda_a_excecao()
    {
        var selection = new CategorySelection();
        selection.Set("PL-MATERIAL", "OST_Rooms", isChecked: false, hasParameter: true);

        Assert.False(selection.IsChecked("PL-MATERIAL", "OST_Rooms", hasParameter: true));
        Assert.True(selection.IsChecked("PL-MATERIAL", "OST_Walls", hasParameter: true));
        Assert.True(selection.IsChecked("PL-SETOR", "OST_Rooms", hasParameter: true));
        Assert.Equal(new[] { "OST_Rooms" }, selection.Excluded["PL-MATERIAL"]);
        Assert.Empty(selection.Included);
    }

    [Fact]
    public void Marcar_onde_nao_tem_o_parametro_guarda_a_excecao()
    {
        var selection = new CategorySelection();
        selection.Set("PL-MATERIAL", "OST_Doors", isChecked: true, hasParameter: false);

        Assert.True(selection.IsChecked("pl-material", "ost_doors", hasParameter: false));
        Assert.Equal(new[] { "OST_Doors" }, selection.Included["PL-MATERIAL"]);
        Assert.Empty(selection.Excluded);
    }

    [Fact]
    public void Voltar_ao_padrao_limpa_o_parametro()
    {
        var selection = new CategorySelection();
        selection.Set("PL-MATERIAL", "OST_Rooms", isChecked: false, hasParameter: true);
        selection.Set("pl-material", "ost_rooms", isChecked: true, hasParameter: true);
        selection.Set("PL-MATERIAL", "OST_Doors", isChecked: true, hasParameter: false);
        selection.Set("PL-MATERIAL", "OST_Doors", isChecked: false, hasParameter: false);

        Assert.Empty(selection.Excluded);
        Assert.Empty(selection.Included);
    }

    [Fact]
    public void Sobrevive_a_gravacao_em_json()
    {
        var selection = new CategorySelection();
        selection.Set("PL-SETOR", "OST_Doors", isChecked: false, hasParameter: true);
        selection.Set("PL-SETOR", "CurtainWall", isChecked: false, hasParameter: true);
        selection.Set("PL-MATERIAL", "OST_Windows", isChecked: true, hasParameter: false);

        var copy = JsonSerializer.Deserialize<CategorySelection>(JsonSerializer.Serialize(selection))!;

        Assert.False(copy.IsChecked("pl-setor", "OST_DOORS", hasParameter: true));
        Assert.False(copy.IsChecked("PL-SETOR", "CurtainWall", hasParameter: true));
        Assert.True(copy.IsChecked("PL-SETOR", "OST_Walls", hasParameter: true));
        Assert.True(copy.IsChecked("PL-MATERIAL", "OST_Windows", hasParameter: false));
    }

    [Fact]
    public void Le_o_json_antigo_so_com_excluidos()
    {
        var copy = JsonSerializer.Deserialize<CategorySelection>("""{"Excluded":{"PL-MATERIAL":["OST_Ceilings"]}}""")!;

        Assert.False(copy.IsChecked("PL-MATERIAL", "OST_Ceilings", hasParameter: true));
        Assert.True(copy.IsChecked("PL-MATERIAL", "OST_Floors", hasParameter: true));
    }
}
