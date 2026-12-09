using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Core.Parameters;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Features.Verification.ParameterCheck;
using Bohrer.Revit.Infrastructure.Logging;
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

        var viewModel = new SettingsViewModel(matrix, document.IsReadOnly);
        var window = new SettingsWindow(viewModel);
        WindowOwner.Attach(window, context.MainWindowHandle);
        if (window.ShowDialog() != true)
            return Result.Cancelled;

        if (!matrix.IsDirty)
            return Result.Succeeded;

        matrix.ApplyTo(modelSettings.ParameterCategories);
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
        return Result.Succeeded;
    }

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
