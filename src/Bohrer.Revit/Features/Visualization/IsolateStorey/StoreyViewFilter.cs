using Autodesk.Revit.DB;
using Bohrer.Core.Storeys;
using Bohrer.Revit.Infrastructure.Logging;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

/// <summary>
/// Filtro de vista do Isolar Pavimento: oculta o que está vinculado ao nível de outro pavimento. Ocultar elementos
/// só vale para o que já existe; o filtro também pega o que for modelado depois, sem rodar o Isolar de novo.
/// <para>
/// O Revit não tem um parâmetro de nível comum a todas as categorias (parede usa Restrição da base, tubo usa Nível de
/// referência...). As regras ficam agrupadas pelo parâmetro de nível de cada categoria. Se o Revit aceitar, é um
/// filtro só por pavimento; senão, um filtro por grupo.
/// </para>
/// <para>
/// Exceção: família ou tubo vinculado ao nível do pavimento de cima e pendurado abaixo dele (cantoneira de forro,
/// luminária, tubo sob a laje) fica visível, como na regra de posição.
/// </para>
/// </summary>
internal static class StoreyViewFilter
{
    /// <summary>Início do nome de todo filtro criado por esta função.</summary>
    public const string Prefix = "Bohrer Isolar - ";

    /// <summary>
    /// Parâmetro de nível de cada grupo, em ordem de preferência. Nos filtros do Revit, famílias, pisos, forros e
    /// tubos só oferecem o "Nível" genérico (o da tabela).
    /// </summary>
    private static readonly (BuiltInParameter Level, string Label)[] Parameters =
    {
        (BuiltInParameter.WALL_BASE_CONSTRAINT, "Paredes"),
        (BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, "Pilares"),
        (BuiltInParameter.SCHEDULE_BASE_LEVEL_PARAM, "Pilares estruturais"),
        (BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM, "Vigas"),
        (BuiltInParameter.RBS_START_LEVEL_PARAM, "Tubos e dutos"),
        (BuiltInParameter.FAMILY_LEVEL_PARAM, "Famílias"),
        (BuiltInParameter.LEVEL_PARAM, "Pisos e forros"),
        (BuiltInParameter.ROOF_BASE_LEVEL_PARAM, "Telhados"),
        (BuiltInParameter.STAIRS_BASE_LEVEL_PARAM, "Escadas"),
        (BuiltInParameter.STAIRS_RAILING_BASE_LEVEL_PARAM, "Guarda-corpos"),
        (BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM, "Famílias em face"),
        (BuiltInParameter.SCHEDULE_LEVEL_PARAM, "Nível"),
    };

    /// <summary>Elevação em relação ao nível, que marca a peça pendurada (família, tubo).</summary>
    private static readonly BuiltInParameter[] Offsets =
    {
        BuiltInParameter.INSTANCE_ELEVATION_PARAM, BuiltInParameter.RBS_OFFSET_PARAM,
    };

    /// <summary>Categorias que não entram: não aparecem em 3D ou não são do modelo construído.</summary>
    private static readonly HashSet<BuiltInCategory> Excluded = new()
    {
        BuiltInCategory.OST_Rooms, BuiltInCategory.OST_Areas, BuiltInCategory.OST_MEPSpaces, BuiltInCategory.OST_HVAC_Zones,
        BuiltInCategory.OST_Levels, BuiltInCategory.OST_Grids, BuiltInCategory.OST_RvtLinks, BuiltInCategory.OST_Cameras,
        BuiltInCategory.OST_Views, BuiltInCategory.OST_Sheets,
    };

    /// <summary>
    /// Tira da vista os filtros do Isolar (de qualquer pavimento). Exige transação aberta.
    /// </summary>
    /// <returns>Quantos filtros saíram da vista.</returns>
    public static int RemoveFromView(Document document, View view)
    {
        if (!CanUseFilters(document, view, out _))
            return 0;

        var ours = view.GetFilters().Where(id => IsOurs(document, id)).ToList();
        foreach (var id in ours)
            view.RemoveFilter(id);
        return ours.Count;
    }

