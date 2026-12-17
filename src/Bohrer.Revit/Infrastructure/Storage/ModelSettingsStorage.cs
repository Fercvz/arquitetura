using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Bohrer.Core.Parameters;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.Settings;

namespace Bohrer.Revit.Infrastructure.Storage;

/// <summary>Configurações do Bohrer que ficam dentro do modelo e valem para todos que abrem o arquivo.</summary>
public sealed class ModelSettings
{
    /// <summary>Categorias conferidas por parâmetro no botão Parâmetro.</summary>
    public CategorySelection ParameterCategories { get; set; } = new();

    /// <summary>Camadas: o padrão que o botão "Aplicar padrão" copia para os ambientes marcados. Nulo: sem padrão.</summary>
    public RoomFinishChoice? FinishDefault { get; set; }

    /// <summary>
    /// Camadas: o que cada tipo de parede base recebe, pelo nome do tipo. Só ficam gravados os tipos que fogem da
    /// regra padrão (<see cref="WallFinishRule"/>).
    /// </summary>
    public Dictionary<string, WallFinishRule> WallFinishRules { get; set; } = new();

    /// <summary>Cota de nível: as palavras que reconhecem o contrapiso e o revestimento. Nulo: as do usuário.</summary>
    public SpotElevationSettings? SpotElevation { get; set; }

    /// <summary>Tabicas e cantoneiras: as peças, as sancas e os parâmetros copiados. Nulo: os valores padrão.</summary>
    public Features.Detailing.CeilingTrims.CeilingTrimSettings? CeilingTrims { get; set; }
}

/// <summary>
/// O que a face de uma parede base recebe. Padrão: tudo, menos reboco nos tipos de drywall (palavras das
/// preferências, ex.: "DRYWALL"). Pilares recebem tudo.
/// </summary>
public sealed class WallFinishRule
{
    public static WallFinishRule All { get; } = new();

    public bool Plaster { get; set; } = true;

    public bool Paint { get; set; } = true;

    public bool Baseboard { get; set; } = true;

    public bool SameAs(WallFinishRule other) => Plaster == other.Plaster && Paint == other.Paint && Baseboard == other.Baseboard;

    public override string ToString() =>
        string.Join(", ", new[] { Plaster ? "reboco" : null, Paint ? "pintura" : null, Baseboard ? "rodapé" : null }.OfType<string>()) is { Length: > 0 } text
            ? text
            : "nada";
}

/// <summary>
/// Grava as <see cref="ModelSettings"/> num elemento de dados (DataStorage) do .rvt, em JSON (Extensible Storage).
/// </summary>
internal static class ModelSettingsStorage
{
    private static readonly Guid SchemaGuid = new("C4A1E6F2-7B39-4D8E-9F05-2A6D3B8C1E47");
    private const string SchemaName = "BohrerModelSettings";
    private const string FieldName = "Json";

    public static ModelSettings Load(Document document)
    {
        if (Schema.Lookup(SchemaGuid) is not { } schema || Find(document, schema) is not { } storage)
            return new ModelSettings();

        try
        {
            return JsonSerializer.Deserialize<ModelSettings>(storage.GetEntity(schema).Get<string>(FieldName)) ?? new ModelSettings();
        }
        catch (Exception ex)
        {
            Log.Warn($"Configurações do Bohrer no modelo ilegíveis; usando os valores padrão. {ex.Message}");
            return new ModelSettings();
        }
    }

    /// <summary>Exige transação aberta.</summary>
    public static void Save(Document document, ModelSettings settings)
    {
        var schema = GetOrCreateSchema();
        var storage = Find(document, schema);
        if (storage is null)
        {
            storage = DataStorage.Create(document);
        }
        else if (document.IsWorkshared
                 && WorksharingUtils.GetCheckoutStatus(document, storage.Id, out var owner) == CheckoutStatus.OwnedByOtherUser)
        {
            throw new UserMessageException(
                $"As configurações do Bohrer neste modelo estão emprestadas para {owner}. Peça para sincronizar e tente de novo.");
        }

        var entity = new Entity(schema);
        entity.Set(FieldName, JsonSerializer.Serialize(settings));
        storage.SetEntity(entity);
    }

    private static DataStorage? Find(Document document, Schema schema) =>
        new FilteredElementCollector(document)
            .OfClass(typeof(DataStorage))
            .WherePasses(new ExtensibleStorageFilter(SchemaGuid))
            .Cast<DataStorage>()
            .FirstOrDefault(element => element.GetEntity(schema).IsValid());

    private static Schema GetOrCreateSchema()
    {
        var existing = Schema.Lookup(SchemaGuid);
        if (existing is not null)
            return existing;

        var builder = new SchemaBuilder(SchemaGuid);
        builder.SetSchemaName(SchemaName);
        builder.SetDocumentation("Configurações do plugin Bohrer gravadas no modelo (JSON).");
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Public);
        builder.AddSimpleField(FieldName, typeof(string));
        return builder.Finish();
    }
}
