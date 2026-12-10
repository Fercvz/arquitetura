using System.Globalization;
using Autodesk.Revit.DB;
using Bohrer.Core.Storeys;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Infrastructure.Storage;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

/// <summary>Oculta, numa vista, tudo o que não pertence ao pavimento escolhido.</summary>
internal sealed class IsolateStoreyService
{
    /// <summary>Chave do registro no .rvt com os elementos que esta função ocultou.</summary>
    public const string FeatureKey = "isolate-storey";

    private readonly Document _document;
    private readonly StoreyAnalyzer _analyzer;
    private readonly IsolateStoreySettings _settings;

    public IsolateStoreyService(Document document, IsolateStoreySettings settings)
    {
        _document = document;
        _settings = settings;
        _analyzer = new StoreyAnalyzer(document, settings);
    }

    public IsolateStoreyResult Apply(View3D view, long storeyId) => Apply(view, [storeyId]);

    /// <summary>Deixa visíveis os elementos de todos os pavimentos indicados (Criar Vistas usa vários).</summary>
    public IsolateStoreyResult Apply(View3D view, IReadOnlyCollection<long> storeyIds)
    {
        var storeys = _analyzer.Classifier.Storeys.Where(candidate => storeyIds.Contains(candidate.Id)).ToList();
        if (storeys.Count != storeyIds.Count || storeys.Count == 0)
            throw new UserMessageException("Um pavimento escolhido não existe mais no modelo.");
        var storeyName = string.Join(" + ", storeys.Select(storey => storey.Name));

        using var transaction = new Transaction(_document, "Bohrer: Isolar pavimento");
        transaction.Start();

        // 1. Desfaz a aplicação anterior (só o que o Bohrer ocultou, e o filtro dele) e desliga modos temporários.
        var temporaryModeDisabled = ViewGuards.DisableTemporaryModes(view);
        var restored = ViewStateStorage.RestoreHiddenElements(view, FeatureKey);
        var unfiltered = StoreyViewFilter.RemoveFromView(_document, view);
        if (restored > 0 || temporaryModeDisabled || unfiltered > 0)
            _document.Regenerate();

        // 2. Classifica cada elemento visível e separa o que é de outros pavimentos.
        var toHide = new List<ElementId>();
        var visibleByReason = new Dictionary<AssignmentReason, int>();
        var skipped = new Dictionary<SkipReason, int>();
        var nestedHidden = 0;
        var kept = new List<Element>();
        var hidden = new List<Element>();

        foreach (var analysis in _analyzer.AnalyzeVisible(_document, view).ToList())
        {
            if (analysis.Assignment is not { } assignment)
            {
                skipped[analysis.SkipReason] = skipped.GetValueOrDefault(analysis.SkipReason) + 1;
            }
            else if (storeyIds.Contains(assignment.StoreyId))
            {
                visibleByReason[assignment.Reason] = visibleByReason.GetValueOrDefault(assignment.Reason) + 1;
                kept.Add(analysis.Element);
            }
            else
            {
                toHide.Add(analysis.Element.Id);
                hidden.Add(analysis.Element);
                if (analysis.Parent is not null)
                    nestedHidden++;
            }
        }

        // 3. Oculta e registra no .rvt o que foi ocultado, para o Restaurar Vista.
        if (toHide.Count > 0)
            view.HideElements(toHide);

        // 4. Filtro por nível: o que for modelado depois em outro pavimento já nasce oculto nesta vista.
        var filter = StoreyViewFilter.Apply(_document, view, _analyzer.Classifier, storeys, storeyName,
            LengthUnits.FromCentimeters(_settings.TopToleranceCm), kept, hidden);
        StoreyViewFilter.DeleteUnused(_document);

        ViewStateStorage.Set(view, FeatureKey, new HiddenElementsRecord
        {
            HiddenElementIds = toHide.Select(id => id.Value).ToList(),
            StoreyId = storeys.Count == 1 ? storeys[0].Id : null,
            StoreyIds = storeys.Count == 1 ? null : storeys.Select(storey => storey.Id).ToList(),
            StoreyName = storeyName,
            AppliedAt = DateTime.Now,
        });

        transaction.Commit();

        var visible = visibleByReason.Values.Sum();
        Log.Info($"Isolar pavimento '{storeyName}' na vista '{view.Name}': {visible} visíveis " +
                 $"(posição {visibleByReason.GetValueOrDefault(AssignmentReason.Geometry)}, " +
                 $"vínculo {visibleByReason.GetValueOrDefault(AssignmentReason.Association)}, " +
                 $"base {visibleByReason.GetValueOrDefault(AssignmentReason.Base)}), " +
                 $"{toHide.Count} ocultados ({nestedHidden} famílias aninhadas), {restored} reexibidos da aplicação anterior, " +
                 $"fora da análise: {string.Join(", ", skipped.Select(pair => $"{pair.Key} {pair.Value}"))}.");

        return new IsolateStoreyResult(storeyName, visible, toHide.Count, temporaryModeDisabled, filter);
    }
}

internal sealed record IsolateStoreyResult(string StoreyName, int Visible, int Hidden, bool TemporaryModeDisabled, StoreyFilterResult Filter)
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public string VisibleText => Visible.ToString("N0", PtBr);

    public string HiddenText => Hidden.ToString("N0", PtBr);

    /// <summary>Uma linha sobre o filtro da vista.</summary>
    public string FilterText => Filter switch
    {
        { NotApplied: { } reason } => $"Filtro não aplicado: {reason}. O que for modelado depois em outro pavimento vai aparecer.",
        { Filters: 0 } => "O modelo tem um pavimento só: sem filtro.",
        { Conflicts: > 0 } => "Filtro aplicado: o que for modelado depois em outro pavimento já fica oculto. " +
                              $"{Filter.Conflicts.ToString("N0", PtBr)} elementos deste pavimento vinculados ao nível de outro também " +
                              "ficaram ocultos (lista no log).",
        _ => "Filtro aplicado: o que for modelado depois em outro pavimento já fica oculto.",
    };

    public string ToSummary()
    {
        var text = $"{VisibleText} visíveis · {HiddenText} ocultados";
        text += "\n" + FilterText;
        if (TemporaryModeDisabled)
            text += "\nO modo temporário da vista foi desligado.";
        return text;
    }
}
