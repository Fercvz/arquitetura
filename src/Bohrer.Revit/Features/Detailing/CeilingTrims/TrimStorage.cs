using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace Bohrer.Revit.Features.Detailing.CeilingTrims;

/// <summary>Acabamento da borda de um forro.</summary>
public enum TrimFinish
{
    None,
    Tabica,
    Cantoneira,
}

/// <summary>Peça do Bohrer: forro de origem, acabamento e a marca do forro quando a peça foi criada.</summary>
internal sealed record TrimMark(ElementId PieceId, string CeilingUniqueId, TrimFinish Finish, string Fingerprint);

/// <summary>
/// Marca, dentro do .rvt, as tabicas e cantoneiras criadas pelo Bohrer. Assim o Bohrer reconhece (e substitui) só as
/// peças que ele criou, sem tocar nas feitas à mão, e sabe quando o forro mudou depois das peças.
/// </summary>
internal static class TrimStorage
{
    private static readonly Guid SchemaGuid = new("2D7A4E19-6B3F-4C85-9E21-7F0C8B5A3D62");
    private const string SchemaName = "BohrerCeilingTrim";
    private const string CeilingField = "CeilingUniqueId";
    private const string FinishField = "Finish";
    private const string FingerprintField = "Fingerprint";

    /// <summary>Exige transação aberta.</summary>
    public static void Mark(Element piece, string ceilingUniqueId, TrimFinish finish, string fingerprint)
    {
        var entity = new Entity(GetOrCreateSchema());
        entity.Set(CeilingField, ceilingUniqueId);
        entity.Set(FinishField, finish.ToString());
        entity.Set(FingerprintField, fingerprint);
        piece.SetEntity(entity);
    }

    /// <summary>Peças do Bohrer, agrupadas pelo UniqueId do forro.</summary>
    public static Dictionary<string, List<TrimMark>> FindByCeiling(Document document)
    {
        var result = new Dictionary<string, List<TrimMark>>();
        var schema = Schema.Lookup(SchemaGuid);
        if (schema == null)
            return result;
        foreach (var element in new FilteredElementCollector(document).WherePasses(new ExtensibleStorageFilter(SchemaGuid)))
        {
            var entity = element.GetEntity(schema);
            if (!entity.IsValid())
                continue;
            var ceiling = entity.Get<string>(CeilingField);
            Enum.TryParse<TrimFinish>(entity.Get<string>(FinishField), out var finish);
            var mark = new TrimMark(element.Id, ceiling, finish, entity.Get<string>(FingerprintField));
            if (!result.TryGetValue(ceiling, out var list))
                result[ceiling] = list = new List<TrimMark>();
            list.Add(mark);
        }

        return result;
    }

    private static Schema GetOrCreateSchema()
    {
        var schema = Schema.Lookup(SchemaGuid);
        if (schema != null)
            return schema;
        var builder = new SchemaBuilder(SchemaGuid);
        builder.SetSchemaName(SchemaName);
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Public);
        builder.AddSimpleField(CeilingField, typeof(string));
        builder.AddSimpleField(FinishField, typeof(string));
        builder.AddSimpleField(FingerprintField, typeof(string));
        return builder.Finish();
    }
}
