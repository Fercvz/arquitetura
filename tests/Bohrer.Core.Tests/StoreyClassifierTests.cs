using Bohrer.Core.Storeys;

namespace Bohrer.Core.Tests;

public class StoreyClassifierTests
{
    private const long Terreo = 1;
    private const long Primeiro = 2;
    private const long Segundo = 3;
    private const long ForroTerreo = 10;

    private static double M(double meters) => meters / 0.3048;

    private static LevelInfo[] Levels(bool markStoreys = true) => new[]
    {
        new LevelInfo(Segundo, "2º Pavimento", M(6.12), markStoreys),
        new LevelInfo(Terreo, "Térreo", M(0), markStoreys),
        new LevelInfo(ForroTerreo, "Forro Térreo", M(2.80), false),
        new LevelInfo(Primeiro, "1º Pavimento", M(3.06), markStoreys),
    };

    private static StoreyClassifier Classifier(StoreyClassifierOptions? options = null) => new(Levels(), options);

    private static ElementInfo Element(double minMeters, double maxMeters, long? level, bool associationOnly = false) =>
        new(99, M(minMeters), M(maxMeters), level, associationOnly);

    [Fact]
    public void Nivel_auxiliar_pertence_ao_pavimento_de_baixo()
    {
        var classifier = Classifier();

        Assert.Equal(Terreo, classifier.StoreyOfLevel(ForroTerreo)?.Id);
        Assert.Equal(Primeiro, classifier.StoreyOfLevel(Primeiro)?.Id);
        Assert.Null(classifier.StoreyOfLevel(404));
    }

    [Fact]
    public void Nivel_marcado_colado_no_pavimento_e_auxiliar_dele()
    {
        const long AuxEscada = 20;
        var classifier = new StoreyClassifier(Levels().Append(new LevelInfo(AuxEscada, "AUX-ESCADA", M(3.085), true)));

        Assert.DoesNotContain(classifier.Storeys, storey => storey.Id == AuxEscada);
        Assert.Equal(Primeiro, classifier.StoreyOfLevel(AuxEscada)?.Id);
        Assert.Equal(Primeiro, classifier.Classify(Element(3.085, 4.5, AuxEscada)).StoreyId);
        var merged = Assert.Single(classifier.MergedLevels);
        Assert.Equal((AuxEscada, Primeiro), (merged.Level.Id, merged.Storey.Id));
    }

    [Fact]
    public void Forro_logo_abaixo_do_piso_de_cima_nao_junta_os_pavimentos()
    {
        var classifier = new StoreyClassifier(Levels(markStoreys: false));

        Assert.Empty(classifier.MergedLevels);
        Assert.Equal(4, classifier.Storeys.Count);
    }

    [Fact]
    public void Parede_do_terreo_fica_no_terreo_pelo_vinculo()
    {
        var result = Classifier().Classify(Element(0, 3.06, Terreo));

        Assert.Equal(Terreo, result.StoreyId);
        Assert.Equal(AssignmentReason.Association, result.Reason);
    }

    [Fact]
    public void Cantoneira_de_forro_vinculada_ao_nivel_de_cima_fica_no_pavimento_de_baixo()
    {
        var result = Classifier().Classify(Element(2.60, 2.65, Primeiro));

        Assert.Equal(Terreo, result.StoreyId);
        Assert.Equal(AssignmentReason.Geometry, result.Reason);
    }

    [Fact]
    public void Laje_do_pavimento_de_cima_segue_o_vinculo_quando_a_categoria_e_somente_vinculo()
    {
        var result = Classifier().Classify(Element(2.90, 3.06, Primeiro, associationOnly: true));

        Assert.Equal(Primeiro, result.StoreyId);
        Assert.Equal(AssignmentReason.Association, result.Reason);
    }

    [Fact]
    public void Tolerancia_no_topo_impede_que_elemento_rente_ao_nivel_de_cima_desca()
    {
        var result = Classifier().Classify(Element(2.90, 3.06, Primeiro));

        Assert.Equal(Primeiro, result.StoreyId);
    }

