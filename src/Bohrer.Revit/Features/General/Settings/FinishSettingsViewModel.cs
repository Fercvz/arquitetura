using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using Bohrer.Revit.Features.Detailing.FinishLayers;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Infrastructure.Storage;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.General.Settings;

/// <summary>Um tipo de parede base na aba Camadas: o que a face dele recebe.</summary>
internal sealed class WallRuleRow : ViewModelBase
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly WallFinishRule _default;
    private bool _plaster;
    private bool _paint;
    private bool _baseboard;

    public WallRuleRow(string name, double widthCm, int count, WallFinishRule defaultRule, WallFinishRule rule)
    {
        Name = name;
        WidthCm = widthCm;
        WidthText = widthCm.ToString("0.#", PtBr);
        Count = count;
        _default = defaultRule;
        _plaster = rule.Plaster;
        _paint = rule.Paint;
        _baseboard = rule.Baseboard;
    }

    public string Name { get; }

    public double WidthCm { get; }

    public string WidthText { get; }

    /// <summary>Quantas paredes do modelo usam o tipo.</summary>
    public int Count { get; }

    public bool Plaster
    {
        get => _plaster;
        set => SetRule(ref _plaster, value);
    }

    public bool Paint
    {
        get => _paint;
        set => SetRule(ref _paint, value);
    }

    public bool Baseboard
    {
        get => _baseboard;
        set => SetRule(ref _baseboard, value);
    }

    /// <summary>Igual à regra padrão (tudo, menos reboco no drywall): não precisa ser gravado.</summary>
    public bool IsDefault => ToRule().SameAs(_default);

    public WallFinishRule ToRule() => new() { Plaster = _plaster, Paint = _paint, Baseboard = _baseboard };

    private void SetRule(ref bool field, bool value)
    {
        if (field == value)
            return;

        field = value;
        OnPropertyChanged(string.Empty);
    }
}

/// <summary>
/// Aba Camadas: o padrão do botão "Aplicar padrão" (reboco, pintura, rodapé, alturas) e o que cada tipo de parede
/// base recebe.
/// </summary>
internal sealed class FinishSettingsViewModel : ViewModelBase
{
    private string _searchText = string.Empty;
    private bool _onlyUsed = true;
    private bool _plasterWhole;
    private bool _paintWhole;

