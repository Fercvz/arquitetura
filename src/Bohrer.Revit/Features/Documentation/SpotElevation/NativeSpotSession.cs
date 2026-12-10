using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;

namespace Bohrer.Revit.Features.Documentation.SpotElevation;

/// <summary>
/// Cota NA/NO pela ferramenta nativa: o Bohrer abre a cota de nível do Revit (com a prévia que segue o mouse),
/// anota as cotas que ela cria na planta e, quando a ferramenta termina (o Revit volta a ficar ocioso), troca cada uma
/// pela dupla NA/NO no mesmo lugar: mesmo piso, cotovelo, ombro e tipo.
/// </summary>
/// <remarks>
/// O Revit só deixa o add-in mexer no modelo fora das ferramentas (evento Idling), então a troca acontece ao terminar
/// (Esc ou outra ferramenta), não a cada clique. Para não pegar cotas que o usuário faça depois com a ferramenta
/// nativa por conta própria, a sessão acaba no primeiro momento ocioso depois da ferramenta, ao trocar de vista ou
/// quando outra coisa muda no modelo.
/// </remarks>
internal static class NativeSpotSession
{
    private static readonly RevitCommandId SpotCommand = RevitCommandId.LookupPostableCommandId(PostableCommand.SpotElevation);

    private static readonly List<ElementId> Pending = new();
    private static bool _subscribed;
    private static bool _bindingTried;
    private static bool _hasBinding;

    private static Document? _document;
    private static ElementId? _viewId;
    private static bool _armed;
    private static bool _expectingPost;
    private static bool _toolStarted;

    public static void Start(UIApplication application, Document document, ViewPlan view)
    {
        Subscribe(application);
        Pending.Clear();
        _document = document;
        _viewId = view.Id;
        _armed = true;
        _expectingPost = true;
        _toolStarted = false;
        Log.Info($"Cota NA/NO: ferramenta nativa aberta na vista {view.Name} (aviso de início: {(_hasBinding ? "sim" : "não")}).");
        application.PostCommand(SpotCommand);
    }

    private static void Subscribe(UIApplication application)
    {
        if (!_bindingTried)
        {
            _bindingTried = true;
            try
            {
                // Só o BeforeExecuted: a ferramenta nativa continua rodando; o aviso diz quando ela começa.
                if (SpotCommand.CanHaveBinding && !SpotCommand.HasBinding)
                {
                    var binding = application.CreateAddInCommandBinding(SpotCommand);
                    binding.BeforeExecuted += OnBeforeSpot;
                    _hasBinding = true;
                }
            }
            catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException)
            {
                Log.Warn($"Cota NA/NO: sem aviso de início da cota nativa ({ex.Message}).");
            }
        }

        if (_subscribed)
            return;

