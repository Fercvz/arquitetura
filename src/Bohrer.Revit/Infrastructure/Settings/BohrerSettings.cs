using System.Text.Encodings.Web;
using System.Text.Json;
using Bohrer.Revit.Infrastructure.Logging;

namespace Bohrer.Revit.Infrastructure.Settings;

/// <summary>Preferências do usuário, gravadas em %AppData%\Bohrer\settings.json.</summary>
public sealed class BohrerSettings
{
    public IsolateStoreySettings IsolateStorey { get; set; } = new();

    public ParameterCheckSettings ParameterCheck { get; set; } = new();

    public FinishLayerSettings FinishLayers { get; set; } = new();

    public CreateViewsSettings CreateViews { get; set; } = new();

    public SpotElevationSettings SpotElevation { get; set; } = new();
}

/// <summary>Cota de nível NA/NO: como reconhecer o contrapiso e o revestimento pelo nome do tipo de piso.</summary>
public sealed class SpotElevationSettings
{
    /// <summary>Piso de baixo (NO = base dele): o tipo contém uma destas palavras.</summary>
    public List<string> ScreedKeywords { get; set; } = new() { "CONTRAPISO" };

    /// <summary>Piso de cima (NA = topo dele): o tipo contém uma destas palavras e não é contrapiso.</summary>
    public List<string> FinishKeywords { get; set; } = new() { "REVESTIMENTO", "ACABAMENTO", "PISO" };

    /// <summary>Folga máxima entre pisos empilhados (o pavimento de baixo fica de fora).</summary>
    public double MaxGapCm { get; set; } = 5;

    /// <summary>Prefixo da cota de cima, usado quando o tipo da cota não tem o indicador de topo.</summary>
    public string UpperPrefix { get; set; } = "NA ";

    /// <summary>Prefixo da cota de baixo, usado quando o tipo da cota não tem o indicador de base.</summary>
    public string LowerPrefix { get; set; } = "NO ";
}

public sealed class CreateViewsSettings
{
    /// <summary>Parâmetro de texto das vistas que organiza o navegador de projeto em pastas.</summary>
    public string BrowserFolderParameter { get; set; } = "Etapas do Projeto";

    /// <summary>Última pasta escolhida (vale para o próximo uso, se existir no modelo).</summary>
    public string? LastFolder { get; set; }

    /// <summary>Último modelo de vista escolhido, pelo nome.</summary>
    public string? LastTemplate { get; set; }
}

public sealed class FinishLayerSettings
{
    /// <summary>Paredes até esta espessura são camadas de acabamento (reboco, pintura, porcelanato...).</summary>
    public double MaxLayerThicknessCm { get; set; } = 5;

    /// <summary>Paredes cujo tipo contém um destes textos não recebem reboco, só pintura.</summary>
    public List<string> NoPlasterKeywords { get; set; } = new() { "DRYWALL" };

    /// <summary>
    /// Parâmetros copiados do ambiente para as camadas. Se o ambiente não tiver valor num parâmetro com "AMBIENTE"
    /// no nome, vale o nome do ambiente.
    /// </summary>
    public List<string> CopyParameters { get; set; } = new() { "PL-SETOR", "PL-APARTAMENTO", "PL-AMBIENTE" };

    /// <summary>Última escolha por nome de ambiente (ex.: "SALA"), para preencher a tabela nos outros pavimentos.</summary>
    public Dictionary<string, RoomFinishChoice> ByRoomName { get; set; } = new();
}

/// <summary>Camadas escolhidas para um ambiente. Os tipos são gravados pelo nome.</summary>
public sealed class RoomFinishChoice
{
    public string? Plaster { get; set; }

    public double? PlasterHeightCm { get; set; }

    public string? Paint { get; set; }

    public bool PaintToCeiling { get; set; } = true;

    public double? PaintHeightCm { get; set; }

    public string? Baseboard { get; set; }
}

public sealed class ParameterCheckSettings
{
    /// <summary>Parâmetros marcados na primeira vez (depois vale a última seleção).</summary>
    public List<string> DefaultParameters { get; set; } = new() { "PL-MATERIAL", "PL-MATERIAL_02", "PL-SETOR", "PL-APARTAMENTO" };

    /// <summary>Última seleção feita na janela. Nula até a primeira vez.</summary>
    public List<string>? LastSelection { get; set; }

    /// <summary>Nome da vista criada; {0} é o nome do parâmetro.</summary>
    public string ViewNameFormat { get; set; } = "3D-IFC-SEM {0}";

    /// <summary>Parâmetro de vista que organiza o navegador de projeto, e o valor gravado nas vistas criadas.</summary>
    public string BrowserFolderParameter { get; set; } = "Etapas do Projeto";

    public string BrowserFolderValue { get; set; } = "13 - COMPATIBILIZAÇÃO";
}

public sealed class IsolateStoreySettings
{
    /// <summary>Distância mínima abaixo do pavimento de cima para um elemento contar como "entre os pavimentos".</summary>
    public double TopToleranceCm { get; set; } = 10;

    /// <summary>Folga aceita abaixo da cota do pavimento.</summary>
    public double BottomToleranceCm { get; set; } = 1;

    /// <summary>
    /// Categorias que seguem somente o nível vinculado e ignoram a posição (nomes do enum BuiltInCategory).
    /// Padrão: Pisos, Vigas, Fundações e Telhados.
    /// </summary>
    public List<string> AssociationOnlyCategories { get; set; } = new()
    {
        "OST_Floors",
        "OST_StructuralFraming",
        "OST_StructuralFoundation",
        "OST_Roofs",
    };
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static BohrerSettings Load()
    {
        try
        {
            if (File.Exists(BohrerPaths.SettingsFile))
                return JsonSerializer.Deserialize<BohrerSettings>(File.ReadAllText(BohrerPaths.SettingsFile), JsonOptions) ?? new BohrerSettings();
        }
        catch (Exception ex)
        {
            Log.Warn($"Não foi possível ler {BohrerPaths.SettingsFile}; usando os valores padrão. {ex.Message}");
        }

        return new BohrerSettings();
    }

    public static void Save(BohrerSettings settings)
    {
        try
        {
            Directory.CreateDirectory(BohrerPaths.Root);
            File.WriteAllText(BohrerPaths.SettingsFile, JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch (Exception ex)
        {
            Log.Warn($"Não foi possível gravar {BohrerPaths.SettingsFile}. {ex.Message}");
        }
    }
}
