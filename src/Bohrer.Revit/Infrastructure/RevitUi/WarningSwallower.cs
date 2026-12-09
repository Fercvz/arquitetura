using Autodesk.Revit.DB;
using Bohrer.Revit.Infrastructure.Logging;

namespace Bohrer.Revit.Infrastructure.RevitUi;

/// <summary>
/// Apaga os avisos (não os erros) do Revit durante uma transação, para não abrir uma janela a cada elemento criado.
/// Os avisos apagados ficam registrados no log e contados.
/// </summary>
internal sealed class WarningSwallower : IFailuresPreprocessor
{
    private readonly HashSet<string> _descriptions = new();

    public int Count { get; private set; }

    public IReadOnlyCollection<string> Descriptions => _descriptions;

    /// <summary>Liga o tratamento na transação (antes do Start).</summary>
    public static WarningSwallower AttachTo(Transaction transaction)
    {
        var swallower = new WarningSwallower();
        var options = transaction.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(swallower);
        transaction.SetFailureHandlingOptions(options);
        return swallower;
    }

    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        foreach (var failure in failuresAccessor.GetFailureMessages())
        {
            if (failure.GetSeverity() != FailureSeverity.Warning)
                continue;

            var text = failure.GetDescriptionText();
            var elements = Describe(failuresAccessor.GetDocument(), failure.GetFailingElementIds().Concat(failure.GetAdditionalElementIds()));
            if (_descriptions.Add($"{text}|{elements}"))
                Log.Info($"Aviso do Revit ignorado: {text} [{elements}]");

            failuresAccessor.DeleteWarning(failure);
            Count++;
        }

        return FailureProcessingResult.Continue;
    }

    /// <summary>"Walls: PINTURA BRANCA (id 123); Walls: ALV 14 (id 456)", para saber no log quem gerou o aviso.</summary>
    private static string Describe(Document document, IEnumerable<ElementId> ids) =>
        string.Join("; ", ids.Distinct().Take(4).Select(id =>
        {
            var element = document.GetElement(id);
            var type = element is null ? null : document.GetElement(element.GetTypeId());
            return $"{element?.Category?.Name ?? "?"}: {type?.Name ?? element?.Name ?? "?"} (id {id.Value})";
        }));
}
