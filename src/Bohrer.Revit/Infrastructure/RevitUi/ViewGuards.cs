using Autodesk.Revit.DB;
using Bohrer.Revit.Commands;

namespace Bohrer.Revit.Infrastructure.RevitUi;

/// <summary>Verificações comuns antes de alterar uma vista.</summary>
internal static class ViewGuards
{
    /// <summary>Interrompe com uma mensagem clara se a vista não puder ser alterada.</summary>
    public static void EnsureEditable(Document document, View view)
    {
        if (document.IsReadOnly)
            throw new UserMessageException("O arquivo está aberto somente para leitura.");

        if (!document.IsWorkshared)
            return;

        var status = WorksharingUtils.GetCheckoutStatus(document, view.Id, out var owner);
        if (status == CheckoutStatus.OwnedByOtherUser)
        {
            throw new UserMessageException(
                $"A vista \"{view.Name}\" está em uso por {owner}. Peça para essa pessoa sincronizar e liberar a vista, e tente de novo.",
                "Vista em uso por outro usuário");
        }
    }

    /// <summary>
    /// Desliga os modos temporários (ocultar/isolar e revelar elementos ocultos), que mudam o que a vista mostra
    /// e atrapalhariam a análise. Exige transação aberta.
    /// </summary>
    /// <returns>Verdadeiro se algum modo estava ativo.</returns>
    public static bool DisableTemporaryModes(View view)
    {
        var changed = false;
        foreach (var mode in new[] { TemporaryViewMode.TemporaryHideIsolate, TemporaryViewMode.RevealHiddenElements })
        {
            if (view.IsInTemporaryViewMode(mode))
            {
                view.DisableTemporaryViewMode(mode);
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>Plantas, cortes, elevações e vistas 3D (não modelos de vista, folhas ou tabelas).</summary>
    public static bool IsModelView(View? view) =>
        view is { IsTemplate: false }
        && view.ViewType is ViewType.FloorPlan
            or ViewType.CeilingPlan
            or ViewType.EngineeringPlan
            or ViewType.AreaPlan
            or ViewType.Elevation
            or ViewType.Section
            or ViewType.Detail
            or ViewType.ThreeD;
}