    public FinishSettingsViewModel(
        IReadOnlyList<TypeOption> wallTypes, IReadOnlyList<TypeOption> baseboardTypes, RoomRow defaultRow, IReadOnlyList<WallRuleRow> walls)
    {
        WallTypes = new[] { TypeOption.None }.Concat(wallTypes).ToList();
        BaseboardTypes = new[] { TypeOption.None }.Concat(baseboardTypes).ToList();
        Default = defaultRow;
        _plasterWhole = defaultRow.PlasterHeightCm is null;
        _paintWhole = defaultRow.PaintHeightCm is null;
        Walls = walls;

        // Filtros das colunas, como na janela de Camadas; nas colunas de marcar, a caixa do título marca a coluna.
        Filters = new[]
        {
            ColumnFilter.For<WallRuleRow>("Tipo de parede", row => row.Name, RefreshFilter),
            ColumnFilter.For<WallRuleRow>("Espessura (cm)", row => row.WidthText, RefreshFilter),
            ColumnFilter.For<WallRuleRow>("Paredes", row => row.Count.ToString(CultureInfo.InvariantCulture), RefreshFilter),
            CheckFilter("Reboco", row => row.Plaster, (row, value) => row.Plaster = value),
            CheckFilter("Pintura", row => row.Paint, (row, value) => row.Paint = value),
            CheckFilter("Rodapé", row => row.Baseboard, (row, value) => row.Baseboard = value),
        };

        VisibleWalls = new ListCollectionView(walls.ToList());
        VisibleWalls.Filter = item => item is WallRuleRow row && Matches(row, null);

        Default.PropertyChanged += (_, _) => OnPropertyChanged(nameof(HeightError));
        foreach (var row in walls)
        {
            row.PropertyChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(Summary));
                RefreshChecks();
            };
        }
    }

    public IReadOnlyList<ColumnFilter> Filters { get; }

    /// <summary>Prepara a lista de um filtro com os valores das linhas que os outros filtros deixam aparecer.</summary>
    public void LoadFilter(ColumnFilter filter) => filter.Load(Walls.Where(row => Matches(row, filter)));

    /// <summary>Reboco: sobe a parede inteira (sem altura).</summary>
    public bool PlasterWhole
    {
        get => _plasterWhole;
        set
        {
            if (!SetField(ref _plasterWhole, value))
                return;
            if (value)
                Default.PlasterHeightText = string.Empty;
            OnPropertyChanged(nameof(PlasterHeightEnabled));
            OnPropertyChanged(nameof(HeightError));
        }
    }

    public bool PlasterHeightEnabled => !_plasterWhole;

    /// <summary>Pintura: sobe a parede inteira quando não para no forro.</summary>
    public bool PaintWhole
    {
        get => _paintWhole;
        set
        {
            if (!SetField(ref _paintWhole, value))
                return;
            if (value)
                Default.PaintHeightText = string.Empty;
            OnPropertyChanged(nameof(PaintHeightEnabled));
            OnPropertyChanged(nameof(HeightError));
        }
    }

    public bool PaintHeightEnabled => !_paintWhole;

    public IReadOnlyList<TypeOption> WallTypes { get; }

    public IReadOnlyList<TypeOption> BaseboardTypes { get; }

    /// <summary>O padrão, editado como uma linha da tabela de ambientes.</summary>
    public RoomRow Default { get; }

    public string? HeightError =>
        Default.HeightError
        ?? (!_plasterWhole && !Default.Plaster.IsNone && Default.PlasterHeightCm is null
            ? "Informe a altura do reboco ou marque Parede inteira."
            : null)
        ?? (!_paintWhole && !Default.Paint.IsNone && Default.PaintHeightCm is null
            ? "Informe a altura da pintura ou marque Parede inteira."
            : null);

    public IReadOnlyList<WallRuleRow> Walls { get; }

    public ICollectionView VisibleWalls { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetField(ref _searchText, value ?? string.Empty))
            {
                RefreshFilter();
                OnPropertyChanged(nameof(HasSearch));
            }
        }
    }

    public bool HasSearch => _searchText.Length > 0;

    /// <summary>Mostra só os tipos com paredes no modelo.</summary>
    public bool OnlyUsed
    {
        get => _onlyUsed;
        set
        {
            if (SetField(ref _onlyUsed, value))
                RefreshFilter();
        }
    }

    public string Summary
    {
        get
        {
            var changed = Walls.Count(row => !row.IsDefault);
            var types = Walls.Count == 1 ? "1 tipo de parede" : $"{Walls.Count} tipos de parede";
            return $"{types} · {changed} fora da regra padrão · gravado no modelo";
        }
    }

    /// <summary>O padrão a gravar; nulo quando nenhuma camada foi escolhida.</summary>
    public RoomFinishChoice? DefaultChoice => Default.HasAnyLayer ? Default.ToChoice() : null;

    /// <summary>
    /// Regras a gravar: os tipos listados que fogem da regra padrão, mais as regras já gravadas de tipos que não
    /// estão no modelo (para não perder o que foi configurado num tipo apagado ou renomeado).
    /// </summary>
    public Dictionary<string, WallFinishRule> Rules(IReadOnlyDictionary<string, WallFinishRule> stored)
    {
        var listed = Walls.Select(row => row.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var rules = stored.Where(pair => !listed.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (var row in Walls.Where(row => !row.IsDefault))
            rules[row.Name] = row.ToRule();
        return rules;
    }

    /// <summary>Filtro de uma coluna de marcar, com a caixa do título que marca ou desmarca as linhas visíveis.</summary>
    private ColumnFilter CheckFilter(string title, Func<WallRuleRow, bool> get, Action<WallRuleRow, bool> set) =>
        new(title, row => YesNo(get((WallRuleRow)row)), RefreshFilter)
        {
            Check = new ColumnCheck(
                () => ColumnCheck.StateOf(Walls.Where(row => Matches(row, null)).Select(get)),
                value =>
                {
                    foreach (var row in Walls.Where(row => Matches(row, null)).ToList())
                        set(row, value);
                }),
        };

    private static string YesNo(bool value) => value ? "Sim" : "Não";

    private void RefreshFilter()
    {
        VisibleWalls?.Refresh();
        RefreshChecks();
    }

    private void RefreshChecks()
    {
        foreach (var filter in Filters ?? Array.Empty<ColumnFilter>())
            filter.Check?.Refresh();
    }

    /// <summary>A linha passa pela busca, pelo "só usados" e pelos filtros das colunas (menos o <paramref name="except"/>).</summary>
    private bool Matches(WallRuleRow row, ColumnFilter? except) =>
        (!_onlyUsed || row.Count > 0) &&
        (_searchText.Length == 0 || row.Name.Contains(_searchText.Trim(), StringComparison.CurrentCultureIgnoreCase)) &&
        (Filters ?? Array.Empty<ColumnFilter>()).All(filter => filter == except || filter.Accepts(row));
}
