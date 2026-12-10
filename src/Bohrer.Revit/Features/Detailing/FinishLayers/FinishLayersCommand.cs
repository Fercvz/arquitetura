using System.Globalization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using Bohrer.Core.Storeys;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Features.Visualization.IsolateStorey;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Infrastructure.Storage;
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
                  "Rodar de novo substitui as camadas do Bohrer. Ambientes com acabamento feito à mão ficam de fora.\n\n" +
                  "Em Configurações › Camadas: o padrão do botão Aplicar padrão e o que cada tipo de parede recebe.",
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
        var modelSettings = ModelSettingsStorage.Load(document);
        var allWallTypes = new FilteredElementCollector(document).OfClass(typeof(WallType)).Cast<WallType>().ToList();
        var rules = new FinishRules(finishSettings, modelSettings.WallFinishRules, allWallTypes);
        if (rules.ThinBases.Any())
            Log.Info("Camadas: tipos finos tratados como parede base (o modelo tem o mesmo tipo mais grosso): " + string.Join(", ", rules.ThinBases) + ".");

        var rooms = new FilteredElementCollector(document)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<Room>()
            .Where(room => room.Area > 0 && room.Location is not null && room.Level is not null)
            .ToList();
        if (rooms.Count == 0)
            throw new UserMessageException("O modelo não tem ambientes (Rooms) colocados e fechados.");

        var wallTypes = allWallTypes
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
        var storeys = new StoreyClassifier(StoreyQueries.GetLevels(document));
        LogAuxiliaryLevels(storeys, rooms);
        var rows = rooms
            .Select(room => CreateRow(document, room, rules, layersByRoom, activeOption, storeys))
            .OrderBy(row => row.StoreyElevation)
            .ThenBy(row => row.LevelElevation)
            .ThenBy(row => row.Number, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        foreach (var row in rows)
        {
            if (finishSettings.ByRoomName.TryGetValue(row.NameKey, out var choice))
                row.Restore(choice, name => Lookup(wallByName, name), name => Lookup(baseboardByName, name));
        }

        // Padrão das Configurações (gravado no modelo), para o botão Aplicar padrão.
        RoomRow? defaultRow = null;
        if (modelSettings.FinishDefault is { } finishDefault)
        {
            defaultRow = new RoomRow(0, string.Empty, 0, string.Empty, "Padrão", string.Empty, false, 0);
            defaultRow.Restore(finishDefault, name => Lookup(wallByName, name), name => Lookup(baseboardByName, name));
        }

        var designOptions = new FilteredElementCollector(document)
            .OfClass(typeof(DesignOption))
            .Cast<DesignOption>()
            .Select(OptionLabel)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var activeLabel = document.GetElement(activeOption) is DesignOption active ? OptionLabel(active) : null;
        var viewModel = new FinishLayersViewModel(rows, wallOptions, baseboardOptions, defaultRow, designOptions, activeLabel);
        var window = new FinishLayersWindow(viewModel);
        WindowOwner.Attach(window, context.MainWindowHandle);
        if (window.ShowDialog() != true || viewModel.Action == FinishAction.None)
            return Result.Cancelled;

        var selected = viewModel.SelectedRows;
        var roomsById = rooms.ToDictionary(room => room.Id.Value);
        var scope = VisibleScope.Of(document, context.UiDocument.ActiveView);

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
                    var rebuilt = Create(document, rules, partners, roomsById, FinishLayerStorage.FindByRoom(document), partners, scope);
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

        var created = Create(document, rules, selected.Concat(partners).ToList(), roomsById, layersByRoom, partners, scope);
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

    /// <summary>Níveis auxiliares com ambientes (ex.: o da escada) e o pavimento em que eles entram na janela.</summary>
    private static void LogAuxiliaryLevels(StoreyClassifier storeys, IEnumerable<Room> rooms)
    {
        var lines = rooms
            .Select(room => room.Level!)
            .GroupBy(level => level.Id.Value)
            .Select(group => (Level: group.First(), Storey: storeys.StoreyOfLevel(group.Key)))
            .Where(pair => pair.Storey is not null && pair.Storey.Id != pair.Level.Id.Value)
            .Select(pair => $"'{pair.Level.Name}' → {pair.Storey!.Name}")
            .ToList();
        if (lines.Count > 0)
            Log.Info("Camadas: ambientes em nível auxiliar entram no pavimento de baixo: " + string.Join("; ", lines) + ".");
    }

    private static RoomRow CreateRow(
        Document document, Room room, FinishRules rules, IReadOnlyDictionary<string, List<ElementId>> layersByRoom, ElementId activeOption,
        StoreyClassifier storeys)
    {
        var level = room.Level!;
        var storey = storeys.StoreyOfLevel(level.Id.Value);
        var storeyName = storey?.Name ?? level.Name;
        var storeyElevation = storey?.Elevation ?? level.ProjectElevation;
        var name = room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? string.Empty;
        var bohrerLayers = layersByRoom.TryGetValue(room.UniqueId, out var ids) ? ids.Count : 0;

        // O Revit cria as camadas na Design Option ativa: um ambiente de outra opção ganharia camadas no lugar
        // errado (e as opções sobrepostas, camadas umas sobre as outras).
        if (OtherOptionStatus(room, activeOption) is { } optionStatus)
            return new RoomRow(room.Id.Value, level.Name, level.ProjectElevation, room.Number ?? string.Empty, name, optionStatus, false, bohrerLayers,
                isOtherOption: true, optionName: OptionLabel(room.DesignOption), storeyName: storeyName, storeyElevation: storeyElevation);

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

        if (manual is not null)
            Log.Info($"Ambiente {room.Number} ({name}): acabamento manual na parede {manual.Id.Value} " +
                     $"({manual.WallType.Name}, {LengthUnits.ToCentimeters(manual.Width).ToString("0.##", PtBr)} cm): fica de fora.");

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

        return new RoomRow(room.Id.Value, level.Name, level.ProjectElevation, room.Number ?? string.Empty, name, status, manual is not null, bohrerLayers,
            optionName: OptionLabel(room.DesignOption), storeyName: storeyName, storeyElevation: storeyElevation);
    }

    private static FinishSummary Create(
        Document document, FinishRules rules, IReadOnlyList<RoomRow> rows, Dictionary<long, Room> rooms,
        IReadOnlyDictionary<string, List<ElementId>> layersByRoom, IReadOnlyCollection<RoomRow> partners, VisibleScope scope)
    {
        var builder = new FinishLayerBuilder(document, rules, scope.Elements);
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

                    if (builder.HasLooseEnds)
                        RestoreLooseEnds(document, builder, label);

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
            {
                lines.AddRange(MergeAcrossRooms(document, builder, seeds, rooms.Values));
                lines.AddRange(CloseCornersAcrossRooms(document, builder, rules, seeds, rooms.Values));
                HideInIsolatedViews(document, rows, rooms);
            }

            group.Assimilate();
        }

        // Conferência dos cantos do rodapé (só no log).
        var processed = rows.Where(row => rooms.TryGetValue(row.RoomId, out var room) && room.IsValidObject)
            .Select(row => rooms[row.RoomId].UniqueId)
            .ToHashSet();
        var (gaps, butt) = BaseboardCheck.Run(document, FinishLayerStorage.FindByRoom(document)
            .Where(pair => processed.Contains(pair.Key))
            .SelectMany(pair => pair.Value)
            .Distinct());
        Log.Info($"Rodapé: {gaps} encontros com fresta, {butt} fechados a topo (sem meia-esquadria).");

        lines.Insert(0, scope.Describe(builder.HiddenEdges));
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
    /// <summary>Pontas de camada soltas da parede do modelo: o Revit pode tê-las movido ao gravar; voltam ao canto.</summary>
    private static void RestoreLooseEnds(Document document, FinishLayerBuilder builder, string label)
    {
        using var transaction = new Transaction(document, $"Bohrer: Cantos de {label}");
        WarningSwallower.AttachTo(transaction);
        transaction.Start();
        try
        {
            builder.RestoreLooseEnds(label);
            if (transaction.Commit() != TransactionStatus.Committed)
                Log.Warn($"Cantos de {label}: o Revit não aceitou a volta das pontas.");
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            if (transaction.HasStarted() && !transaction.HasEnded())
                transaction.RollBack();
            Log.Warn($"Cantos de {label}: pontas não voltaram ao canto: {ex.Message}");
        }
    }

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

    /// <summary>Quinas com uma face em cada ambiente e pontas de parede fora dos ambientes (ver <see cref="LayerCorners"/>).</summary>
    private static List<string> CloseCornersAcrossRooms(Document document, FinishLayerBuilder builder, FinishRules rules, List<ElementId> seeds, IEnumerable<Room> rooms)
    {
        var byUniqueId = rooms.GroupBy(room => room.UniqueId).ToDictionary(group => group.Key, group => group.First());
        using var transaction = new Transaction(document, "Bohrer: Quinas entre ambientes");
        WarningSwallower.AttachTo(transaction);
        transaction.Start();
        try
        {
            var result = new RoomFinishResult();
            var lines = new LayerCorners(document, builder, rules).Close(seeds, id => byUniqueId.GetValueOrDefault(id), result);
            if (transaction.Commit() != TransactionStatus.Committed)
                return new List<string> { "⚠ as quinas entre ambientes não foram fechadas (o Revit recusou)" };
            return lines;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            if (transaction.HasStarted() && !transaction.HasEnded())
                transaction.RollBack();
            Log.Error("Quinas entre ambientes não fechadas.", ex);
            return new List<string> { $"⚠ as quinas entre ambientes não foram fechadas: {ex.Message}" };
        }
    }

    /// <summary>
    /// O rodapé não tem nível que o filtro do Isolar consiga usar: o que foi criado num pavimento é ocultado nas vistas
    /// isoladas dos outros pavimentos.
    /// </summary>
    private static void HideInIsolatedViews(Document document, IReadOnlyList<RoomRow> rows, Dictionary<long, Room> rooms)
    {
        var levelByRoom = rows
            .Where(row => rooms.TryGetValue(row.RoomId, out var room) && room.IsValidObject)
            .Select(row => rooms[row.RoomId])
            .ToDictionary(room => room.UniqueId, room => room.LevelId);
        var byLevel = FinishLayerStorage.FindByRoom(document)
            .Where(pair => levelByRoom.ContainsKey(pair.Key))
            .GroupBy(pair => levelByRoom[pair.Key])
            .ToDictionary(group => group.Key, group => group.SelectMany(pair => pair.Value).Distinct().ToList());

        using var transaction = new Transaction(document, "Bohrer: Ocultar camadas nas vistas isoladas");
        transaction.Start();
        try
        {
            Features.Visualization.IsolateStorey.IsolatedViews.HideOutside(document, byLevel);
            transaction.Commit();
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            transaction.RollBack();
            Log.Warn($"Camadas não ocultadas nas vistas isoladas: {ex.Message}");
        }
    }

    private sealed record FinishSummary(string Title, string Message, List<string> Lines);

    /// <summary>
    /// Paredes e pilares que recebem camada: os visíveis na vista ativa (ocultar elemento, filtro, categoria, opção de
    /// projeto). Uma vista sem o modelo (folha, tabela, vista de desenho) não limita nada.
    /// </summary>
    private sealed record VisibleScope(string? ViewName, ISet<ElementId>? Elements)
    {
        public static VisibleScope Of(Document document, View? view)
        {
            if (view is null || view.IsTemplate || view is not (View3D or ViewPlan or ViewSection))
                return new VisibleScope(null, null);

            var elements = new FilteredElementCollector(document, view.Id)
                .WherePasses(new ElementMulticategoryFilter(new[]
                    { BuiltInCategory.OST_Walls, BuiltInCategory.OST_Columns, BuiltInCategory.OST_StructuralColumns }))
                .WhereElementIsNotElementType()
                .ToElementIds()
                .ToHashSet();
            Log.Info($"Camadas: {elements.Count} paredes e pilares visíveis na vista '{view.Name}'.");
            return new VisibleScope(view.Name, elements);
        }

        public string Describe(int hiddenEdges) => ViewName is null
            ? "A vista ativa não mostra o modelo: valeram todas as paredes e pilares."
            : hiddenEdges == 0
                ? $"Só paredes e pilares visíveis na vista \"{ViewName}\"."
                : $"Só paredes e pilares visíveis na vista \"{ViewName}\": {Dialogs.Count(hiddenEdges, "trecho", "trechos")} de contorno " +
                  "com parede oculta ficaram sem camada.";
    }

    /// <summary>
    /// Situação de um ambiente de outra Design Option (não a ativa); nulo quando pode ser criado. Um ambiente do Main
    /// pode: com uma opção ativa, as camadas dele vão para ela.
    /// </summary>
    private static string? OtherOptionStatus(Room room, ElementId activeOption)
    {
        var roomOption = room.DesignOption;
        if (roomOption is null || roomOption.Id == activeOption)
            return null;

        return $"Na Design Option {OptionLabel(roomOption)}: ative-a para criar";
    }

    /// <summary>Nome da Design Option sem o "&lt;primary&gt;" que o Revit põe na principal; nula = Main Model.</summary>
    private static string OptionLabel(DesignOption? option) =>
        option is null
            ? FinishLayersViewModel.MainModel
            : System.Text.RegularExpressions.Regex.Replace(option.Name, @"\s*<[^>]*>\s*$", string.Empty);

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

        var line = $"✓ {label}: " + (parts.Count > 0 ? string.Join(", ", parts)
            : result.HiddenWalls ? "paredes ocultas na vista ativa, sem camada" : "nenhuma parede ou pilar no contorno");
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
