using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace Bohrer.Revit.Features.Detailing.FinishLayers;

internal enum FinishLayerKind
{
    Plaster,
    Paint,
    Baseboard,
}

/// <summary>
/// Marca, dentro do .rvt, as paredes e molduras criadas pelo Bohrer e o ambiente a que pertencem.
/// Assim o Bohrer reconhece e substitui só as camadas que ele criou, sem tocar nas feitas à mão.
/// Uma camada que atravessa uma linha de separação pertence a mais de um ambiente: os UniqueIds vão separados
/// por ";" (o primeiro é o ambiente com a maior parte).
/// </summary>
internal static class FinishLayerStorage
{
    private static readonly Guid SchemaGuid = new("5B2E7C3A-8D41-4F9B-A6E2-3C7D9F1B0E64");
    private const string SchemaName = "BohrerFinishLayer";
    private const string RoomField = "RoomUniqueId";
    private const string LayerField = "Layer";
    private const char Separator = ';';

    /// <summary>Exige transação aberta.</summary>
    public static void Mark(Element element, string roomUniqueId, FinishLayerKind kind) => Mark(element, new[] { roomUniqueId }, kind);

    /// <summary>Camada de mais de um ambiente (o primeiro é o dono principal). Exige transação aberta.</summary>
    public static void Mark(Element element, IEnumerable<string> roomUniqueIds, FinishLayerKind kind)
    {
        var entity = new Entity(GetOrCreateSchema());
        entity.Set(RoomField, string.Join(Separator, roomUniqueIds.Distinct()));
        entity.Set(LayerField, kind.ToString());
        element.SetEntity(entity);
    }

    /// <summary>Filtro dos elementos marcados pelo Bohrer.</summary>
    public static ElementFilter Filter() => new ExtensibleStorageFilter(SchemaGuid);

    public static bool IsBohrerLayer(Element element) =>
        Schema.Lookup(SchemaGuid) is { } schema && element.GetEntity(schema).IsValid();

    /// <summary>Ambientes donos da camada (vazio se não for do Bohrer).</summary>
    public static IReadOnlyList<string> Owners(Element element) =>
        Schema.Lookup(SchemaGuid) is { } schema && element.GetEntity(schema) is { } entity && entity.IsValid()
            ? Split(entity.Get<string>(RoomField))
            : Array.Empty<string>();

    /// <summary>Tipo da camada (reboco, pintura, rodapé); nulo se não for do Bohrer.</summary>
    public static FinishLayerKind? Kind(Element element) =>
        Schema.Lookup(SchemaGuid) is { } schema && element.GetEntity(schema) is { } entity && entity.IsValid() &&
        Enum.TryParse<FinishLayerKind>(entity.Get<string>(LayerField), out var kind)
            ? kind
            : null;

    private static string[] Split(string? owners) =>
        (owners ?? string.Empty).Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Camadas do Bohrer agrupadas pelo UniqueId do ambiente.</summary>
    public static Dictionary<string, List<ElementId>> FindByRoom(Document document)
    {
        var result = new Dictionary<string, List<ElementId>>();
        if (Schema.Lookup(SchemaGuid) is not { } schema)
            return result;

        foreach (var element in new FilteredElementCollector(document).WherePasses(new ExtensibleStorageFilter(SchemaGuid)))
        {
            var entity = element.GetEntity(schema);
            if (!entity.IsValid())
                continue;

            foreach (var room in Split(entity.Get<string>(RoomField)))
            {
                if (!result.TryGetValue(room, out var ids))
                    result[room] = ids = new List<ElementId>();
                ids.Add(element.Id);
            }
        }

        return result;
    }

    private static Schema GetOrCreateSchema()
    {
        var existing = Schema.Lookup(SchemaGuid);
        if (existing is not null)
            return existing;

        var builder = new SchemaBuilder(SchemaGuid);
        builder.SetSchemaName(SchemaName);
        builder.SetDocumentation("Camada de acabamento (reboco, pintura ou rodapé) criada pelo plugin Bohrer.");
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Public);
        builder.AddSimpleField(RoomField, typeof(string));
        builder.AddSimpleField(LayerField, typeof(string));
        return builder.Finish();
    }
}
