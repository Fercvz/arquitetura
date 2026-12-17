namespace Bohrer.Revit.Features.Detailing.CeilingTrims;

/// <summary>
/// Tabicas e cantoneiras (gravado no modelo, em Configurações › Tabicas e Cantoneiras): como é cada peça, o que fecha a borda do forro
/// e o que as peças recebem.
/// </summary>
public sealed class CeilingTrimSettings
{
    public TrimStyleSettings Tabica { get; set; } = TrimStyleSettings.DefaultTabica();

    public TrimStyleSettings Cantoneira { get; set; } = TrimStyleSettings.DefaultCantoneira();

    /// <summary>Modelo Genérico conta como sanca (fecha a borda do forro) se o nome da família ou do tipo tiver uma destas palavras.</summary>
    public List<string> SancaKeywords { get; set; } = new() { "SANCA" };

    /// <summary>Parâmetros copiados do forro (ou do ambiente embaixo dele) para as peças.</summary>
    public List<string> CopyParameters { get; set; } = new() { "PL-SETOR", "PL-APARTAMENTO", "PL-AMBIENTE" };

    /// <summary>
    /// A borda que não encosta em nada (desnível sem a sanca no modelo, borda livre) também recebe peça. Só fica sem peça
    /// onde o forro encosta em outro forro na mesma altura.
    /// </summary>
    public bool FreeEdges { get; set; } = true;

    /// <summary>Último acabamento escolhido por tipo de forro: é o que a tabela sugere para os forros sem peças.</summary>
    public Dictionary<string, TrimFinish> FinishByCeilingType { get; set; } = new();

    public TrimStyleSettings Style(TrimFinish finish) => finish == TrimFinish.Tabica ? Tabica : Cantoneira;

    public TrimFinish SuggestedFinish(string ceilingType) =>
        FinishByCeilingType.FirstOrDefault(pair => string.Equals(pair.Key, ceilingType, StringComparison.CurrentCultureIgnoreCase)).Value;

    public void RememberFinish(string ceilingType, TrimFinish finish)
    {
        foreach (var key in FinishByCeilingType.Keys.Where(key => string.Equals(key, ceilingType, StringComparison.CurrentCultureIgnoreCase)).ToList())
            FinishByCeilingType.Remove(key);
        FinishByCeilingType[ceilingType] = finish;
    }
}

/// <summary>
/// Uma peça (tabica ou cantoneira): o nome da família criada, o perfil e o tipo dele (subperfil), o material e a posição
/// do perfil na aresta de cima do forro, como no Sweep feito à mão.
/// </summary>
public sealed class TrimStyleSettings
{
    /// <summary>Nome da família criada no modelo (Modelo Genérico baseado em linha).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Família de perfil (Profile) usada na seção da peça.</summary>
    public string ProfileFamily { get; set; } = string.Empty;

    /// <summary>Tipo da família de perfil. Vazio: o primeiro tipo.</summary>
    public string ProfileType { get; set; } = string.Empty;

    /// <summary>Material da peça. Vazio ou fora do modelo: sem material (Por categoria).</summary>
    public string Material { get; set; } = string.Empty;

    /// <summary>Subcategoria de Modelo Genérico da peça (controle de visibilidade).</summary>
    public string Subcategory { get; set; } = "CANTONEIRA/ TABICA";

    /// <summary>Deslocamento horizontal do perfil (positivo: para dentro do forro), em cm.</summary>
    public double HorizontalOffsetCm { get; set; }

    /// <summary>Deslocamento vertical do perfil (positivo: para cima), em cm, a partir da aresta de cima do forro.</summary>
    public double VerticalOffsetCm { get; set; }

    public double AngleDegrees { get; set; }

    /// <summary>Perfil espelhado.</summary>
    public bool Flipped { get; set; }

    public static TrimStyleSettings DefaultTabica() => new()
    {
        Name = "TABICA P/ FORRO DE GESSO",
        ProfileFamily = "PL-TABICA FORRO DE GESSO",
        Material = "CHAPA DE AÇO GALVANIZADO COM PINTURA BRANCA",
        HorizontalOffsetCm = 2.2,
        VerticalOffsetCm = -5,
    };

    public static TrimStyleSettings DefaultCantoneira() => new()
    {
        Name = "CANTONEIRA P/ FORRO DE GESSO",
        ProfileFamily = "PL-CANTONEIRA FORRO DE GESSO",
        Material = "CHAPA DE AÇO GALVANIZADO COM PINTURA BRANCA",
        HorizontalOffsetCm = 0,
        VerticalOffsetCm = -5,
    };

    public TrimStyleSettings Copy() => (TrimStyleSettings)MemberwiseClone();
}