    /// <summary>
    /// Cria (ou atualiza) os filtros dos pavimentos e os aplica na vista, ocultando o que bate neles. Exige transação
    /// aberta e a vista sem os filtros de uma aplicação anterior (<see cref="RemoveFromView"/>).
    /// </summary>
    /// <param name="kept">Elementos que a regra deixou visíveis: os que o filtro ainda assim oculta vão para o log.</param>
    /// <param name="hidden">Elementos que a regra ocultou: quantos o filtro também pega vai para o log.</param>
    public static StoreyFilterResult Apply(
        Document document, View view, StoreyClassifier classifier, IReadOnlyCollection<LevelInfo> storeys, string storeyName,
        double hangingBelow, IReadOnlyCollection<Element> kept, IReadOnlyCollection<Element> hidden)
    {
        if (!CanUseFilters(document, view, out var reason))
        {
            Log.Info($"Isolar: filtro não aplicado na vista '{view.Name}': {reason}");
            return new StoreyFilterResult(0, 0, reason);
        }

        // Níveis de outros pavimentos (o filtro oculta o que está neles) e os do pavimento de cima (exceção do pendurado).
        var chosen = storeys.Select(storey => storey.Id).ToHashSet();
        var above = storeys
            .Select(storey => classifier.GetUpperStorey(storey.Id)?.Id)
            .OfType<long>()
            .Where(id => !chosen.Contains(id))
            .ToHashSet();
        var others = new List<(ElementId Level, bool Above)>();
        foreach (var level in classifier.Levels)
        {
            if (classifier.StoreyOfLevel(level.Id) is not { } storey || chosen.Contains(storey.Id))
                continue;
            others.Add((new ElementId(level.Id), above.Contains(storey.Id)));
        }

        if (others.Count == 0)
            return new StoreyFilterResult(0, 0, null);

        var groups = Groups(document);
        var parts = groups
            .Select(group => (group.Label, group.Categories, Filter: Rules(group.Level, group.Offset, others, hangingBelow)))
            .ToList();

        // Um filtro só, se o Revit aceitar regras de parâmetros diferentes por categoria; senão, um por grupo.
        var created = new List<(ParameterFilterElement Filter, ElementFilter Rules, ISet<ElementId> Categories)>();
        var allCategories = parts.SelectMany(part => part.Categories).ToHashSet();
        var combined = parts.Count == 1 ? parts[0].Filter : new LogicalOrFilter(parts.Select(part => part.Filter).ToList());
        if (TryUpsert(document, Name(storeyName, null), allCategories, combined) is { } single)
        {
            created.Add((single, combined, allCategories));
        }
        else
        {
            foreach (var part in parts)
            {
                if (TryUpsert(document, Name(storeyName, part.Label), part.Categories, part.Filter) is { } filter)
                    created.Add((filter, part.Filter, part.Categories));
                else
                    Log.Warn($"Isolar: o Revit não aceitou o filtro de {part.Label} ({part.Categories.Count} categorias).");
            }
        }

        foreach (var (filter, _, _) in created)
        {
            view.AddFilter(filter.Id);
            view.SetFilterVisibility(filter.Id, false);
        }

        // Elementos do pavimento que o filtro oculta mesmo assim (vinculados ao nível de outro pavimento).
        var conflicts = kept
            .Where(element => element.Category is { } category &&
                              created.Any(item => item.Categories.Contains(category.Id) && item.Rules.PassesFilter(element)))
            .ToList();
        if (conflicts.Count > 0)
        {
            Log.Info($"Isolar: {conflicts.Count} elementos de '{storeyName}' ficam ocultos pelo filtro (vinculados ao nível de outro " +
                     $"pavimento): {string.Join(";", conflicts.Take(200).Select(element => element.Id.Value))}.");
        }

        // Cobertura: dos elementos que a regra ocultou, quantos o filtro também oculta (vale para os modelados depois).
        bool Caught(Element element) => element.Category is { } category &&
                                        created.Any(item => item.Categories.Contains(category.Id) && item.Rules.PassesFilter(element));
        var missed = hidden.Where(element => !Caught(element)).ToList();
        Log.Info($"Isolar: o filtro pega {hidden.Count - missed.Count} de {hidden.Count} elementos ocultados. Fora dele, por categoria: " +
                 string.Join(", ", missed.GroupBy(element => element.Category?.Name ?? "?").OrderByDescending(group => group.Count())
                     .Take(25).Select(group => $"{group.Key} {group.Count()}")) + ".");
        foreach (var element in missed.Where(element => element is FamilyInstance).Take(10))
            Log.Info($"Isolar: fora do filtro: {Explain(document, element)}.");

        Log.Info($"Isolar: {created.Count} filtros aplicados na vista '{view.Name}' " +
                 $"({string.Join(", ", created.Select(item => $"{item.Filter.Name}: {item.Categories.Count} categorias"))}); " +
                 $"{others.Count} níveis de outros pavimentos.");
        return new StoreyFilterResult(created.Count, conflicts.Count, null);
    }

