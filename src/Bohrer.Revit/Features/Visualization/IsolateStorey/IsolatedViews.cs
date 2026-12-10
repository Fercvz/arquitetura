using Autodesk.Revit.DB;
using Bohrer.Core.Storeys;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.Storage;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

/// <summary>
/// Mantém as vistas isoladas em dia com o que o próprio Bohrer cria. O filtro do Isolar não pega tudo (o rodapé, por
/// exemplo, não tem nível que o Revit deixe filtrar): o que o Bohrer cria num pavimento é ocultado nas vistas
/// isoladas dos outros, e entra no registro delas (o Restaurar Vista mostra de novo).
/// </summary>
internal static class IsolatedViews
{
    /// <summary>Oculta os elementos nas vistas isoladas de outros pavimentos. Exige transação aberta.</summary>
    /// <param name="byLevel">Elementos criados, pelo nível onde estão (o do ambiente).</param>
    /// <returns>Quantas vistas mudaram.</returns>
    public static int HideOutside(Document document, IReadOnlyDictionary<ElementId, List<ElementId>> byLevel)
    {
        var views = new FilteredElementCollector(document)
            .OfClass(typeof(View3D))
            .Cast<View3D>()
            .Where(view => !view.IsTemplate)
            .Select(view => (View: view, Record: ViewStateStorage.Get(view, IsolateStoreyService.FeatureKey)))
            .Where(item => item.Record is not null)
            .ToList();
        if (views.Count == 0 || byLevel.Count == 0)
            return 0;

        var classifier = new StoreyClassifier(StoreyQueries.GetLevels(document));
        var changed = 0;
        foreach (var (view, record) in views)
        {
            if (document.IsWorkshared &&
                WorksharingUtils.GetCheckoutStatus(document, view.Id) == CheckoutStatus.OwnedByOtherUser)
            {
                Log.Info($"Vista '{view.Name}' em uso por outro usuário: as camadas novas não foram ocultadas nela.");
                continue;
            }

            var storeys = record!.GetStoreyIds();
            var hide = byLevel
                .Where(pair => classifier.StoreyOfLevel(pair.Key.Value) is { } storey && !storeys.Contains(storey.Id))
                .SelectMany(pair => pair.Value)
                .Where(id => document.GetElement(id) is { } element && !element.IsHidden(view) && element.CanBeHidden(view))
                .ToList();
            if (hide.Count == 0)
                continue;

            view.HideElements(hide);
            record.HiddenElementIds.AddRange(hide.Select(id => id.Value));
            ViewStateStorage.Set(view, IsolateStoreyService.FeatureKey, record);
            Log.Info($"Vista isolada '{view.Name}' ({record.StoreyName}): {hide.Count} elementos novos de outro pavimento ocultados.");
            changed++;
        }

        return changed;
    }
}
