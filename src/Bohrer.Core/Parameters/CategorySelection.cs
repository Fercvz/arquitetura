namespace Bohrer.Core.Parameters;

/// <summary>
/// Em quais colunas (categorias) cada parâmetro é conferido pelo botão Parâmetro.
/// Guarda só as exceções ao padrão: o padrão é marcado onde os elementos da categoria têm o parâmetro
/// e desmarcado onde não têm. Assim um parâmetro novo, ou uma categoria vinculada depois, já entra marcado.
/// </summary>
public sealed class CategorySelection
{
    private Dictionary<string, HashSet<string>> _excluded = NewMap();
    private Dictionary<string, HashSet<string>> _included = NewMap();

    /// <summary>Colunas desmarcadas onde a categoria tem o parâmetro. Usado na gravação em JSON.</summary>
    public Dictionary<string, List<string>> Excluded
    {
        get => Export(_excluded);
        set => _excluded = Import(value);
    }

    /// <summary>
    /// Colunas marcadas onde a categoria não tem o parâmetro: todos os elementos dela contam como sem valor.
    /// Usado na gravação em JSON.
    /// </summary>
    public Dictionary<string, List<string>> Included
    {
        get => Export(_included);
        set => _included = Import(value);
    }

    /// <param name="hasParameter">Os elementos da coluna têm o parâmetro (o padrão é marcado).</param>
    public bool IsChecked(string parameter, string column, bool hasParameter) =>
        hasParameter
            ? !Contains(_excluded, parameter, column)
            : Contains(_included, parameter, column);

    /// <param name="hasParameter">Os elementos da coluna têm o parâmetro (o padrão é marcado).</param>
    public void Set(string parameter, string column, bool isChecked, bool hasParameter)
    {
        if (string.IsNullOrWhiteSpace(parameter) || string.IsNullOrWhiteSpace(column))
            return;

        Remove(_excluded, parameter, column);
        Remove(_included, parameter, column);
        if (isChecked == hasParameter)
            return;

        Add(hasParameter ? _excluded : _included, parameter, column);
    }

    /// <summary>Volta o parâmetro ao padrão.</summary>
    public void Reset(string parameter)
    {
        _excluded.Remove(parameter);
        _included.Remove(parameter);
    }

    private static Dictionary<string, HashSet<string>> NewMap() => new(StringComparer.OrdinalIgnoreCase);

    private static bool Contains(Dictionary<string, HashSet<string>> map, string parameter, string column) =>
        map.TryGetValue(parameter, out var columns) && columns.Contains(column);

    private static void Add(Dictionary<string, HashSet<string>> map, string parameter, string column)
    {
        if (!map.TryGetValue(parameter, out var columns))
            map[parameter] = columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        columns.Add(column);
    }

    private static void Remove(Dictionary<string, HashSet<string>> map, string parameter, string column)
    {
        if (map.TryGetValue(parameter, out var columns) && columns.Remove(column) && columns.Count == 0)
            map.Remove(parameter);
    }

    private static Dictionary<string, List<string>> Export(Dictionary<string, HashSet<string>> map) =>
        map.Where(pair => pair.Value.Count > 0)
            .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(pair => pair.Key, pair => pair.Value.OrderBy(column => column, StringComparer.OrdinalIgnoreCase).ToList());

    private static Dictionary<string, HashSet<string>> Import(Dictionary<string, List<string>>? value)
    {
        var map = NewMap();
        foreach (var (parameter, columns) in value ?? new Dictionary<string, List<string>>())
        {
            if (string.IsNullOrWhiteSpace(parameter))
                continue;

            foreach (var column in columns ?? new List<string>())
            {
                if (!string.IsNullOrWhiteSpace(column))
                    Add(map, parameter, column);
            }
        }

        return map;
    }
}
