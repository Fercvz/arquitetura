using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

/// <summary>Uma vista 3D na tabela de isolamento em lote.</summary>
public sealed class BatchViewRow : ViewModelBase
{
    private bool _isSelected;
    private StoreyOption? _storey;

    public BatchViewRow(long viewId, string viewName, StoreyOption? storey, string currentStatus)
    {
        ViewId = viewId;
        ViewName = viewName;
        _storey = storey;
        CurrentStatus = currentStatus;
    }

    public long ViewId { get; }

    public string ViewName { get; }

    /// <summary>O que está aplicado hoje na vista (ex.: "Térreo, em 18/11 23:10").</summary>
    public string CurrentStatus { get; }

    public bool HasIfcInName => ViewNames.IsIfcView(ViewName);

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    /// <summary>Pavimento escolhido para a vista. Escolher um pavimento marca a linha.</summary>
    public StoreyOption? Storey
    {
        get => _storey;
        set
        {
            if (SetField(ref _storey, value) && value is not null)
                IsSelected = true;
        }
    }
}

public enum BatchAction
{
    None,
    Isolate,
    Restore,
}

/// <summary>Tabela Vista 3D × Pavimento para isolar ou restaurar várias vistas de uma vez.</summary>
public sealed class BatchIsolateViewModel : ViewModelBase
{
    private const double MaxToleranceCm = 100;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private bool _onlyIfcViews;
    private string _toleranceText;

    public BatchIsolateViewModel(IReadOnlyList<BatchViewRow> rows, IReadOnlyList<StoreyOption> storeys, bool usingAllLevels, double topToleranceCm)
    {
        Rows = new ObservableCollection<BatchViewRow>(rows);
        Storeys = storeys;
        UsingAllLevels = usingAllLevels;
        _toleranceText = topToleranceCm.ToString("0.##", PtBr);
        _onlyIfcViews = rows.Any(row => row.HasIfcInName);

        VisibleRows = CollectionViewSource.GetDefaultView(Rows);
        VisibleRows.Filter = item => item is BatchViewRow row && IsVisible(row);

        foreach (var row in Rows)
            row.PropertyChanged += (_, _) => RaiseCommandStates();
    }

    public ObservableCollection<BatchViewRow> Rows { get; }

    public ICollectionView VisibleRows { get; }

    public IReadOnlyList<StoreyOption> Storeys { get; }

    public bool UsingAllLevels { get; }

    public BatchAction Action { get; set; }

    public bool OnlyIfcViews
    {
        get => _onlyIfcViews;
        set
        {
            if (SetField(ref _onlyIfcViews, value))
            {
                VisibleRows.Refresh();
                RaiseCommandStates();
            }
        }
    }

    public string ToleranceText
    {
        get => _toleranceText;
        set
        {
            if (SetField(ref _toleranceText, value))
            {
                OnPropertyChanged(nameof(ToleranceError));
                OnPropertyChanged(nameof(HasToleranceError));
                RaiseCommandStates();
            }
        }
    }

    public double TopToleranceCm => TryParseTolerance(_toleranceText, out var value) ? value : 0;

    public string? ToleranceError =>
        TryParseTolerance(_toleranceText, out _) ? null : $"Informe um valor entre 0 e {MaxToleranceCm:0} cm.";

    public bool HasToleranceError => ToleranceError is not null;

    /// <summary>Linhas marcadas e visíveis no filtro atual.</summary>
    public IReadOnlyList<BatchViewRow> SelectedRows => Rows.Where(row => row.IsSelected && IsVisible(row)).ToList();

    public bool CanIsolate =>
        TryParseTolerance(_toleranceText, out _) && SelectedRows.Count > 0 && SelectedRows.All(row => row.Storey is not null);

    public bool CanRestore => SelectedRows.Count > 0;

    public string SelectionSummary
    {
        get
        {
            var selected = SelectedRows;
            var missing = selected.Count(row => row.Storey is null);
            var text = selected.Count switch
            {
                0 => "Nenhuma vista marcada.",
                1 => "1 vista marcada.",
                _ => $"{selected.Count} vistas marcadas.",
            };
            return missing > 0 ? $"{text} Escolha o pavimento de {missing} delas." : text;
        }
    }

    /// <summary>Preenche o pavimento das vistas sem pavimento, pelo nome (ex.: "3D-IFC-TÉRREO" → Térreo).</summary>
    public int SuggestByName()
    {
        var filled = 0;
        foreach (var row in Rows.Where(row => IsVisible(row) && row.Storey is null))
        {
            if (StoreyNameMatcher.Guess(row.ViewName, Storeys) is { } storey)
            {
                row.Storey = storey;
                filled++;
            }
        }

        return filled;
    }

    public void SelectAll(bool selected)
    {
        foreach (var row in Rows.Where(IsVisible))
            row.IsSelected = selected;
    }

    private bool IsVisible(BatchViewRow row) => !_onlyIfcViews || row.HasIfcInName;

    private void RaiseCommandStates()
    {
        OnPropertyChanged(nameof(CanIsolate));
        OnPropertyChanged(nameof(CanRestore));
        OnPropertyChanged(nameof(SelectionSummary));
    }

    private static bool TryParseTolerance(string text, out double value)
    {
        var parsed = double.TryParse(text, NumberStyles.Float, PtBr, out value)
                     || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        return parsed && value >= 0 && value <= MaxToleranceCm;
    }
}