    /// <summary>Apaga os filtros do Isolar que nenhuma vista usa mais. Exige transação aberta.</summary>
    public static int DeleteUnused(Document document)
    {
        var ours = new FilteredElementCollector(document)
            .OfClass(typeof(ParameterFilterElement))
            .Where(filter => filter.Name.StartsWith(Prefix, StringComparison.Ordinal))
            .Select(filter => filter.Id)
            .ToHashSet();
        if (ours.Count == 0)
            return 0;

        foreach (var view in new FilteredElementCollector(document).OfClass(typeof(View)).Cast<View>())
        {
            if (!view.AreGraphicsOverridesAllowed())
                continue;
            foreach (var id in view.GetFilters())
                ours.Remove(id);
        }

        if (ours.Count > 0)
            document.Delete(ours);
        return ours.Count;
    }

    /// <summary>Para o log: os parâmetros de nível do elemento e se é família aninhada ou hospedada.</summary>
    private static string Explain(Document document, Element element)
    {
        var values = Parameters
            .Select(item => (item.Level, Parameter: element.get_Parameter(item.Level)))
            .Where(item => item.Parameter is { StorageType: StorageType.ElementId })
            .Select(item => $"{item.Level}={(document.GetElement(item.Parameter!.AsElementId()) is Level level ? level.Name : "-")}");
        var instance = element as FamilyInstance;
        return $"{element.Id.Value} {element.Category?.Name}{(instance?.SuperComponent is not null ? " aninhada" : string.Empty)}" +
               $"{(instance?.Host is { } host ? $" hospedada em {host.Category?.Name}" : string.Empty)} [{string.Join(" ", values)}]";
    }

