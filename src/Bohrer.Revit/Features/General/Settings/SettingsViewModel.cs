using System.ComponentModel;
using System.Windows.Data;
using Bohrer.Core.Parameters;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.General.Settings;

/// <summary>Janela Configurações: uma propriedade por aba.</summary>
internal sealed class SettingsViewModel : ViewModelBase
{
    public SettingsViewModel(
        ParameterMatrixViewModel parameterMatrix, FinishSettingsViewModel finish, SpotSettingsViewModel spot, TrimSettingsViewModel trims, bool isReadOnly)
    {
        ParameterMatrix = parameterMatrix;
        Finish = finish;
        Spot = spot;
        Trims = trims;
        trims.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(TrimSettingsViewModel.Error))
                OnPropertyChanged(nameof(CanSave));
        };
        IsReadOnly = isReadOnly;
        finish.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(FinishSettingsViewModel.HeightError))
                OnPropertyChanged(nameof(CanSave));
        };
        spot.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SpotSettingsViewModel.Error))
                OnPropertyChanged(nameof(CanSave));
        };
    }

    public ParameterMatrixViewModel ParameterMatrix { get; }

    /// <summary>Aba Camadas.</summary>
    public FinishSettingsViewModel Finish { get; }

    /// <summary>Aba Cota de nível.</summary>
    public SpotSettingsViewModel Spot { get; }

    /// <summary>Aba Tabicas e Cantoneiras.</summary>
    public TrimSettingsViewModel Trims { get; }

    public bool IsReadOnly { get; }

    public bool CanSave => !IsReadOnly && Finish.HeightError is null && Spot.Error is null && Trims.Error is null;
}

/// <summary>Coluna da matriz: uma categoria (ou um grupo de categorias).</summary>
internal sealed class MatrixColumn
{
    public MatrixColumn(int index, string key, string header, string description)
    {
        Index = index;
        Key = key;
        Header = header;
        Description = description;
    }

    public int Index { get; }

    /// <summary>Chave gravada no modelo (ex.: "OST_Walls").</summary>
    public string Key { get; }

    public string Header { get; }

    /// <summary>Dica do cabeçalho.</summary>
    public string Description { get; }
}

/// <summary>
/// Cruzamento parâmetro × categoria. Sempre pode ser marcado; <see cref="HasParameter"/> diz se os elementos da
/// categoria têm o parâmetro (se não têm e a célula for marcada, todos contam como sem valor).
/// </summary>
internal sealed class MatrixCell : ViewModelBase
{
    private bool _isChecked;

    public MatrixCell(bool hasParameter, bool isChecked)
    {
        HasParameter = hasParameter;
        _isChecked = isChecked;
    }

    public bool HasParameter { get; }

    public bool IsChecked
    {
        get => _isChecked;
        set => SetField(ref _isChecked, value);
    }
}

/// <summary>Linha da matriz: um parâmetro.</summary>
internal sealed class MatrixRow : ViewModelBase
{
    public MatrixRow(string name, IReadOnlyList<MatrixCell> cells)
    {
        Name = name;
        Cells = cells;
        foreach (var cell in cells)
            cell.PropertyChanged += (_, _) => OnPropertyChanged(nameof(AllChecked));
    }

    public string Name { get; }

    public IReadOnlyList<MatrixCell> Cells { get; }

    /// <summary>
    /// Marcado (true) quando todas as categorias que têm o parâmetro estão marcadas, desmarcado (false) quando
    /// nenhuma célula está marcada, parcial (null) no resto.
    /// </summary>
    public bool? AllChecked
    {
        get
        {
            if (!Cells.Any(cell => cell.IsChecked))
                return false;

            var withParameter = Cells.Where(cell => cell.HasParameter).ToList();
            return withParameter.Count > 0 && withParameter.All(cell => cell.IsChecked) ? true : null;
        }
        set => SetAll(value == true);
    }

    /// <summary>Marcar: as categorias que têm o parâmetro. Desmarcar: todas.</summary>
    public void SetAll(bool isChecked)
    {
        foreach (var cell in Cells)
        {
            if (!isChecked || cell.HasParameter)
                cell.IsChecked = isChecked;
        }
    }
}

/// <summary>Aba Parâmetro: em quais categorias o botão Parâmetro confere cada parâmetro.</summary>
internal sealed class ParameterMatrixViewModel : ViewModelBase
{
    private string _searchText = string.Empty;
    private bool _isDirty;

    public ParameterMatrixViewModel(IReadOnlyList<MatrixColumn> columns, IReadOnlyList<MatrixRow> rows)
    {
        Columns = columns;
        Rows = rows;
        VisibleRows = CollectionViewSource.GetDefaultView(Rows);
        VisibleRows.Filter = item => item is MatrixRow row && Matches(row);

        foreach (var cell in rows.SelectMany(row => row.Cells))
        {
            cell.PropertyChanged += (_, _) =>
            {
                _isDirty = true;
                OnPropertyChanged(nameof(Summary));
            };
        }
    }

    public IReadOnlyList<MatrixColumn> Columns { get; }

    public IReadOnlyList<MatrixRow> Rows { get; }

    public ICollectionView VisibleRows { get; }

    public bool HasRows => Rows.Count > 0;

    public bool IsDirty => _isDirty;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetField(ref _searchText, value))
            {
                VisibleRows.Refresh();
                OnPropertyChanged(nameof(HasSearch));
            }
        }
    }

    public bool HasSearch => _searchText.Length > 0;

    public string Summary
    {
        get
        {
            var parameters = Rows.Count == 1 ? "1 parâmetro" : $"{Rows.Count} parâmetros";
            var marked = Rows.SelectMany(row => row.Cells).Count(cell => cell.IsChecked);
            return $"{parameters} · {marked} {(marked == 1 ? "categoria marcada" : "categorias marcadas")} · gravado no modelo";
        }
    }

    /// <summary>Marca a coluna nas linhas visíveis; se já estiver toda marcada, desmarca.</summary>
    public void ToggleColumn(int index)
    {
        var cells = VisibleRowList().Select(row => row.Cells[index]).ToList();
        var check = cells.Any(cell => !cell.IsChecked);
        foreach (var cell in cells)
            cell.IsChecked = check;
    }

    /// <summary>Nas linhas visíveis (respeita a busca), marca as categorias que têm o parâmetro ou desmarca tudo.</summary>
    public void SetAllVisible(bool isChecked)
    {
        foreach (var row in VisibleRowList())
            row.SetAll(isChecked);
    }

    /// <summary>Grava as marcações na seleção do modelo (só o que foge do padrão fica guardado).</summary>
    public void ApplyTo(CategorySelection selection)
    {
        foreach (var row in Rows)
        {
            foreach (var column in Columns)
            {
                var cell = row.Cells[column.Index];
                selection.Set(row.Name, column.Key, cell.IsChecked, cell.HasParameter);
            }
        }
    }

    private IEnumerable<MatrixRow> VisibleRowList() => Rows.Where(Matches);

    private bool Matches(MatrixRow row) =>
        _searchText.Length == 0 || row.Name.Contains(_searchText.Trim(), StringComparison.CurrentCultureIgnoreCase);
}
