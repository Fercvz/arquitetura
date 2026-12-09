using Autodesk.Revit.DB;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

/// <summary>Por que um elemento da vista fica fora da análise de pavimentos.</summary>
internal enum SkipReason
{
    None,
    NotModelCategory,
    LinkOrImport,
    GroupOrAssembly,
    NestedFamily,
    PartOfParent,
    ReferenceCategory,
    AlreadyHidden,
    CannotBeHidden,
    NoGeometry,
}

/// <summary>Decide quais elementos da vista entram na análise de pavimentos.</summary>
internal static class ElementFilters
{
    /// <summary>Partes de outro elemento: somem e aparecem junto com o elemento "pai".</summary>
    private static readonly HashSet<BuiltInCategory> FollowParentCategories = new()
    {
        BuiltInCategory.OST_CurtainWallPanels,
        BuiltInCategory.OST_CurtainWallMullions,
        BuiltInCategory.OST_StairsRuns,
        BuiltInCategory.OST_StairsLandings,
        BuiltInCategory.OST_StairsStringerCarriage,
        BuiltInCategory.OST_RailingTopRail,
        BuiltInCategory.OST_RailingHandRail,
        BuiltInCategory.OST_RailingSupport,
        BuiltInCategory.OST_RailingTermination,
    };

    /// <summary>Elementos de referência ou da própria vista, que nunca devem ser ocultados.</summary>
    private static readonly HashSet<BuiltInCategory> ReferenceCategories = new()
    {
        BuiltInCategory.OST_SectionBox,
        BuiltInCategory.OST_Cameras,
        BuiltInCategory.OST_Levels,
        BuiltInCategory.OST_Grids,
        BuiltInCategory.OST_CLines,
        BuiltInCategory.OST_RvtLinks,
        BuiltInCategory.OST_IOSModelGroups,
        BuiltInCategory.OST_Assemblies,
    };

    public static SkipReason GetSkipReason(Element element, View view)
    {
        if (element.Category is not { CategoryType: CategoryType.Model } category)
            return SkipReason.NotModelCategory;

        // Vínculos têm comando próprio; grupos e montagens são tratados pelos seus membros.
        if (element is RevitLinkInstance or ImportInstance or PointCloudInstance)
            return SkipReason.LinkOrImport;
        if (element is Group or AssemblyInstance)
            return SkipReason.GroupOrAssembly;

        // Família aninhada compartilhada: é analisada pela família principal (veja StoreyAnalyzer).
        if (element is FamilyInstance { SuperComponent: not null })
            return SkipReason.NestedFamily;

        var builtInCategory = category.BuiltInCategory;
        if (FollowParentCategories.Contains(builtInCategory))
            return SkipReason.PartOfParent;
        if (ReferenceCategories.Contains(builtInCategory))
            return SkipReason.ReferenceCategory;

        return GetViewSkipReason(element, view);
    }

    /// <summary>Elemento já oculto na vista ou que o Revit não deixa ocultar.</summary>
    public static SkipReason GetViewSkipReason(Element element, View view)
    {
        if (element.IsHidden(view))
            return SkipReason.AlreadyHidden;
        if (!element.CanBeHidden(view))
            return SkipReason.CannotBeHidden;

        return SkipReason.None;
    }

    /// <summary>
    /// Família principal de uma família aninhada compartilhada (sobe por todos os níveis de aninhamento).
    /// No Revit a aninhada é um elemento à parte: ocultar a principal não oculta a aninhada.
    /// </summary>
    public static Element GetRootFamily(FamilyInstance nested)
    {
        Element current = nested;
        for (var depth = 0; depth < 32 && current is FamilyInstance { SuperComponent: { } parent }; depth++)
            current = parent;

        return current;
    }

    public static string Describe(SkipReason reason) => reason switch
    {
        SkipReason.NotModelCategory => "Não é elemento de modelo",
        SkipReason.LinkOrImport => "Vínculo ou importação",
        SkipReason.GroupOrAssembly => "Grupo ou montagem (tratado pelos membros)",
        SkipReason.NestedFamily => "Família aninhada",
        SkipReason.PartOfParent => "Parte de outro elemento (segue o elemento principal)",
        SkipReason.ReferenceCategory => "Elemento de referência",
        SkipReason.AlreadyHidden => "Já estava oculto",
        SkipReason.CannotBeHidden => "O Revit não permite ocultar",
        SkipReason.NoGeometry => "Sem geometria",
        _ => string.Empty,
    };
}
