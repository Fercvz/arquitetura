using Autodesk.Revit.DB;

namespace Bohrer.Revit.Infrastructure.RevitUi;

internal static class ViewNames
{
    /// <summary>Início do nome das vistas de exportação IFC (ex.: "3D-IFC-PAV02").</summary>
    public const string IfcPrefix = "3D-IFC-";

    /// <summary>Verdadeiro se o nome começa com "3D-IFC-" (maiúsculas ou minúsculas).</summary>
    public static bool IsIfcView(string name) => name.StartsWith(IfcPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Caracteres que o Revit não aceita em nomes de vista.</summary>
    private static readonly char[] Invalid = { '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~', ':', '\\' };

    /// <summary>Os caracteres proibidos, para mostrar na mensagem de erro.</summary>
    public static string InvalidText => string.Join(" ", Invalid);

    public static bool HasInvalidCharacters(string name) => name.IndexOfAny(Invalid) >= 0;

    public static string Sanitize(string name)
    {
        var clean = new string(name.Select(character => Invalid.Contains(character) ? '-' : character).ToArray()).Trim();
        return clean.Length == 0 ? "Vista" : clean;
    }

    public static View3D? Find3D(Document document, string name) =>
        new FilteredElementCollector(document)
            .OfClass(typeof(View3D))
            .Cast<View3D>()
            .FirstOrDefault(view => !view.IsTemplate && string.Equals(view.Name, name, StringComparison.CurrentCultureIgnoreCase));
}
