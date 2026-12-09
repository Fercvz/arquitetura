using System.Globalization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using Bohrer.Core.Storeys;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Shared.Icons;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Detailing.FinishLayers;

[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.Detailing, "Camadas de\nAcabamento", IconKeys.FinishLayers,
    Order = 10,
    ToolTip = "Cria reboco, pintura e rodapé nas paredes de cada ambiente, a partir de uma tabela de ambientes.",
    Description = "Escolha na tabela os tipos de reboco e pintura (paredes finas) e de rodapé (moldura de parede) de cada ambiente. " +
                  "As camadas nascem no topo do piso, colam na face das paredes e pilares, param nos vãos de portas e janelas " +
                  "e não delimitam ambientes. A pintura pode ir até o forro.\n\n" +
                  "Rodar de novo substitui as camadas do Bohrer. Ambientes com acabamento feito à mão ficam de fora.",
    Availability = typeof(ProjectDocumentAvailability))]
public sealed class FinishLayersCommand : BohrerCommand
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        if (document.IsReadOnly)
            throw new UserMessageException("O arquivo está aberto somente para leitura.");

        var settings = SettingsStore.Load();
        var finishSettings = settings.FinishLayers;
        var rules = new FinishRules(finishSettings);

        var rooms = new FilteredElementCollector(document)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<Room>()
            .Where(room => room.Area > 0 && room.Location is not null && room.Level is not null)
            .ToList();
        if (rooms.Count == 0)
            throw new UserMessageException("O modelo não tem ambientes (Rooms) colocados e fechados.");

        var wallTypes = new FilteredElementCollector(document)
            .OfClass(typeof(WallType))
            .Cast<WallType>()
            .Where(rules.IsLayerType)
            .OrderBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var baseboardTypes = new FilteredElementCollector(document)
            .OfCategory(BuiltInCategory.OST_Cornices)
            .WhereElementIsElementType()
            .Cast<ElementType>()
            .OrderBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (wallTypes.Count == 0 && baseboardTypes.Count == 0)
        {
            throw new UserMessageException(
                $"O modelo não tem tipos de parede básica com até {finishSettings.MaxLayerThicknessCm:0.#} cm (reboco e pintura) " +
                "nem tipos de moldura de parede (rodapé). Crie ou carregue os tipos e tente de novo.");
        }

        var wallOptions = wallTypes
            .Select(type => new TypeOption(type.Id.Value, type.Name, $"{type.Name}  ({LengthUnits.ToCentimeters(type.Width).ToString("0.##", PtBr)} cm)"))
            .ToList();
        var baseboardOptions = baseboardTypes.Select(type => new TypeOption(type.Id.Value, type.Name, type.Name)).ToList();
        var wallByName = ByName(wallOptions);
        var baseboardByName = ByName(baseboardOptions);

        var layersByRoom = FinishLayerStorage.FindByRoom(document);
        var activeOption = DesignOption.GetActiveDesignOptionId(document);
        var rows = rooms
            .Select(room => CreateRow(document, room, rules, layersByRoom, activeOption))
            .OrderBy(row => row.LevelElevation)
            .ThenBy(row => row.Number, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        foreach (var row in rows)
        {
            if (finishSettings.ByRoomName.TryGetValue(row.NameKey, out var choice))
                row.Restore(choice, name => Lookup(wallByName, name), name => Lookup(baseboardByName, name));
        }

        var viewModel = new FinishLayersViewModel(rows, wallOptions, baseboardOptions);
        var window = new FinishLayersWindow(viewModel);
        WindowOwner.Attach(window, context.MainWindowHandle);
        if (window.ShowDialog() != true || viewModel.Action == FinishAction.None)
            return Result.Cancelled;

        var selected = viewModel.SelectedRows;
        var roomsById = rooms.ToDictionary(room => room.Id.Value);

        // Uma camada contínua é de mais de um ambiente: refazer (ou remover) um deles apaga a camada inteira, então
        // os vizinhos que a dividiam são refeitos junto, com as escolhas da tabela.
        var partners = Partners(document, selected, rows, roomsById, layersByRoom, activeOption);

        if (viewModel.Action == FinishAction.Remove)
        {
            // Apagar e refazer os vizinhos é um passo só no Desfazer: um Ctrl+Z volta tudo.
            FinishSummary removed;
            using (var group = new TransactionGroup(document, "Bohrer: Remover camadas de acabamento"))
            {
                group.Start();
                removed = Remove(document, rules, selected, roomsById, layersByRoom);
                if (partners.Count > 0)
                {
                    var rebuilt = Create(document, rules, partners, roomsById, FinishLayerStorage.FindByRoom(document), partners);
                    removed.Lines.AddRange(rebuilt.Lines);
                }

                group.Assimilate();
            }

            Dialogs.Summary(removed.Title, removed.Message, removed.Lines);
            return Result.Succeeded;
        }

        foreach (var row in selected)
            finishSettings.ByRoomName[row.NameKey] = row.ToChoice();
        SettingsStore.Save(settings);

        var created = Create(document, rules, selected.Concat(partners).ToList(), roomsById, layersByRoom, partners);
        Dialogs.Summary(created.Title, created.Message, created.Lines);
        return Result.Succeeded;
    }

    /// <summary>
    /// Ambientes fora da seleção que dividem uma camada contínua (na opção ativa) com algum ambiente selecionado,
    /// em cadeia. Só os que podem ser refeitos (não manuais, na opção certa).
    /// </summary>
    private static List<RoomRow> Partners(
        Document document, IReadOnlyList<RoomRow> selected, IReadOnlyList<RoomRow> rows, Dictionary<long, Room> rooms,
        IReadOnlyDictionary<string, List<ElementId>> layersByRoom, ElementId activeOption)
    {
        var rowByRoom = rows
            .Where(row => row.CanSelect && rooms.ContainsKey(row.RoomId))
            .GroupBy(row => rooms[row.RoomId].UniqueId)
            .ToDictionary(group => group.Key, group => group.First());
        var done = selected.Where(row => rooms.ContainsKey(row.RoomId)).Select(row => rooms[row.RoomId].UniqueId).ToHashSet();
        var queue = new Queue<string>(done);
        var found = new List<RoomRow>();
        while (queue.Count > 0)
        {
            if (!layersByRoom.TryGetValue(queue.Dequeue(), out var ids))
                continue;

            foreach (var element in ids.Select(document.GetElement).OfType<Element>())
            {
                if ((element.DesignOption?.Id ?? ElementId.InvalidElementId) != activeOption)
                    continue;

                foreach (var owner in FinishLayerStorage.Owners(element))
                {
                    if (done.Add(owner) && rowByRoom.TryGetValue(owner, out var row))
                    {
                        found.Add(row);
                        queue.Enqueue(owner);
                    }
                }
            }
        }

        if (found.Count > 0)
            Log.Info($"Refeitos junto (dividem camada contínua): {string.Join(", ", found.Select(Label))}");
        return found;
    }

    private static RoomRow CreateRow(
        Document document, Room room, FinishRules rules, IReadOnlyDictionary<string, List<ElementId>> layersByRoom, ElementId activeOption)
    {
        var level = room.Level!;
        var name = room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? string.Empty;
        var bohrerLayers = layersByRoom.TryGetValue(room.UniqueId, out var ids) ? ids.Count : 0;

        // O Revit cria as camadas na Design Option ativa: um ambiente de outra opção ganharia camadas no lugar
        // errado (e as opções sobrepostas, camadas umas sobre as outras).
        if (OtherOptionStatus(room, activeOption) is { } optionStatus)
            return new RoomRow(room.Id.Value, level.Name, level.ProjectElevation, room.Number ?? string.Empty, name, optionStatus, false, bohrerLayers, isOtherOption: true);

        var mainInOption = room.DesignOption is null && activeOption != ElementId.InvalidElementId;
        Wall? manual = null;
        try
        {
            manual = RoomInspector.FindManualFinish(document, room, RoomInspector.Boundary(room), rules, room.DesignOption?.Id ?? (mainInOption ? activeOption : null));
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            Log.Warn($"Não foi possível conferir o acabamento do ambiente {room.Number}: {ex.Message}");
        }

        var status = manual is not null
            ? $"Acabamento manual ({manual.WallType.Name}, id {manual.Id.Value}): pulado"
            : bohrerLayers switch
            {
                0 => "—",
                1 => "1 camada do Bohrer",
                _ => $"{bohrerLayers} camadas do Bohrer",
            };
        if (mainInOption && manual is null)
            status = bohrerLayers == 0 ? "Do Main: cria na opção ativa" : $"{status} · do Main: cria na opção ativa";

        return new RoomRow(room.Id.Value, level.Name, level.ProjectElevation, room.Number ?? string.Empty, name, status, manual is not null, bohrerLayers);
    }

    private static FinishSummary Create(
        Document document, FinishRules rules, IReadOnlyList<RoomRow> rows, Dictionary<long, Room> rooms,
        IReadOnlyDictionary<string, List<ElementId>> layersByRoom, IReadOnlyCollection<RoomRow> partners)
    {
        var builder = new FinishLayerBuilder(document, rules);
        var lines = new List<string>();
        var seeds = new List<ElementId>();
        int plaster = 0, paint = 0, baseboards = 0, openings = 0, failed = 0, warnings = 0;

        using (var group = new TransactionGroup(document, "Bohrer: Camadas de acabamento"))
        {
            group.Start();
            foreach (var row in rows)
            {
                var label = Label(row);
                if (!rooms.TryGetValue(row.RoomId, out var room) || !room.IsValidObject)
                {
                    lines.Add($"✗ {label}: ambiente não encontrado");
                    failed++;
                    continue;
                }

                var request = new RoomFinishRequest(
                    room,
                    WallTypeOf(document, row.Plaster),
                    Feet(row.PlasterHeightCm),
                    WallTypeOf(document, row.Paint),
                    row.PaintToCeiling,
                    Feet(row.PaintHeightCm),
                    row.Baseboard.Id is { } baseboardId ? document.GetElement(new ElementId(baseboardId)) as ElementType : null);

                using var transaction = new Transaction(document, $"Bohrer: Camadas de {label}");
                var swallower = WarningSwallower.AttachTo(transaction);
                transaction.Start();
                try
                {
                    var removed = builder.Remove(room, layersByRoom);
                    var result = builder.Build(request);
                    result.Removed = removed;

                    if (transaction.Commit() != TransactionStatus.Committed)
                    {
                        lines.Add($"✗ {label}: o Revit não aceitou as camadas (erro na geometria)");
                        failed++;
                        continue;
                    }

                    plaster += result.PlasterWalls;
                    paint += result.PaintWalls;
                    baseboards += result.Baseboards;
                    openings += result.Openings;
                    warnings += swallower.Count;
                    seeds.AddRange(result.Created.Select(id => new ElementId(id)));
                    var line = Describe(label, result);
                    lines.Add(partners.Contains(row) ? $"{line} (refeito junto: divide uma camada contínua)" : line);
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    // Um ambiente com problema não impede os outros.
                    if (transaction.HasStarted() && !transaction.HasEnded())
                        transaction.RollBack();
                    if (ex is UserMessageException)
                        Log.Info($"Camadas não criadas em {label}: {ex.Message}");
                    else
                        Log.Error($"Camadas não criadas em {label}.", ex);
                    lines.Add($"✗ {label}: {ex.Message}");
                    failed++;
                }
            }

            if (seeds.Count > 0)
                lines.AddRange(MergeAcrossRooms(document, builder, seeds, rooms.Values));

            group.Assimilate();
        }

        Log.Info("Camadas de acabamento:\n" + string.Join("\n", lines));

        var title = failed == 0
            ? $"Camadas criadas em {Dialogs.Count(rows.Count, "ambiente", "ambientes")}"
            : $"Camadas criadas em {rows.Count - failed} de {Dialogs.Count(rows.Count, "ambiente", "ambientes")}";
        var message = $"{plaster} reboco · {paint} pintura · {baseboards} rodapé · {openings} janelas recortadas. Um Ctrl+Z desfaz tudo.";
        if (warnings > 0)
            lines.Add($"{warnings} avisos do Revit foram ignorados (detalhes no log).");

        return new FinishSummary(title, message, lines);
    }

    private static FinishSummary Remove(
        Document document, FinishRules rules, IReadOnlyList<RoomRow> rows, Dictionary<long, Room> rooms,
        IReadOnlyDictionary<string, List<ElementId>> layersByRoom)
    {
        var builder = new FinishLayerBuilder(document, rules);
        var total = 0;
        var lines = new List<string>();

        using (var transaction = new Transaction(document, "Bohrer: Remover camadas de acabamento"))
        {
            WarningSwallower.AttachTo(transaction);
            transaction.Start();
            foreach (var row in rows.Where(row => row.HasBohrerLayers))
            {
                if (!rooms.TryGetValue(row.RoomId, out var room))
                    continue;

                var removed = builder.Remove(room, layersByRoom);
                total += removed;
                lines.Add($"✓ {Label(row)}: {removed} camadas apagadas");
            }

            transaction.Commit();
        }

        Log.Info("Remover camadas:\n" + string.Join("\n", lines));
        return new FinishSummary(
            Dialogs.Count(total, "camada apagada", "camadas apagadas"),
            $"Em {Dialogs.Count(lines.Count, "ambiente", "ambientes")}. Um Ctrl+Z desfaz tudo.",
            lines);
    }

    /// <summary>Junta as camadas criadas às vizinhas da mesma face em outro ambiente (linha de separação).</summary>
    private static List<string> MergeAcrossRooms(Document document, FinishLayerBuilder builder, List<ElementId> seeds, IEnumerable<Room> rooms)
    {
        var byUniqueId = rooms.GroupBy(room => room.UniqueId).ToDictionary(group => group.Key, group => group.First());
        using var transaction = new Transaction(document, "Bohrer: Camadas contínuas entre ambientes");
        WarningSwallower.AttachTo(transaction);
        transaction.Start();
        try
        {
            var lines = new LayerContinuity(document, builder).Merge(seeds, id => byUniqueId.GetValueOrDefault(id), new RoomFinishResult());
            if (transaction.Commit() != TransactionStatus.Committed)
                return new List<string> { "⚠ as camadas contínuas entre ambientes não foram unidas (o Revit recusou)" };
            return lines;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            if (transaction.HasStarted() && !transaction.HasEnded())
                transaction.RollBack();
            Log.Error("Camadas contínuas entre ambientes não unidas.", ex);
            return new List<string> { $"⚠ as camadas contínuas entre ambientes não foram unidas: {ex.Message}" };
        }
    }

    private sealed record FinishSummary(string Title, string Message, List<string> Lines);

    /// <summary>
    /// Situação de um ambiente de outra Design Option (não a ativa); nulo quando pode ser criado. Um ambiente do Main
    /// pode: com uma opção ativa, as camadas dele vão para ela.
    /// </summary>
    private static string? OtherOptionStatus(Room room, ElementId activeOption)
    {
        var roomOption = room.DesignOption;
        if (roomOption is null || roomOption.Id == activeOption)
            return null;

        return $"Na Design Option {System.Text.RegularExpressions.Regex.Replace(roomOption.Name, @"\s*<[^>]*>\s*$", string.Empty)}: ative-a para criar";
    }

    private static string Describe(string label, RoomFinishResult result)
    {
        var parts = new List<string>();
        if (result.PlasterWalls > 0)
            parts.Add($"{result.PlasterWalls} reboco");
        if (result.PaintWalls > 0)
            parts.Add($"{result.PaintWalls} pintura");
        if (result.Baseboards > 0)
            parts.Add($"{result.Baseboards} rodapé");
        if (result.Openings > 0)
            parts.Add($"{result.Openings} janelas recortadas");

        var line = $"✓ {label}: " + (parts.Count > 0 ? string.Join(", ", parts) : "nenhuma parede ou pilar no contorno");
        if (result.Removed > 0)
            line += $" (substituiu {result.Removed} camadas)";
        if (result.Notes.Count > 0)
            line += $"; {string.Join("; ", result.Notes.Distinct())}";
        return line;
    }

    private static string Label(RoomRow row) => string.IsNullOrEmpty(row.Number) ? row.Name : $"{row.Number} {row.Name}";

    private static WallType? WallTypeOf(Document document, TypeOption option) =>
        option.Id is { } id ? document.GetElement(new ElementId(id)) as WallType : null;

    private static double? Feet(double? centimeters) => centimeters is { } value ? LengthUnits.FromCentimeters(value) : null;

    private static Dictionary<string, TypeOption> ByName(IEnumerable<TypeOption> options) =>
        options.GroupBy(option => option.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.CurrentCultureIgnoreCase);

    private static TypeOption Lookup(Dictionary<string, TypeOption> options, string? name) =>
        name is not null && options.TryGetValue(name, out var option) ? option : TypeOption.None;
}
