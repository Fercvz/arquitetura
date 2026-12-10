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
/// É também o cabeçalho da coluna (título, ícone de filtro e, nas colunas de marcar, a caixa que marca a coluna toda).
/// Serve a qualquer tabela: as linhas chegam como objeto e <c>value</c> diz o texto de cada uma.
/// </summary>
public sealed class ColumnFilter : ViewModelBase
{
    public const string Empty = "(vazio)";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly Func<object, string> _value;
    private readonly Func<object, double>? _order;
    private readonly Action _changed;
    private readonly HashSet<string> _excluded = new(StringComparer.CurrentCulture);

    public ColumnFilter(string title, Func<object, string> value, Action changed, Func<object, double>? order = null)
    {
        Title = title;
        _value = row => value(row) is { Length: > 0 } text ? text : Empty;
        _order = order;
        _changed = changed;
    }

    /// <summary>Filtro de uma tabela de <typeparamref name="TRow"/>.</summary>
    public static ColumnFilter For<TRow>(string title, Func<TRow, string> value, Action changed, Func<TRow, double>? order = null) =>
        new(title, row => value((TRow)row), changed, order is null ? null : row => order((TRow)row));

    public string Title { get; }

    /// <summary>Caixa no cabeçalho que marca ou desmarca a coluna toda (só nas colunas de marcar).</summary>
    public ColumnCheck? Check { get; init; }

    public bool HasCheck => Check is not null;

    public ObservableCollection<FilterValue> Values { get; } = new();

    /// <summary>Algum valor desmarcado: a coluna está filtrando.</summary>
    public bool IsActive => _excluded.Count > 0;

    /// <summary>Marcado, desmarcado ou misto (nulo), para o "Selecionar tudo".</summary>
    public bool? AllChecked
    {
        get => Values.All(value => value.IsChecked) ? true : Values.Any(value => value.IsChecked) ? null : false;
        set
        {
            var check = value == true || AllChecked is null; // misto: marca todos, como no Excel
            foreach (var item in Values)
            {
                item.SetQuietly(check);
                Toggle(item.Text, check);
            }

            Changed();
        }
    }

    public bool Accepts(object row) => !_excluded.Contains(_value(row));

    /// <summary>Monta a lista com os valores das linhas dadas (e os que estão desmarcados, para poder remarcá-los).</summary>
    public void Load(IEnumerable<object> rows)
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

/// <summary>
/// Caixa de marcar no cabeçalho de uma coluna: marcada quando todas as linhas visíveis estão marcadas, desmarcada
/// quando nenhuma, e cheia pela metade (indeterminada) quando há das duas. Clicar marca tudo; se já estava tudo
/// marcado, desmarca.
/// </summary>
public sealed class ColumnCheck : ViewModelBase
{
    private readonly Func<bool?> _get;
    private readonly Action<bool> _set;

    public ColumnCheck(Func<bool?> get, Action<bool> set)
    {
        _get = get;
        _set = set;
    }

    public bool? IsChecked
    {
        get => _get();
        set
        {
            // Clicar no misto (quadradinho cheio) marca todos, como no Excel; o WPF manda "desmarcado".
            _set(value == true || _get() is null);
            Refresh();
        }
    }

    /// <summary>Chamado quando alguma linha ou o filtro muda.</summary>
    public void Refresh() => OnPropertyChanged(nameof(IsChecked));

    /// <summary>Estado de um conjunto de valores: todos, nenhum ou misto (nulo).</summary>
    public static bool? StateOf(IEnumerable<bool> values)
    {
        bool any = false, all = true, empty = true;
        foreach (var value in values)
        {
            empty = false;
            any |= value;
            all &= value;
        }

        return empty ? false : all ? true : any ? null : false;
    }
}