        _subscribed = true;
        application.Application.DocumentChanged += OnDocumentChanged;
        application.Application.DocumentClosing += OnDocumentClosing;
        application.Idling += OnIdling;
        application.ViewActivated += OnViewActivated;
    }

    private static void OnBeforeSpot(object? sender, BeforeExecutedEventArgs e)
    {
        if (_expectingPost)
        {
            _expectingPost = false;
            _toolStarted = true;
        }
        else if (_armed)
        {
            // O usuário abriu a cota nativa por conta própria: essas ficam simples.
            Disarm("cota nativa aberta pelo usuário");
        }
    }

    private static void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (!_armed || _document is null || !e.GetDocument().Equals(_document))
            return;
        if (e.GetTransactionNames().Any(name => name.StartsWith("Bohrer", StringComparison.Ordinal)))
            return;

        var document = e.GetDocument();
        var spots = e.GetAddedElementIds()
            .Where(id => document.GetElement(id) is SpotDimension spot && spot.OwnerViewId == _viewId &&
                         spot.Category?.Id.Value == (long)BuiltInCategory.OST_SpotElevations)
            .ToList();
        if (spots.Count > 0)
        {
            _toolStarted = true;
            Pending.AddRange(spots);
            return;
        }

        // Outra mudança no modelo: a ferramenta da cota acabou (ou nem chegou a ser usada).
        Disarm("outra mudança no modelo");
    }

    private static void OnViewActivated(object? sender, ViewActivatedEventArgs e)
    {
        if (_armed && e.CurrentActiveView?.Id != _viewId)
            Disarm("troca de vista");
    }

    private static void OnDocumentClosing(object? sender, DocumentClosingEventArgs e)
    {
        if (_document is not null && e.Document.Equals(_document))
        {
            Pending.Clear();
            Disarm("modelo fechado");
            _document = null;
        }
    }

    /// <summary>O Revit está ocioso: a ferramenta nativa terminou. Troca as cotas anotadas e encerra a sessão.</summary>
    private static void OnIdling(object? sender, IdlingEventArgs e)
    {
        if (Pending.Count == 0)
        {
            // Sem cotas: se a ferramenta já rodou (ou o aviso de início não existe e nada veio), acabou.
            if (_armed && _toolStarted)
                Disarm("ferramenta terminada sem cotas");
            return;
        }

        var document = _document;
        var ids = Pending.ToList();
        Pending.Clear();
        _armed = false;
        if (document is null || !document.IsValidObject)
            return;

        try
        {
            Convert(document, ids);
        }
        catch (Exception ex)
        {
            Log.Error("Cota NA/NO: falha ao trocar as cotas nativas.", ex);
            Dialogs.Error("Cota NA/NO", $"Não foi possível trocar as cotas pela dupla NA/NO: {ex.Message}");
        }
    }

    private static void Disarm(string reason)
    {
        if (!_armed)
            return;

        _armed = false;
        _expectingPost = false;
        Log.Info($"Cota NA/NO: sessão encerrada ({reason}).");
    }

    /// <summary>Troca cada cota nativa pela dupla NA/NO no mesmo lugar; avisa as que não deram.</summary>
    private static void Convert(Document document, List<ElementId> ids)
    {
        var settings = StackedSpotCommand.SettingsFor(document);
        var problems = new List<string>();
        var created = 0;

        using (var transaction = new Transaction(document, "Bohrer: Cota de nível NA/NO"))
        {
            transaction.Start();
            foreach (var id in ids)
            {
                if (document.GetElement(id) is not SpotDimension native || document.GetElement(native.OwnerViewId) is not ViewPlan view)
                    continue;

                var reference = native.References.Size > 0 ? native.References.get_Item(0) : null;
                var element = reference is null ? null : document.GetElement(reference.ElementId);
                var linked = reference is not null && reference.LinkedElementId != ElementId.InvalidElementId;
                var point = native.Origin;
                // Medido no Revit 2025: com ombro, LeaderShoulderPosition é o cotovelo (2º clique) e LeaderEndPosition o
                // fim do ombro (3º clique); sem ombro, LeaderEndPosition é a ponta da chamada.
                var hasLeader = native.HasLeader;
                var hasShoulder = hasLeader && native.LeaderHasShoulder;
                var bend = !hasLeader ? point : hasShoulder ? native.LeaderShoulderPosition : native.LeaderEndPosition;
                var shoulder = hasShoulder ? native.LeaderEndPosition : bend;
                var typeId = native.GetTypeId();
                Log.Info($"Cota nativa {id}: ponto {Describe(point)}, cotovelo {Describe(bend)}, ombro {Describe(shoulder)}, " +
                         $"texto {Describe(native.TextPosition)}, chamada {(hasLeader ? "sim" : "não")}, ombro {(native.LeaderHasShoulder ? "sim" : "não")}, " +
                         $"elemento {element?.Category?.Name ?? "?"} {reference?.ElementId}.");

                document.Delete(id);
                if (linked || element is not Floor floor)
                {
                    problems.Add($"Cota em {Describe(point)}: clique num piso do próprio modelo (não de vínculo, parede ou outro elemento).");
                    continue;
                }

                if (typeId != ElementId.InvalidElementId)
                    document.SetDefaultElementTypeId(ElementTypeGroup.SpotElevationType, typeId);

                // Sem chamada, o cotovelo fica no próprio ponto e o ombro vai para fora com o tamanho do texto.
                if (StackedSpotCommand.PlaceAt(document, view, floor, point, bend, shoulder, settings) is { } problem)
                    problems.Add($"Cota em {Describe(point)}: {problem}.");
                else
                    created++;
            }

            transaction.Commit();
        }

        Log.Info($"Cota de nível: {created} cotas NA/NO criadas (de {ids.Count} colocadas).");
        if (problems.Count > 0)
        {
            Dialogs.Warning(
                problems.Count == 1 ? "Uma cota não virou NA/NO" : $"{problems.Count} cotas não viraram NA/NO",
                "Elas foram retiradas. Palavras do contrapiso e do revestimento em Configurações › Cota de nível.",
                problems);
        }
    }

    private static string Describe(XYZ? point) =>
        point is null ? "?" : $"({point.X * 30.48:0.#}; {point.Y * 30.48:0.#}; {point.Z * 30.48:0.#}) cm";
}
