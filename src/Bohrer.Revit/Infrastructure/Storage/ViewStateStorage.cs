using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Bohrer.Revit.Infrastructure.Logging;

namespace Bohrer.Revit.Infrastructure.Storage;

/// <summary>
/// Guarda, dentro do próprio .rvt (Extensible Storage), o que cada função do Bohrer ocultou em cada vista.
/// Assim o plugin consegue desfazer só o que ele mesmo fez, preservando o que foi ocultado à mão,
/// e a informação vale para toda a equipe que abrir o arquivo.
/// </summary>
internal static class ViewStateStorage
{
    private static readonly Guid SchemaGuid = new("3E8B6C24-91D7-4F35-A2C9-6B1E0D7F4A58");
    private const string SchemaName = "BohrerViewState";
    private const string FieldName = "Json";

    public static HiddenElementsRecord? Get(View view, string featureKey) =>
        Read(view).Features.TryGetValue(featureKey, out var record) ? record : null;

    /// <summary>Grava (ou apaga, com <paramref name="record"/> nulo) o registro da função. Exige transação aberta.</summary>
    public static void Set(View view, string featureKey, HiddenElementsRecord? record)
    {
        var state = Read(view);
        if (record is null)
            state.Features.Remove(featureKey);
        else
            state.Features[featureKey] = record;

        var schema = GetOrCreateSchema();
        if (state.Features.Count == 0)
        {
            if (view.GetEntity(schema).IsValid())
                view.DeleteEntity(schema);
            return;
        }

        var entity = new Entity(schema);
        entity.Set(FieldName, JsonSerializer.Serialize(state));
        view.SetEntity(entity);
    }

    /// <summary>
    /// Volta a mostrar os elementos que a função ocultou nesta vista e apaga o registro.
    /// Elementos que já estão visíveis ou foram apagados são ignorados. Exige transação aberta.
    /// </summary>
    /// <returns>Quantidade de elementos reexibidos.</returns>
    public static int RestoreHiddenElements(View view, string featureKey)
    {
        var record = Get(view, featureKey);
        if (record is null)
            return 0;

        var document = view.Document;
        var ids = record.HiddenElementIds
            .Select(value => new ElementId(value))
            .Where(id => document.GetElement(id) is { } element && element.IsHidden(view))
            .ToList();

        if (ids.Count > 0)
            view.UnhideElements(ids);

        Set(view, featureKey, null);
        return ids.Count;
    }

    private static ViewState Read(View view)
    {
        var schema = Schema.Lookup(SchemaGuid);
        if (schema is null)
            return new ViewState();

        var entity = view.GetEntity(schema);
        if (!entity.IsValid())
            return new ViewState();

        try
        {
            return JsonSerializer.Deserialize<ViewState>(entity.Get<string>(FieldName)) ?? new ViewState();
        }
        catch (JsonException ex)
        {
            Log.Warn($"Dados do Bohrer inválidos na vista '{view.Name}'; serão recriados. {ex.Message}");
            return new ViewState();
        }
    }

    private static Schema GetOrCreateSchema()
    {
        var existing = Schema.Lookup(SchemaGuid);
        if (existing is not null)
            return existing;

        var builder = new SchemaBuilder(SchemaGuid);
        builder.SetSchemaName(SchemaName);
        builder.SetDocumentation("Elementos ocultados pelo plugin Bohrer nesta vista.");
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Public);
        builder.AddSimpleField(FieldName, typeof(string));
        return builder.Finish();
    }
}

internal sealed class ViewState
{
    public Dictionary<string, HiddenElementsRecord> Features { get; set; } = new();
}

internal sealed class HiddenElementsRecord
{
    public List<long> HiddenElementIds { get; set; } = new();

    /// <summary>Pavimento isolado, quando é um só (Isolar Pavimento).</summary>
    public long? StoreyId { get; set; }

    /// <summary>Pavimentos isolados, quando são vários (Criar Vistas). Vazio em registros antigos.</summary>
    public List<long>? StoreyIds { get; set; }

    /// <summary>Nome para mostrar (ex.: "TÉRREO" ou "TÉRREO + 1º PAV").</summary>
    public string? StoreyName { get; set; }

    public DateTime AppliedAt { get; set; }

    /// <summary>Todos os pavimentos isolados, nos registros novos e nos antigos.</summary>
    public IReadOnlyList<long> GetStoreyIds() =>
        StoreyIds is { Count: > 0 } ids ? ids : StoreyId is { } id ? [id] : [];
}
