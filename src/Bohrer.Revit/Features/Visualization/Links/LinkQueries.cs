using Autodesk.Revit.DB;

namespace Bohrer.Revit.Features.Visualization.Links;

/// <summary>Vínculos Revit e IFC (os vínculos IFC também são RevitLinkInstance no Revit).</summary>
internal static class LinkQueries
{
    /// <summary>Vínculos que aparecem na vista e podem ser ocultados.</summary>
    public static List<RevitLinkInstance> VisibleIn(Document document, View view) =>
        new FilteredElementCollector(document, view.Id)
            .OfClass(typeof(RevitLinkInstance))
            .Cast<RevitLinkInstance>()
            .Where(link => !link.IsHidden(view) && link.CanBeHidden(view))
            .ToList();

    /// <summary>Vínculos ocultos na vista (por elemento).</summary>
    public static List<RevitLinkInstance> HiddenIn(Document document, View view) =>
        new FilteredElementCollector(document)
            .OfClass(typeof(RevitLinkInstance))
            .Cast<RevitLinkInstance>()
            .Where(link => link.IsHidden(view))
            .ToList();

    /// <summary>Lista com os nomes dos arquivos vinculados, para as mensagens.</summary>
    public static IReadOnlyList<string> Names(Document document, IEnumerable<RevitLinkInstance> links) =>
        links
            .Select(link => document.GetElement(link.GetTypeId())?.Name ?? link.Name)
            .Distinct()
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
}
