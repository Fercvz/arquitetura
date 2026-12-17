using Bohrer.Core.Help;
using Xunit;

namespace Bohrer.Core.Tests;

public class HelpCatalogTests
{
    // Mesmas chaves do IconKeys do plugin (o Core não referencia o Revit).
    private static readonly HashSet<string> IconKeys = new()
    {
        "logo", "logo-tile", "create-views", "isolate-storey", "isolate-batch", "restore-view", "report", "parameter-check",
        "hide-links", "show-links", "finish-layers", "ceiling-trims", "spot-elevation", "settings", "help",
    };

    [Fact]
    public void Abre_na_aba_Inicio()
    {
        var first = HelpCatalog.Topics[0];
        Assert.True(first.IsOverview);
        Assert.Equal("Início", first.Tab);
        Assert.Single(HelpCatalog.Topics, topic => topic.IsOverview);
    }

    [Fact]
    public void Ids_e_abas_nao_se_repetem()
    {
        Assert.Equal(HelpCatalog.Topics.Count, HelpCatalog.Topics.Select(topic => topic.Id).Distinct().Count());
        Assert.Equal(HelpCatalog.Topics.Count, HelpCatalog.Topics.Select(topic => topic.Tab).Distinct().Count());
    }

    [Fact]
    public void Cada_botao_tem_passo_a_passo_regras_e_onde_funciona()
    {
        foreach (var topic in HelpCatalog.Topics.Where(topic => !topic.IsOverview))
        {
            Assert.False(string.IsNullOrWhiteSpace(topic.Purpose), topic.Id);
            Assert.False(string.IsNullOrWhiteSpace(topic.Panel), topic.Id);
            Assert.False(string.IsNullOrWhiteSpace(topic.Where), topic.Id);
            Assert.NotEmpty(topic.Steps);
            Assert.True(topic.Rules.Count + topic.RulesInOrder.Count + topic.RuleGroups.Count > 0, topic.Id);
        }
    }

    [Fact]
    public void Icones_existem()
    {
        foreach (var topic in HelpCatalog.Topics)
            Assert.Contains(topic.Icon, IconKeys);
    }

    [Fact]
    public void Marcacao_de_todos_os_textos_fecha()
    {
        foreach (var topic in HelpCatalog.Topics)
        foreach (var text in topic.AllTexts)
            Assert.True(InlineMarkup.IsBalanced(text), $"{topic.Id}: {text}");
    }

    [Fact]
    public void Regras_em_ordem_tem_frase_de_abertura()
    {
        foreach (var topic in HelpCatalog.Topics.Where(topic => topic.RulesInOrder.Count > 0))
            Assert.False(string.IsNullOrWhiteSpace(topic.RulesIntro), topic.Id);
    }
}

public class InlineMarkupTests
{
    [Fact]
    public void Texto_sem_marcacao_vira_um_trecho()
    {
        var runs = InlineMarkup.Parse("Clique em Criar.");
        Assert.Equal(new[] { new InlineRun("Clique em Criar.", InlineStyle.Normal) }, runs);
    }

    [Fact]
    public void Negrito_italico_e_codigo()
    {
        var runs = InlineMarkup.Parse("Use **Salvar**, *Rooms* e `%AppData%\\Bohrer`.");
        Assert.Equal(new[]
        {
            new InlineRun("Use ", InlineStyle.Normal),
            new InlineRun("Salvar", InlineStyle.Bold),
            new InlineRun(", ", InlineStyle.Normal),
            new InlineRun("Rooms", InlineStyle.Italic),
            new InlineRun(" e ", InlineStyle.Normal),
            new InlineRun("%AppData%\\Bohrer", InlineStyle.Code),
            new InlineRun(".", InlineStyle.Normal),
        }, runs);
    }

    [Fact]
    public void Marcador_sem_par_fica_como_texto()
    {
        Assert.Equal("2 * 3", InlineMarkup.Plain("2 * 3"));
        Assert.False(InlineMarkup.IsBalanced("2 * 3"));
        Assert.True(InlineMarkup.IsBalanced("**ok** e *ok*"));
    }

    [Fact]
    public void Plain_tira_os_marcadores()
    {
        Assert.Equal("Isolar › Isolar Pavimento", InlineMarkup.Plain("**Isolar** › **Isolar Pavimento**"));
    }
}
