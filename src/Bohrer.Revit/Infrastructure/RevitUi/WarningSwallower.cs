using Autodesk.Revit.DB;
using Bohrer.Revit.Infrastructure.Logging;

namespace Bohrer.Revit.Infrastructure.RevitUi;

/// <summary>
/// Apaga os avisos do Revit durante uma transação, para não abrir uma janela a cada elemento criado. Dos erros, só
/// resolve os que se resolvem desunindo elementos ("Não é possível manter os elementos unidos"), como o botão
/// Desunir elementos da janela do Revit. Os outros erros seguem para o Revit. Tudo fica registrado no log e contado.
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
        var resolved = false;
        foreach (var failure in failuresAccessor.GetFailureMessages())
        {
            var severity = failure.GetSeverity();
            var unjoin = severity == FailureSeverity.Error && failure.HasResolutionOfType(FailureResolutionType.DetachElements);
            if (severity != FailureSeverity.Warning && !unjoin)
                continue;

            var text = failure.GetDescriptionText();
            var elements = Describe(failuresAccessor.GetDocument(), failure.GetFailingElementIds().Concat(failure.GetAdditionalElementIds()));
            if (_descriptions.Add($"{text}|{elements}"))
                Log.Info(unjoin ? $"Erro do Revit resolvido desunindo os elementos: {text} [{elements}]" : $"Aviso do Revit ignorado: {text} [{elements}]");

            if (unjoin)
            {
                failure.SetCurrentResolutionType(FailureResolutionType.DetachElements);
                failuresAccessor.ResolveFailure(failure);
                resolved = true;
            }
            else
            {
                failuresAccessor.DeleteWarning(failure);
            }

            Count++;
        }

        return resolved ? FailureProcessingResult.ProceedWithCommit : FailureProcessingResult.Continue;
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
