using Autodesk.Revit.DB;
using Bohrer.Revit.Infrastructure.Logging;

namespace Bohrer.Revit.Infrastructure;

/// <summary>Converte nomes de categoria das configurações (ex.: "OST_Walls") em <see cref="BuiltInCategory"/>.</summary>
internal static class CategoryNames
{
    public static HashSet<BuiltInCategory> Parse(IEnumerable<string> names, string settingName)
    {
        var categories = new HashSet<BuiltInCategory>();
        var unknown = new List<string>();
        foreach (var name in names)
        {
            if (Enum.TryParse<BuiltInCategory>(name, ignoreCase: true, out var category))
                categories.Add(category);
            else
                unknown.Add(name);
        }

        if (unknown.Count > 0)
            Log.Info($"Categorias ignoradas em {settingName} (não existem nesta versão do Revit): {string.Join(", ", unknown)}");

        return categories;
    }
}
