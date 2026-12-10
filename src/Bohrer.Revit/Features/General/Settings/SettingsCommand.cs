using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Core.Parameters;
using System.Text.Json;
using Bohrer.Core.Storeys;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Features.Detailing.FinishLayers;
using Bohrer.Revit.Features.Verification.ParameterCheck;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Infrastructure.Storage;
using Bohrer.Revit.Shared.Icons;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.General.Settings;

[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.General, "Configurações", IconKeys.Settings,
    Order = 90,
    ToolTip = "Ajustes dos botões do Bohrer, gravados no modelo.",
    Description = "Aba Parâmetro: uma matriz com os parâmetros nas linhas e as categorias nas colunas. " +
                  "Marque em quais categorias o botão Parâmetro confere cada parâmetro.\n\n" +
                  "Aba Camadas: o padrão de reboco, pintura e rodapé do botão Aplicar padrão e o que cada tipo de " +
                  "parede base recebe (ex.: alvenaria só reboco, drywall sem reboco).\n\n" +
                  "Aba Cota de nível: as palavras do nome do tipo de piso que reconhecem o contrapiso e o revestimento.\n\n" +
                  "Fica gravado no modelo e vale para todos que abrirem o arquivo.",
    Availability = typeof(ProjectDocumentAvailability))]
public sealed class SettingsCommand : BohrerCommand
{
    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        var modelSettings = ModelSettingsStorage.Load(document);
        var portuguese = context.Application.Application.Language == LanguageType.Brazilian_Portuguese;
        var matrix = CreateParameterMatrix(document, modelSettings.ParameterCategories, portuguese);
        var finish = CreateFinishSettings(document, modelSettings);
        var finishBefore = FinishJson(modelSettings.FinishDefault, modelSettings.WallFinishRules);
        var spotBasis = modelSettings.SpotElevation ?? SettingsStore.Load().SpotElevation;
        var spot = CreateSpotSettings(document, spotBasis);

        var viewModel = new SettingsViewModel(matrix, finish, spot, document.IsReadOnly);
        var window = new SettingsWindow(viewModel);
        WindowOwner.Attach(window, context.MainWindowHandle);
        if (window.ShowDialog() != true)
            return Result.Cancelled;

        var finishDefault = finish.DefaultChoice;
        var wallRules = finish.Rules(modelSettings.WallFinishRules);
        var finishDirty = FinishJson(finishDefault, wallRules) != finishBefore;
        var spotSettings = spot.ToSettings(spotBasis);
        var spotDirty = JsonSerializer.Serialize(spotSettings) != JsonSerializer.Serialize(spotBasis);
        if (!matrix.IsDirty && !finishDirty && !spotDirty)
            return Result.Succeeded;

        matrix.ApplyTo(modelSettings.ParameterCategories);
        modelSettings.FinishDefault = finishDefault;
        modelSettings.WallFinishRules = wallRules;
        if (spotDirty)
            modelSettings.SpotElevation = spotSettings;
        using (var transaction = new Transaction(document, "Bohrer: Configurações"))
        {
            transaction.Start();
            ModelSettingsStorage.Save(document, modelSettings);
            if (transaction.Commit() != TransactionStatus.Committed)
                throw new UserMessageException("O Revit não gravou as configurações no modelo.");
        }

        var categories = modelSettings.ParameterCategories;
        var changes = categories.Excluded.Select(pair => $"{pair.Key} sem {string.Join(", ", pair.Value)}")
            .Concat(categories.Included.Select(pair => $"{pair.Key} também em {string.Join(", ", pair.Value)}"))
            .ToList();
        Log.Info("Configurações do Parâmetro gravadas no modelo: " +
                 (changes.Count == 0 ? "padrão (categorias que têm o parâmetro)." : string.Join("; ", changes)));
        if (finishDirty)
        {
            Log.Info("Configurações das Camadas gravadas no modelo: padrão " +
                     (finishDefault is null ? "(nenhum)" : JsonSerializer.Serialize(finishDefault)) + "; paredes: " +
                     (wallRules.Count == 0 ? "regra padrão" : string.Join("; ", wallRules.Select(pair => $"{pair.Key} recebe {pair.Value}"))));
        }

        if (spotDirty)
        {
            Log.Info($"Configurações da Cota de nível gravadas no modelo: contrapiso {string.Join(", ", spotSettings.ScreedKeywords)}; " +
                     $"revestimento {string.Join(", ", spotSettings.FinishKeywords)}; folga {spotSettings.MaxGapCm:0.##} cm.");
        }

