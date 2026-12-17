using System.Globalization;
using System.Text.RegularExpressions;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Core.Storeys;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Features.Visualization.IsolateStorey;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Storage;
using Bohrer.Revit.Shared.Icons;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Detailing.CeilingTrims;

[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.Detailing, "Tabicas e\nCantoneiras", IconKeys.CeilingTrims,
    Order = 20,
    ToolTip = "Cria tabicas ou cantoneiras nas bordas dos forros, a partir de uma tabela de forros.",
    Description = "Escolha na tabela se cada forro recebe tabica, cantoneira ou nada. A peça vai na aresta de cima do forro, " +
                  "nos trechos encostados em parede, pilar ou sanca (e nas bordas livres dos desníveis), uma peça por trecho reto, com os cantos em meia-esquadria.\n\n" +
                  "As peças são Modelo Genérico (exportam como IfcCovering), soltas, fora dos grupos. Rodar de novo substitui só " +
                  "as peças do Bohrer.\n\n" +
                  "Em Configurações › Tabicas e Cantoneiras: nome, perfil, subperfil, material e deslocamentos de cada peça.",
    Availability = typeof(ProjectDocumentAvailability))]
public sealed class CeilingTrimsCommand : BohrerCommand
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly string[] ManualWords = { "TABICA", "CANTONEIRA" };

    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        if (document.IsReadOnly)
            throw new UserMessageException("O arquivo está aberto somente para leitura.");

        var ceilings = new FilteredElementCollector(document).OfClass(typeof(Ceiling)).Cast<Ceiling>().ToList();
        if (ceilings.Count == 0)
            throw new UserMessageException("O modelo não tem forros (Ceilings).");

        var modelSettings = ModelSettingsStorage.Load(document);
        var settings = modelSettings.CeilingTrims ?? new CeilingTrimSettings();
        var marks = TrimStorage.FindByCeiling(document);
        var markedIds = marks.Values.SelectMany(list => list).Select(mark => mark.PieceId).ToHashSet();
        var manual = ManualPieces(document, markedIds);
        var activeOption = DesignOption.GetActiveDesignOptionId(document);
        var storeys = new StoreyClassifier(StoreyQueries.GetLevels(document));
        var roomFinder = new RoomFinder(document);

        var rows = new List<CeilingRow>();
        var manualCount = 0;
        foreach (var ceiling in ceilings)
        {
            var shape = ReadShape(ceiling);
            var row = CreateRow(document, ceiling, shape, settings, marks, manual, activeOption, storeys, roomFinder, out var hasManual);
            if (hasManual)
                manualCount++;
            rows.Add(row);
        }

        rows = rows.OrderBy(row => row.StoreyElevation)
            .ThenBy(row => row.RoomName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.CeilingId)
            .ToList();
        var otherOptions = rows.Count(row => !row.CanSelect && (row.Status.StartsWith("Na opção", StringComparison.Ordinal)
                                                                || row.Status.StartsWith("Do Main Model", StringComparison.Ordinal)));
        var explanation =
            "Marque os forros, escolha Tabica, Cantoneira ou Nenhum e clique em Criar peças. A peça vai na aresta de cima do forro, " +
            "nos trechos encostados em parede, pilar ou sanca" + (settings.FreeEdges ? " e nas bordas livres (desníveis)" : string.Empty) +
            "; onde o forro encosta em outro na mesma altura, não. Rodar de novo substitui só as peças do Bohrer. " +
            "Perfil, material e deslocamentos: Configurações › Tabicas e Cantoneiras." +
            (otherOptions > 0 ? " Forros de outra opção de projeto ficam só para consulta: ative a opção na barra de status e abra a janela de novo." : string.Empty);
        var warning = manualCount > 0
            ? $"{Dialogs.Count(manualCount, "forro já tem", "forros já têm")} tabica ou cantoneira feita à mão (coluna Situação). " +
              "O Bohrer não apaga essas peças: apague-as antes de criar, senão ficam duas."
            : null;

        var designOptions = new FilteredElementCollector(document)
            .OfClass(typeof(DesignOption))
            .Cast<DesignOption>()
            .Select(OptionLabel)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var activeLabel = document.GetElement(activeOption) is DesignOption active ? OptionLabel(active) : null;
        var viewModel = new CeilingTrimsViewModel(rows, explanation, warning, designOptions, activeLabel);
        var window = new CeilingTrimsWindow(viewModel);
        WindowOwner.Attach(window, context.MainWindowHandle);
        if (window.ShowDialog() != true)
            return Result.Cancelled;

        var selected = viewModel.SelectedRows;
        if (selected.Count == 0)
            return Result.Cancelled;

        var byId = ceilings.ToDictionary(ceiling => ceiling.Id.Value);
        var finishes = selected.Select(row => row.Finish.Finish).Where(finish => finish != TrimFinish.None).Distinct().ToList();
        var styles = finishes.ToDictionary(finish => finish, finish => ResolveStyle(document, finish, settings.Style(finish)));
        if (styles.Count == 2 && string.Equals(styles[TrimFinish.Tabica].Spec.FamilyName, styles[TrimFinish.Cantoneira].Spec.FamilyName, StringComparison.CurrentCultureIgnoreCase))
            throw new UserMessageException("A tabica e a cantoneira estão com o mesmo nome em Configurações › Tabicas e Cantoneiras. Dê um nome diferente a cada uma.");

        var requests = selected.Select(row => new TrimRequest(byId[row.CeilingId], row.Finish.Finish)).ToList();
        var engine = new CeilingTrimEngine(document, new TrimEngineOptions(settings.SancaKeywords, settings.CopyParameters, settings.FreeEdges));
        TrimRunResult result;
        using (var group = new TransactionGroup(document, "Bohrer: Tabicas e Cantoneiras"))
        {
            group.Start();
            result = engine.Run(requests, styles);

            foreach (var row in selected)
                settings.RememberFinish(row.TypeName, row.Finish.Finish);
            modelSettings.CeilingTrims = settings;
            using (var transaction = new Transaction(document, "Bohrer: lembrar acabamentos"))
            {
                transaction.Start();
                ModelSettingsStorage.Save(document, modelSettings);
                transaction.Commit();
            }

            group.Assimilate();
        }

        Report(result, rows.ToDictionary(row => row.CeilingId));
        return Result.Succeeded;
    }

    private static CeilingShape? ReadShape(Ceiling ceiling)
    {
        try
        {
            return CeilingShape.Read(ceiling);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            Log.Warn($"Forro {ceiling.Id.Value}: geometria ilegível ({ex.Message}).");
            return null;
        }
    }

    private static CeilingRow CreateRow(
        Document document, Ceiling ceiling, CeilingShape? shape, CeilingTrimSettings settings, IReadOnlyDictionary<string, List<TrimMark>> marks,
        IReadOnlyList<ManualPiece> manual, ElementId activeOption, StoreyClassifier storeys, RoomFinder roomFinder, out bool hasManual)
    {
        var level = document.GetElement(ceiling.LevelId) as Level;
        var storey = level is null ? null : storeys.StoreyOfLevel(level.Id.Value);
        var storeyName = storey?.Name ?? level?.Name ?? string.Empty;
        var storeyElevation = storey?.Elevation ?? level?.ProjectElevation ?? 0;
        var typeName = document.GetElement(ceiling.GetTypeId())?.Name ?? string.Empty;
        var height = Autodesk.Revit.DB.UnitUtils.ConvertFromInternalUnits(
            ceiling.get_Parameter(BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM)?.AsDouble() ?? 0, UnitTypeId.Centimeters);
        var room = shape?.FindRoom(roomFinder);
        var roomName = room?.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? string.Empty;

        var own = marks.TryGetValue(ceiling.UniqueId, out var list) ? list.Where(mark => document.GetElement(mark.PieceId) != null).ToList() : new List<TrimMark>();
        var current = own.Count > 0 ? own[0].Finish : TrimFinish.None;
        var parts = new List<string>();
        var problem = false;
        if (own.Count > 0)
        {
            parts.Add($"{FinishName(current)} do Bohrer: {Dialogs.Count(own.Count, "peça", "peças")}");
            if (shape is not null && own.Any(mark => mark.Fingerprint != shape.Fingerprint))
            {
                parts.Add("o forro mudou depois das peças: refaça");
                problem = true;
            }
        }

        var manualHere = shape is null ? null : manual.FirstOrDefault(piece => piece.Touches(ceiling, shape));
        hasManual = manualHere is not null;
        if (manualHere is not null)
        {
            parts.Add($"peça feita à mão (id {manualHere.Id})");
            problem = true;
        }

        var canSelect = true;
        var ceilingOption = ceiling.DesignOption?.Id ?? ElementId.InvalidElementId;
        if (ceilingOption != activeOption)
        {
            canSelect = false;
            parts.Insert(0, ceiling.DesignOption is { } option
                ? $"Na opção {OptionLabel(option)}: ative-a para criar"
                : "Do Main Model: ative o Main Model para criar");
        }
        else if (shape is null)
        {
            canSelect = false;
            problem = true;
            parts.Insert(0, "Forro inclinado ou sem face de cima plana: fica de fora");
        }

        var status = parts.Count == 0 ? "—" : string.Join(" · ", parts);
        return new CeilingRow(ceiling.Id.Value, storeyName, storeyElevation, roomName, typeName, height, current,
            settings.SuggestedFinish(typeName), status, canSelect, problem,
            ceiling.DesignOption is { } ceilingDesignOption ? OptionLabel(ceilingDesignOption) : CeilingTrimsViewModel.MainModel);
    }

    /// <summary>Tabicas e cantoneiras feitas à mão (família com TABICA ou CANTONEIRA no nome, que não são do Bohrer).</summary>
    private static List<ManualPiece> ManualPieces(Document document, ISet<ElementId> bohrerPieces) =>
        new FilteredElementCollector(document)
            .OfClass(typeof(FamilyInstance))
            .Cast<FamilyInstance>()
            .Where(instance => !bohrerPieces.Contains(instance.Id))
            .Where(instance => ManualWords.Any(word =>
                instance.Symbol.Family.Name.Contains(word, StringComparison.CurrentCultureIgnoreCase)
                || instance.Symbol.Name.Contains(word, StringComparison.CurrentCultureIgnoreCase)))
            .Select(instance => (Instance: instance, Box: instance.get_BoundingBox(null)))
            .Where(item => item.Box is not null)
            .Select(item => new ManualPiece(item.Instance.Id.Value, item.Box!, item.Instance.DesignOption?.Id))
            .ToList();

    private static TrimStyle ResolveStyle(Document document, TrimFinish finish, TrimStyleSettings style)
    {
        var label = finish == TrimFinish.Tabica ? "tabica" : "cantoneira";
        if (string.IsNullOrWhiteSpace(style.Name))
            throw new UserMessageException($"Dê um nome à {label} em Configurações › Tabicas e Cantoneiras.");

        var profiles = new FilteredElementCollector(document)
            .OfCategory(BuiltInCategory.OST_ProfileFamilies)
            .WhereElementIsElementType()
            .OfType<FamilySymbol>()
            .Where(symbol => string.Equals(symbol.Family.Name, style.ProfileFamily, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(symbol => symbol.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (profiles.Count == 0)
        {
            throw new UserMessageException(
                $"O perfil da {label} (\"{style.ProfileFamily}\") não está no modelo. Carregue a família de perfil ou escolha outra em Configurações › Tabicas e Cantoneiras.");
        }

        var profile = string.IsNullOrWhiteSpace(style.ProfileType)
            ? profiles[0]
            : profiles.FirstOrDefault(symbol => string.Equals(symbol.Name, style.ProfileType, StringComparison.CurrentCultureIgnoreCase))
              ?? throw new UserMessageException(
                  $"O subperfil \"{style.ProfileType}\" da {label} não existe no perfil \"{style.ProfileFamily}\". Escolha outro em Configurações › Tabicas e Cantoneiras.");

        var material = new FilteredElementCollector(document).OfClass(typeof(Material)).Cast<Material>()
            .FirstOrDefault(item => string.Equals(item.Name, style.Material, StringComparison.CurrentCultureIgnoreCase));
        if (material is null && !string.IsNullOrWhiteSpace(style.Material))
            Log.Warn($"Material da {label} \"{style.Material}\" não está no modelo: a peça fica com o material da categoria.");

        var spec = new TrimFamilySpec(
            style.Name.Trim(), profile, Bohrer.Core.Storeys.LengthUnits.FromCentimeters(style.HorizontalOffsetCm),
            Bohrer.Core.Storeys.LengthUnits.FromCentimeters(style.VerticalOffsetCm), style.AngleDegrees, style.Flipped,
            string.IsNullOrWhiteSpace(style.Subcategory) ? "CANTONEIRA/ TABICA" : style.Subcategory.Trim());
        return new TrimStyle(finish, spec, profile.Name, material?.Id ?? ElementId.InvalidElementId, "MOLDING");
    }

    private static void Report(TrimRunResult result, IReadOnlyDictionary<long, CeilingRow> rows)
    {
        var lines = new List<string>();
        foreach (var item in result.Ceilings)
        {
            var row = rows[item.CeilingId.Value];
            var label = $"{row.StoreyName} / {(row.RoomName.Length > 0 ? row.RoomName : "sem ambiente")} (forro {item.CeilingId.Value})";
            if (item.Skipped)
            {
                lines.Add($"⚠ {label}: {item.Problem}");
                continue;
            }

            if (item.Problem is { } problem)
            {
                lines.Add($"{(problem.StartsWith("erro", StringComparison.Ordinal) ? "✗" : "⚠")} {label}: {problem}");
                continue;
            }

            if (item.Finish == TrimFinish.None)
            {
                lines.Add($"✓ {label}: {(item.Removed > 0 ? $"{Dialogs.Count(item.Removed, "peça apagada", "peças apagadas")}" : "sem peças")}");
                continue;
            }

            var line = $"✓ {label}: {FinishName(item.Finish).ToLowerInvariant()}, {Dialogs.Count(item.Pieces, "peça", "peças")}, " +
                       $"{(item.Length * 0.3048).ToString("0.00", PtBr)} m";
            if (item.Removed > 0)
                line += $" (substituiu {item.Removed})";
            lines.Add(line);
            if (row.Status.Contains("feita à mão", StringComparison.Ordinal))
                lines.Add($"⚠ {label}: já tinha peça feita à mão; ficaram as duas");
        }

        if (result.MissingParameters.Count > 0)
        {
            lines.Add($"⚠ As peças não têm {string.Join(", ", result.MissingParameters)}: ligue o parâmetro à categoria Modelo Genérico " +
                      "para as peças receberem o valor do forro.");
        }

        var done = result.Ceilings.Where(item => !item.Skipped && item.Problem is null).ToList();
        var tabica = done.Where(item => item.Finish == TrimFinish.Tabica).Sum(item => item.Length) * 0.3048;
        var cantoneira = done.Where(item => item.Finish == TrimFinish.Cantoneira).Sum(item => item.Length) * 0.3048;
        var pieces = done.Sum(item => item.Pieces);
        var message = $"{Dialogs.Count(pieces, "peça criada", "peças criadas")}: {tabica.ToString("0.00", PtBr)} m de tabica e " +
                      $"{cantoneira.ToString("0.00", PtBr)} m de cantoneira.";
        Log.Info($"Tabicas e Cantoneiras: {result.Ceilings.Count} forros, {pieces} peças, tabica {tabica:0.00} m, cantoneira {cantoneira:0.00} m; famílias {string.Join(", ", result.Families)}.");
        foreach (var line in lines.Where(line => !line.StartsWith('✓')))
            Log.Info("Tabicas e Cantoneiras: " + line);
        Dialogs.Summary("Tabicas e Cantoneiras", message, lines);
    }

    private static string FinishName(TrimFinish finish) => finish switch
    {
        TrimFinish.Tabica => "Tabica",
        TrimFinish.Cantoneira => "Cantoneira",
        _ => "Nenhum",
    };

    private static string OptionLabel(DesignOption option) => Regex.Replace(option.Name, @"\s*<[^>]*>\s*$", string.Empty);

    /// <summary>Peça feita à mão: a caixa dela e a opção de projeto.</summary>
    private sealed record ManualPiece(long Id, BoundingBoxXYZ Box, ElementId? Option)
    {
        private const double Tolerance = 5 / 30.48;

        /// <summary>Encosta na borda do forro: caixa sobre o forro e na altura da face de cima.</summary>
        public bool Touches(Ceiling ceiling, CeilingShape shape)
        {
            if (Option is not null && Option != ElementId.InvalidElementId && Option != ceiling.DesignOption?.Id)
                return false;
            var box = ceiling.get_BoundingBox(null);
            if (box is null)
                return false;
            return Box.Min.X <= box.Max.X + Tolerance && Box.Max.X >= box.Min.X - Tolerance
                   && Box.Min.Y <= box.Max.Y + Tolerance && Box.Max.Y >= box.Min.Y - Tolerance
                   && Box.Max.Z >= shape.BottomZ - Tolerance && Box.Min.Z <= shape.TopZ + Tolerance
                   && OverlapRatio(box) > 0.5;
        }

        /// <summary>Quanto da caixa da peça cai dentro da caixa do forro (em planta).</summary>
        private double OverlapRatio(BoundingBoxXYZ box)
        {
            var width = Math.Min(Box.Max.X, box.Max.X + Tolerance) - Math.Max(Box.Min.X, box.Min.X - Tolerance);
            var depth = Math.Min(Box.Max.Y, box.Max.Y + Tolerance) - Math.Max(Box.Min.Y, box.Min.Y - Tolerance);
            var area = Math.Max(1e-9, (Box.Max.X - Box.Min.X) * (Box.Max.Y - Box.Min.Y));
            return Math.Max(0, width) * Math.Max(0, depth) / area;
        }
    }
}