    private static bool IsOurs(Document document, ElementId id) =>
        document.GetElement(id) is ParameterFilterElement filter && filter.Name.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>A vista aceita filtros? Um modelo de vista que controla os filtros impede.</summary>
    private static bool CanUseFilters(Document document, View view, out string reason)
    {
        reason = string.Empty;
        if (!view.AreGraphicsOverridesAllowed())
        {
            reason = "a vista não aceita filtros";
            return false;
        }

        if (view.ViewTemplateId != ElementId.InvalidElementId && document.GetElement(view.ViewTemplateId) is View template &&
            !template.GetNonControlledTemplateParameterIds().Contains(new ElementId(BuiltInParameter.VIS_GRAPHICS_FILTERS)))
        {
            reason = $"o modelo de vista \"{template.Name}\" controla os filtros";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Categorias do modelo agrupadas pelo parâmetro de nível que elas têm (o primeiro da lista). Dentro de um grupo,
    /// as que também têm a elevação ficam à parte, para a exceção do pendurado valer nelas.
    /// </summary>
    private static List<(string Label, ElementId Level, ElementId? Offset, ISet<ElementId> Categories)> Groups(Document document)
    {
        var groups = new Dictionary<(BuiltInParameter, BuiltInParameter?), (string Label, ISet<ElementId> Categories)>();
        var none = new List<string>();
        foreach (var categoryId in ParameterFilterUtilities.GetAllFilterableCategories())
        {
            if (Category.GetCategory(document, categoryId) is not { CategoryType: CategoryType.Model } category ||
                category.IsTagCategory || Excluded.Contains(category.BuiltInCategory))
                continue;

            var filterable = ParameterFilterUtilities.GetFilterableParametersInCommon(document, new[] { categoryId }).ToHashSet();
            var found = false;
            foreach (var (level, label) in Parameters)
            {
                if (!filterable.Contains(new ElementId(level)))
                    continue;

                BuiltInParameter? hanging = Offsets.Where(offset => filterable.Contains(new ElementId(offset))).Select(offset => (BuiltInParameter?)offset).FirstOrDefault();
                var key = (level, hanging);
                if (!groups.TryGetValue(key, out var group))
                    groups[key] = group = (hanging is null ? label : $"{label} e elevação", new HashSet<ElementId>());
                group.Categories.Add(categoryId);
                found = true;
                break;
            }

            if (!found)
                none.Add(category.Name);
        }

        foreach (var group in groups.Values)
            Log.Info($"Isolar: grupo {group.Label}: {string.Join(", ", group.Categories.Select(id => Category.GetCategory(document, id)?.Name))}.");
        Log.Info($"Isolar: categorias sem parâmetro de nível filtrável: {string.Join(", ", none)}.");

        return groups
            .Select(pair => (pair.Value.Label, new ElementId(pair.Key.Item1), pair.Key.Item2 is { } offset ? new ElementId(offset) : null, pair.Value.Categories))
            .ToList();
    }

    /// <summary>
    /// Regras de um grupo: o nível é de outro pavimento. No nível do pavimento de cima, só se a peça não estiver
    /// pendurada (elevação acima de -<paramref name="hangingBelow"/>).
    /// </summary>
    private static ElementFilter Rules(ElementId level, ElementId? offset, List<(ElementId Level, bool Above)> others, double hangingBelow)
    {
        var filters = others
            .Select(other => (ElementFilter)new ElementParameterFilter(
                offset is not null && other.Above
                    ? new List<FilterRule>
                    {
                        ParameterFilterRuleFactory.CreateEqualsRule(level, other.Level),
                        ParameterFilterRuleFactory.CreateGreaterRule(offset, -hangingBelow, 1e-6),
                    }
                    : new List<FilterRule> { ParameterFilterRuleFactory.CreateEqualsRule(level, other.Level) }))
            .ToList();
        return filters.Count == 1 ? filters[0] : new LogicalOrFilter(filters);
    }

    /// <summary>Cria o filtro, ou atualiza o que já existe com o mesmo nome. Nulo se o Revit não aceitar as regras.</summary>
    private static ParameterFilterElement? TryUpsert(Document document, string name, ISet<ElementId> categories, ElementFilter rules)
    {
        if (categories.Count == 0 || !ParameterFilterElement.ElementFilterIsAcceptableForParameterFilterElement(document, categories, rules))
            return null;

        var existing = new FilteredElementCollector(document)
            .OfClass(typeof(ParameterFilterElement))
            .Cast<ParameterFilterElement>()
            .FirstOrDefault(filter => filter.Name == name);
        try
        {
            if (existing is null)
                return ParameterFilterElement.Create(document, name, categories, rules);

            existing.SetCategories(categories);
            existing.SetElementFilter(rules);
            return existing;
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException ex)
        {
            Log.Info($"Isolar: filtro '{name}' recusado pelo Revit ({ex.Message}).");
            return null;
        }
    }

    /// <summary>Nome do filtro, sem os caracteres que o Revit não aceita.</summary>
    private static string Name(string storeyName, string? group)
    {
        var name = Prefix + storeyName + (group is null ? string.Empty : $" - {group}");
        var invalid = "\\:{}[]|;<>?`~".ToCharArray();
        return new string(name.Select(c => invalid.Contains(c) ? '-' : c).ToArray());
    }
}

/// <param name="Filters">Filtros aplicados na vista.</param>
/// <param name="Conflicts">Elementos que a regra deixou visíveis e o filtro oculta (vinculados ao nível de outro pavimento).</param>
/// <param name="NotApplied">Por que o filtro não foi aplicado (nulo se foi).</param>
internal sealed record StoreyFilterResult(int Filters, int Conflicts, string? NotApplied);
