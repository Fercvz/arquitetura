using Autodesk.Revit.DB;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

/// <summary>
/// Descobre o nível ao qual um elemento está vinculado. O Revit não guarda isso num lugar só:
/// cada categoria usa um parâmetro diferente (Restrição da base, Nível de referência, Nível da tabela...).
/// </summary>
internal static class LevelAssociation
{
    private static readonly BuiltInParameter[] LevelParameters =
    {
        BuiltInParameter.WALL_BASE_CONSTRAINT,           // Paredes: Restrição da base
        BuiltInParameter.FAMILY_BASE_LEVEL_PARAM,        // Pilares: Nível da base
        BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM, // Vigas: Nível de referência
        BuiltInParameter.RBS_START_LEVEL_PARAM,          // Tubos, dutos, eletrocalhas: Nível de referência
        BuiltInParameter.FAMILY_LEVEL_PARAM,             // Famílias: Nível
        BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM, // Famílias hospedadas em face: Nível da tabela
        BuiltInParameter.LEVEL_PARAM,                    // Pisos, forros, ambientes: Nível
        BuiltInParameter.ROOF_BASE_LEVEL_PARAM,          // Telhados: Nível da base
        BuiltInParameter.STAIRS_BASE_LEVEL_PARAM,        // Escadas: Nível da base
        BuiltInParameter.STAIRS_RAILING_BASE_LEVEL_PARAM, // Guarda-corpos: Nível da base
        BuiltInParameter.SCHEDULE_LEVEL_PARAM,           // Nível da tabela (genérico)
    };

    /// <returns>Id do nível vinculado ou <see cref="ElementId.InvalidElementId"/>.</returns>
    public static ElementId Get(Element element)
    {
        if (element.LevelId != ElementId.InvalidElementId)
            return element.LevelId;

        foreach (var builtInParameter in LevelParameters)
        {
            var parameter = element.get_Parameter(builtInParameter);
            if (parameter is not { StorageType: StorageType.ElementId })
                continue;

            var id = parameter.AsElementId();
            if (id != ElementId.InvalidElementId)
                return id;
        }

        return ElementId.InvalidElementId;
    }
}
