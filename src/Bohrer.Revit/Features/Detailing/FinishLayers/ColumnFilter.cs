using System.Collections.ObjectModel;
using System.Globalization;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Detailing.FinishLayers;

/// <summary>Um valor na lista de filtro de uma coluna (marcado = aparece na tabela).</summary>
public sealed class FilterValue : ViewModelBase
{
    private readonly Action<FilterValue> _changed;
    private bool _isChecked;

    public FilterValue(string text, bool isChecked, Action<FilterValue> changed)
    {
        Text = text;
        _isChecked = isChecked;
        _changed = changed;
    }

    public string Text { get; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetField(ref _isChecked, value))
                _changed(this);
        }
    }

    /// <summary>Muda sem avisar o filtro (usado pelo "Selecionar tudo").</summary>
    internal void SetQuietly(bool value) => SetField(ref _isChecked, value, nameof(IsChecked));
}

/// <summary>
/// Filtro de uma coluna da tabela, como no Excel: a lista dos valores da coluna, cada um marcado ou não.
/// É também o cabeçalho da coluna (título e ícone de filtro).
/// </summary>
public sealed class ColumnFilter : ViewModelBase
{
    public const string Empty = "(vazio)";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly Func<RoomRow, string> _value;
    private readonly Func<RoomRow, double>? _order;
    private readonly Action _changed;
    private readonly HashSet<string> _excluded = new(StringComparer.CurrentCulture);

    public ColumnFilter(string title, Func<RoomRow, string> value, Action changed, Func<RoomRow, double>? order = null)
    {
        Title = title;
        _value = row => value(row) is { Length: > 0 } text ? text : Empty;
        _order = order;
        _changed = changed;
    }

    public string Title { get; }

    public ObservableCollection<FilterValue> Values { get; } = new();

    /// <summary>Algum valor desmarcado: a coluna está filtrando.</summary>
    public bool IsActive => _excluded.Count > 0;

    /// <summary>Marcado, desmarcado ou misto (nulo), para o "Selecionar tudo".</summary>
    public bool? AllChecked
    {
        get => Values.All(value => value.IsChecked) ? true : Values.Any(value => value.IsChecked) ? null : false;
        set
        {
            var check = value ?? false;
            foreach (var item in Values)
            {
                item.SetQuietly(check);
                Toggle(item.Text, check);
            }

            Changed();
        }
    }

    public bool Accepts(RoomRow row) => !_excluded.Contains(_value(row));

    /// <summary>Monta a lista com os valores das linhas dadas (e os que estão desmarcados, para poder remarcá-los).</summary>
    public void Load(IEnumerable<RoomRow> rows)
    {
        var list = rows.ToList();
        var values = list
            .GroupBy(_value)
            .Select(group => (Text: group.Key, Order: _order is null ? (double?)null : group.Min(_order)))
            .Concat(_excluded.Where(text => list.All(row => _value(row) != text)).Select(text => (Text: text, Order: (double?)null)))
            .OrderBy(item => item.Text == Empty ? 1 : 0)
            .ThenBy(item => item.Order ?? double.MaxValue)
            .ThenBy(item => item.Text, NaturalComparer.Instance)
            .ToList();

        Values.Clear();
        foreach (var (text, _) in values)
            Values.Add(new FilterValue(text, !_excluded.Contains(text), OnValueChanged));
        OnPropertyChanged(nameof(AllChecked));
    }

    public void Clear()
    {
        _excluded.Clear();
        foreach (var item in Values)
            item.SetQuietly(true);
        Changed();
    }

    private void OnValueChanged(FilterValue item)
    {
        Toggle(item.Text, item.IsChecked);
        Changed();
    }

    private void Toggle(string text, bool isChecked)
    {
        if (isChecked)
            _excluded.Remove(text);
        else
            _excluded.Add(text);
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(AllChecked));
        _changed();
    }

    /// <summary>Números em ordem numérica ("90" antes de "100"), o resto em ordem alfabética.</summary>
    private sealed class NaturalComparer : IComparer<string>
    {
        public static readonly NaturalComparer Instance = new();

        public int Compare(string? x, string? y)
        {
            var xNumber = double.TryParse(x, NumberStyles.Float, PtBr, out var a);
            var yNumber = double.TryParse(y, NumberStyles.Float, PtBr, out var b);
            if (xNumber && yNumber)
                return a.CompareTo(b);
            if (xNumber != yNumber)
                return xNumber ? -1 : 1;
            return string.Compare(x, y, StringComparison.CurrentCultureIgnoreCase);
        }
    }
}