    [Fact]
    public void Sem_tolerancia_no_topo_elemento_rente_ao_nivel_de_cima_desce()
    {
        var options = new StoreyClassifierOptions { TopTolerance = 0 };

        var result = Classifier(options).Classify(Element(2.90, 3.06, Primeiro));

        Assert.Equal(Terreo, result.StoreyId);
        Assert.Equal(AssignmentReason.Geometry, result.Reason);
    }

    [Fact]
    public void Elemento_que_atravessa_pavimentos_fica_so_no_nivel_vinculado()
    {
        var result = Classifier().Classify(Element(0, 9, Terreo));

        Assert.Equal(Terreo, result.StoreyId);
        Assert.Equal(AssignmentReason.Association, result.Reason);
    }

    [Fact]
    public void Elemento_de_nivel_auxiliar_vai_para_o_pavimento_abaixo_desse_nivel()
    {
        var result = Classifier().Classify(Element(2.80, 3.30, ForroTerreo));

        Assert.Equal(Terreo, result.StoreyId);
        Assert.Equal(AssignmentReason.Association, result.Reason);
    }

    [Fact]
    public void Elemento_sem_vinculo_vai_para_o_pavimento_da_sua_base()
    {
        var result = Classifier().Classify(Element(4.0, 7.0, null));

        Assert.Equal(Primeiro, result.StoreyId);
        Assert.Equal(AssignmentReason.Base, result.Reason);
    }

    [Fact]
    public void Vinculo_com_nivel_desconhecido_usa_a_base()
    {
        var result = Classifier().Classify(Element(3.5, 7.0, 12345));

        Assert.Equal(Primeiro, result.StoreyId);
        Assert.Equal(AssignmentReason.Base, result.Reason);
    }

    [Fact]
    public void Elemento_apoiado_no_pavimento_e_desse_pavimento_mesmo_com_vinculo_errado()
    {
        var result = Classifier().Classify(Element(3.06, 4.0, Terreo));

        Assert.Equal(Primeiro, result.StoreyId);
        Assert.Equal(AssignmentReason.Geometry, result.Reason);
    }

    [Fact]
    public void Elemento_acima_do_ultimo_pavimento_pertence_ao_ultimo()
    {
        var result = Classifier().Classify(Element(6.5, 20, null));

        Assert.Equal(Segundo, result.StoreyId);
        Assert.Equal(AssignmentReason.Geometry, result.Reason);
    }

    [Fact]
    public void Elemento_abaixo_do_primeiro_pavimento_sem_vinculo_vai_para_o_primeiro()
    {
        var result = Classifier().Classify(Element(-3, -1, null));

        Assert.Equal(Terreo, result.StoreyId);
        Assert.Equal(AssignmentReason.Base, result.Reason);
    }

    [Fact]
    public void Somente_niveis_marcados_como_pavimento_sao_usados()
    {
        var classifier = Classifier();

        Assert.False(classifier.UsingAllLevels);
        Assert.Equal(new[] { Terreo, Primeiro, Segundo }, classifier.Storeys.Select(s => s.Id));
    }

    [Fact]
    public void Sem_nenhum_pavimento_marcado_usa_todos_os_niveis()
    {
        var classifier = new StoreyClassifier(Levels(markStoreys: false));

        Assert.True(classifier.UsingAllLevels);
        Assert.Equal(4, classifier.Storeys.Count);
    }

    [Fact]
    public void Encontra_o_pavimento_de_cima()
    {
        var classifier = Classifier();

        Assert.Equal(Primeiro, classifier.GetUpperStorey(Terreo)?.Id);
        Assert.Null(classifier.GetUpperStorey(Segundo));
    }

    [Fact]
    public void Modelo_sem_niveis_gera_erro()
    {
        Assert.Throws<ArgumentException>(() => new StoreyClassifier(Array.Empty<LevelInfo>()));
    }
}