        return Result.Succeeded;
    }

    /// <summary>Aba Cota de nível: as palavras em uso e os tipos de piso do modelo (espessura e quantos pisos).</summary>
    private static SpotSettingsViewModel CreateSpotSettings(Document document, SpotElevationSettings settings)
    {
        var counts = new FilteredElementCollector(document)
            .OfClass(typeof(Floor))
            .WhereElementIsNotElementType()
            .GroupBy(floor => floor.GetTypeId().Value)
            .ToDictionary(group => group.Key, group => group.Count());
        var floors = new FilteredElementCollector(document)
            .OfClass(typeof(FloorType))
            .Cast<FloorType>()
            .GroupBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(group =>
            {
                var type = group.First();
                var thickness = type.get_Parameter(BuiltInParameter.FLOOR_ATTR_DEFAULT_THICKNESS_PARAM)?.AsDouble()
                                ?? type.GetCompoundStructure()?.GetWidth() ?? 0;
                return new FloorTypeRow(type.Name, LengthUnits.ToCentimeters(thickness), group.Sum(item => counts.GetValueOrDefault(item.Id.Value)));
            })
            .OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return new SpotSettingsViewModel(settings, floors);
    }

    private static string FinishJson(RoomFinishChoice? finishDefault, IReadOnlyDictionary<string, WallFinishRule> rules) =>
        JsonSerializer.Serialize(new
        {
            Default = finishDefault,
            Rules = rules.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToList(),
        });

    /// <summary>Aba Camadas: tipos finos (reboco e pintura), rodapés, o padrão gravado e os tipos de parede base.</summary>
    private static FinishSettingsViewModel CreateFinishSettings(Document document, ModelSettings modelSettings)
    {
        var allWallTypes = new FilteredElementCollector(document)
            .OfClass(typeof(WallType))
            .Cast<WallType>()
            .OrderBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var rules = new FinishRules(SettingsStore.Load().FinishLayers, modelSettings.WallFinishRules, allWallTypes);
        var layerOptions = allWallTypes
            .Where(rules.IsLayerType)
            .Select(type => new TypeOption(type.Id.Value, type.Name, $"{type.Name}  ({LengthUnits.ToCentimeters(type.Width):0.##} cm)"))
            .ToList();
        var baseboardOptions = new FilteredElementCollector(document)
            .OfCategory(BuiltInCategory.OST_Cornices)
            .WhereElementIsElementType()
            .Cast<ElementType>()
            .OrderBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(type => new TypeOption(type.Id.Value, type.Name, type.Name))
            .ToList();

        var defaultRow = new RoomRow(0, string.Empty, 0, string.Empty, "Padrão", string.Empty, false, 0);
        if (modelSettings.FinishDefault is { } choice)
            defaultRow.Restore(choice, name => Find(layerOptions, name), name => Find(baseboardOptions, name));

        var counts = new FilteredElementCollector(document)
            .OfClass(typeof(Wall))
            .Cast<Wall>()
            .GroupBy(wall => wall.GetTypeId().Value)
            .ToDictionary(group => group.Key, group => group.Count());
        var walls = allWallTypes
            .Where(rules.IsBaseType)
            .GroupBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(group =>
            {
                var type = group.First();
                var count = group.Sum(item => counts.GetValueOrDefault(item.Id.Value));
                return new WallRuleRow(type.Name, LengthUnits.ToCentimeters(type.Width), count, rules.DefaultRule(type.Name), rules.RuleFor(type.Name));
            })
            .ToList();

        return new FinishSettingsViewModel(layerOptions, baseboardOptions, defaultRow, walls);
    }

    private static TypeOption Find(IEnumerable<TypeOption> options, string? name) =>
        name is null
            ? TypeOption.None
            : options.FirstOrDefault(option => string.Equals(option.Name, name, StringComparison.CurrentCultureIgnoreCase)) ?? TypeOption.None;

    private static ParameterMatrixViewModel CreateParameterMatrix(Document document, CategorySelection selection, bool portuguese)
    {
        var columns = CheckColumns.All
            .Select(column => (Definition: column, Label: column.Label(document, portuguese)))
            .OrderBy(column => column.Label, StringComparer.CurrentCultureIgnoreCase)
            .Select((column, index) => new MatrixColumn(
                index,
                column.Definition.Key,
                column.Label,
                (column.Definition.Categories.Count > 1 ? column.Definition.Description(document) + "\n" : string.Empty) +
                (column.Definition.Note is { } note ? note + "\n" : string.Empty) +
                "Clique para marcar ou desmarcar a coluna."))
            .ToList();

        var definitions = CheckColumns.All.ToDictionary(column => column.Key, StringComparer.OrdinalIgnoreCase);
        var presence = new ParameterPresence(document, CheckColumns.Categories);
        var rows = ParameterCatalog.Find(document, CheckColumns.Categories)
            .Select(parameter =>
            {
                var cells = columns
                    .Select(column =>
                    {
                        var hasParameter = CheckColumns.HasParameter(definitions[column.Key], parameter, presence);
                        return new MatrixCell(hasParameter, selection.IsChecked(parameter.Name, column.Key, hasParameter));
                    })
                    .ToList();
                return new MatrixRow(parameter.Name, cells);
            })
            .ToList();

        return new ParameterMatrixViewModel(columns, rows);
    }
}
