using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Detailing.FinishLayers;

/// <summary>Um tipo do modelo nas listas de reboco, pintura e rodapé. Id nulo = nenhum.</summary>
public sealed class TypeOption
{
    public TypeOption(long? id, string name, string display)
    {
        Id = id;
        Name = name;
        Display = display;
    }

    public static TypeOption None { get; } = new(null, string.Empty, "(nenhum)");

    public long? Id { get; }

    public string Name { get; }

    public string Display { get; }

    public bool IsNone => Id is null;

    public override string ToString() => Display;
}

/// <summary>Um ambiente na tabela de camadas de acabamento.</summary>
public sealed class RoomRow : ViewModelBase
{
    private const double MaxHeightCm = 2000;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private bool _isSelected;
    private TypeOption _plaster = TypeOption.None;
    private TypeOption _paint = TypeOption.None;
    private TypeOption _baseboard = TypeOption.None;
    private string _plasterHeightText = string.Empty;
    private string _paintHeightText = string.Empty;
    private bool _paintToCeiling = true;

    public RoomRow(
        long roomId, string levelName, double levelElevation, string number, string name, string status, bool isManual, int bohrerLayers,
        bool isOtherOption = false, string optionName = FinishLayersViewModel.MainModel, string? storeyName = null, double? storeyElevation = null)
    {
        RoomId = roomId;
        OptionName = optionName;
        LevelName = levelName;
        LevelElevation = levelElevation;
        StoreyName = storeyName ?? levelName;
        StoreyElevation = storeyElevation ?? levelElevation;
        Number = number;
        Name = name;
        Status = status;
        IsManual = isManual;
        BohrerLayers = bohrerLayers;
        IsOtherOption = isOtherOption;
    }

    public long RoomId { get; }

    public string LevelName { get; }

    public double LevelElevation { get; }

    /// <summary>Pavimento do ambiente: o próprio nível ou, num nível auxiliar (ex.: o da escada), o pavimento de baixo.</summary>
    public string StoreyName { get; }

    public double StoreyElevation { get; }

    /// <summary>Num nível auxiliar, o pavimento e o nível; senão, só o pavimento.</summary>
    public string StoreyText => LevelName == StoreyName ? StoreyName : $"{StoreyName} · {LevelName}";

    public string StoreyToolTip => LevelName == StoreyName
        ? $"Nível {LevelName}"
        : $"Ambiente no nível auxiliar {LevelName}, que fica no pavimento {StoreyName}.";

    public string Number { get; }

    public string Name { get; }

    /// <summary>Design Option do ambiente ("Main Model" quando não está em nenhuma).</summary>
    public string OptionName { get; }

    /// <summary>Situação do ambiente (camadas do Bohrer, acabamento manual...).</summary>
    public string Status { get; }

    /// <summary>Já tem acabamento feito à mão: fica de fora.</summary>
    public bool IsManual { get; }

    /// <summary>Está numa Design Option que não é a ativa: fica de fora (o Revit criaria as camadas na opção errada).</summary>
    public bool IsOtherOption { get; }

    public bool CanSelect => !IsManual && !IsOtherOption;

    /// <summary>Quantas camadas do Bohrer o ambiente tem hoje.</summary>
    public int BohrerLayers { get; }

    public bool HasBohrerLayers => BohrerLayers > 0;

    /// <summary>Chave da memória por nome (ex.: "SALA").</summary>
    public string NameKey => NormalizeName(Name);

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value && CanSelect);
    }

    public TypeOption Plaster
    {
        get => _plaster;
        set => SetChoice(ref _plaster, value ?? TypeOption.None);
    }

    public TypeOption Paint
    {
        get => _paint;
        set => SetChoice(ref _paint, value ?? TypeOption.None);
    }

    public TypeOption Baseboard
    {
        get => _baseboard;
        set => SetChoice(ref _baseboard, value ?? TypeOption.None);
    }

    /// <summary>Altura do reboco em cm, a partir do topo do piso. Vazio = acompanha a parede.</summary>
    public string PlasterHeightText
    {
        get => _plasterHeightText;
        set
        {
            if (SetField(ref _plasterHeightText, value ?? string.Empty))
                OnPropertyChanged(nameof(HeightError));
        }
    }

    /// <summary>Altura da pintura em cm. Vale quando não há forro ou quando "até o forro" está desmarcado.</summary>
    public string PaintHeightText
    {
        get => _paintHeightText;
        set
        {
            if (SetField(ref _paintHeightText, value ?? string.Empty))
                OnPropertyChanged(nameof(HeightError));
        }
    }

    public bool PaintToCeiling
    {
        get => _paintToCeiling;
        set => SetField(ref _paintToCeiling, value);
    }

    public double? PlasterHeightCm => TryParseHeight(_plasterHeightText, out var value) ? value : null;

    public double? PaintHeightCm => TryParseHeight(_paintHeightText, out var value) ? value : null;

    public bool HasAnyLayer => !Plaster.IsNone || !Paint.IsNone || !Baseboard.IsNone;

    public string? HeightError =>
        TryParseHeight(_plasterHeightText, out _) && TryParseHeight(_paintHeightText, out _)
            ? null
            : $"Altura entre 1 e {MaxHeightCm:0} cm, ou vazia.";

    public static string NormalizeName(string name) => name.Trim().ToUpperInvariant();

    /// <summary>Copia as escolhas de outra linha (tipos, alturas e "até o forro").</summary>
    public void CopyFrom(RoomRow source)
    {
        Plaster = source.Plaster;
        PlasterHeightText = source.PlasterHeightText;
        Paint = source.Paint;
        PaintToCeiling = source.PaintToCeiling;
        PaintHeightText = source.PaintHeightText;
        Baseboard = source.Baseboard;
    }

    /// <summary>Preenche com a escolha lembrada para o nome do ambiente, sem marcar a linha.</summary>
    public void Restore(RoomFinishChoice choice, Func<string?, TypeOption> wallType, Func<string?, TypeOption> baseboardType)
    {
        _plaster = wallType(choice.Plaster);
        _paint = wallType(choice.Paint);
        _baseboard = baseboardType(choice.Baseboard);
        _paintToCeiling = choice.PaintToCeiling;
        _plasterHeightText = FormatHeight(choice.PlasterHeightCm);
        _paintHeightText = FormatHeight(choice.PaintHeightCm);
    }

    public RoomFinishChoice ToChoice() => new()
    {
        Plaster = Plaster.IsNone ? null : Plaster.Name,
        PlasterHeightCm = PlasterHeightCm,
        Paint = Paint.IsNone ? null : Paint.Name,
        PaintToCeiling = PaintToCeiling,
        PaintHeightCm = PaintHeightCm,
        Baseboard = Baseboard.IsNone ? null : Baseboard.Name,
    };

    /// <summary>Escolher um tipo marca a linha. Avisa a tela com o nome da propriedade (Reboco, Pintura ou Rodapé).</summary>
    private void SetChoice(ref TypeOption field, TypeOption value, [CallerMemberName] string? propertyName = null)
    {
        if (!SetField(ref field, value, propertyName))
            return;

        OnPropertyChanged(nameof(HasAnyLayer));
        if (!value.IsNone)
            IsSelected = true;
    }

    private static string FormatHeight(double? cm) => cm is { } value ? value.ToString("0.##", PtBr) : string.Empty;

    /// <summary>Vazio vale (= acompanha a parede); senão, um número entre 1 e 2000 cm.</summary>
    private static bool TryParseHeight(string text, out double? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
            return true;

        var parsed = double.TryParse(text, NumberStyles.Float, PtBr, out var number)
                     || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
        if (!parsed || number < 1 || number > MaxHeightCm)
            return false;

        value = number;
        return true;
    }
}

public enum FinishAction
{
    None,
    Create,
    Remove,
}

/// <summary>Tabela Ambiente × (reboco, pintura, rodapé) para criar ou remover as camadas de acabamento.</summary>
public sealed class FinishLayersViewModel : ViewModelBase
{
    public const string AllLevels = "Todos os pavimentos";
    public const string AllOptions = "Todas as opções";
    public const string MainModel = "Main Model";

    private string _levelFilter = AllLevels;
    private string _optionFilter = AllOptions;
    private string _searchText = string.Empty;
    private RoomRow? _currentRow;

    public FinishLayersViewModel(
        IReadOnlyList<RoomRow> rows,
        IReadOnlyList<TypeOption> wallTypes,
        IReadOnlyList<TypeOption> baseboardTypes,
        RoomRow? defaultRow = null,
        IReadOnlyList<string>? designOptions = null,
        string? activeOption = null)
    {
        DefaultRow = defaultRow;
        Options = new[] { AllOptions, MainModel }
            .Concat((designOptions ?? Array.Empty<string>()).Concat(rows.Select(row => row.OptionName)).Where(name => name != MainModel).Distinct())
            .ToList();
        HasOptions = Options.Count > 2;
        ActiveOptionText = activeOption is null
            ? "Cria no Main Model (opção ativa)."
            : $"Cria na opção {activeOption} (a ativa no Revit).";
        Rows = new ObservableCollection<RoomRow>(rows);
        WallTypes = new[] { TypeOption.None }.Concat(wallTypes).ToList();
        BaseboardTypes = new[] { TypeOption.None }.Concat(baseboardTypes).ToList();
        Levels = new[] { AllLevels }
            .Concat(rows.GroupBy(row => row.StoreyName).OrderBy(group => group.First().StoreyElevation).Select(group => group.Key))
            .ToList();

        Explanation =
            "Escolha os tipos de reboco, pintura e rodapé de cada ambiente e marque as linhas. As camadas nascem no topo do piso, " +
            "coladas na face das paredes e pilares. Altura vazia = acompanha a parede. O que cada tipo de parede recebe " +
            "(ex.: drywall sem reboco) e o padrão ficam em Configurações › Camadas.";
        ManualCount = rows.Count(row => row.IsManual);
        OtherOptionCount = rows.Count(row => row.IsOtherOption);

        // Filtros das colunas (o título de cada um é o cabeçalho da coluna na janela).
        Filters = new[]
        {
            ColumnFilter.For<RoomRow>("Pavimento", row => row.StoreyName, RefreshFilter, row => row.StoreyElevation),
            ColumnFilter.For<RoomRow>("Nº", row => row.Number, RefreshFilter),
            ColumnFilter.For<RoomRow>("Ambiente", row => row.Name, RefreshFilter),
            ColumnFilter.For<RoomRow>("Reboco", row => row.Plaster.IsNone ? string.Empty : row.Plaster.Display, RefreshFilter),
            ColumnFilter.For<RoomRow>("Alt. reboco (cm)", row => row.PlasterHeightText, RefreshFilter),
            ColumnFilter.For<RoomRow>("Pintura", row => row.Paint.IsNone ? string.Empty : row.Paint.Display, RefreshFilter),
            ColumnFilter.For<RoomRow>("Até o forro", row => row.PaintToCeiling ? "Sim" : "Não", RefreshFilter),
            ColumnFilter.For<RoomRow>("Alt. pintura (cm)", row => row.PaintHeightText, RefreshFilter),
            ColumnFilter.For<RoomRow>("Rodapé", row => row.Baseboard.IsNone ? string.Empty : row.Baseboard.Display, RefreshFilter),
            ColumnFilter.For<RoomRow>("Situação", row => row.Status, RefreshFilter),
        };

        VisibleRows = CollectionViewSource.GetDefaultView(Rows);
        VisibleRows.Filter = item => item is RoomRow row && IsVisible(row);

        foreach (var row in Rows)
            row.PropertyChanged += (_, _) => RaiseCommandStates();
    }

    public ObservableCollection<RoomRow> Rows { get; }

    public ICollectionView VisibleRows { get; }

    public IReadOnlyList<TypeOption> WallTypes { get; }

    public IReadOnlyList<TypeOption> BaseboardTypes { get; }

    public IReadOnlyList<string> Levels { get; }

    /// <summary>Filtro de Design Option: todas, só o Main Model ou uma opção (com os ambientes do Main, que valem em todas).</summary>
    public IReadOnlyList<string> Options { get; }

    /// <summary>O modelo tem Design Options: mostra o filtro.</summary>
    public bool HasOptions { get; }

    /// <summary>Onde as camadas vão nascer: a opção ativa no Revit.</summary>
    public string ActiveOptionText { get; }

    public string Explanation { get; }

    public IReadOnlyList<ColumnFilter> Filters { get; }

    /// <summary>Prepara a lista de um filtro com os valores das linhas que os outros filtros deixam aparecer.</summary>
    public void LoadFilter(ColumnFilter filter) => filter.Load(Rows.Where(row => IsVisible(row, filter)));

    public int ManualCount { get; }

    public int OtherOptionCount { get; }

    /// <summary>Há ambientes que ficam de fora (acabamento manual ou outra Design Option).</summary>
    public bool HasManual => ManualCount > 0 || OtherOptionCount > 0;

    public string ManualWarning
    {
        get
        {
            var parts = new List<string>();
            if (ManualCount > 0)
            {
                parts.Add(ManualCount == 1
                    ? "1 ambiente já tem acabamento feito à mão"
                    : $"{ManualCount} ambientes já têm acabamento feito à mão");
            }

            if (OtherOptionCount > 0)
            {
                parts.Add(OtherOptionCount == 1
                    ? "1 ambiente está fora da Design Option ativa (ative a opção dele para criar)"
                    : $"{OtherOptionCount} ambientes estão fora da Design Option ativa (ative a opção deles para criar)");
            }

            return $"{string.Join("; ", parts)}. Ficam de fora: veja a coluna Situação.";
        }
    }

    public bool HasWallTypes => WallTypes.Count > 1;

    public FinishAction Action { get; set; }

    public string LevelFilter
    {
        get => _levelFilter;
        set
        {
            if (SetField(ref _levelFilter, value ?? AllLevels))
                RefreshFilter();
        }
    }

    public string OptionFilter
    {
        get => _optionFilter;
        set
        {
            if (SetField(ref _optionFilter, value ?? AllOptions))
                RefreshFilter();
        }
    }

    /// <summary>
    /// Caixa do cabeçalho da coluna de marcar: marcada se todas as linhas visíveis (que podem ser marcadas) estão
    /// marcadas, vazia se nenhuma, cheia pela metade se há das duas. Marcar ou desmarcar vale só para as visíveis.
    /// </summary>
    public bool? AllSelected
    {
        get => ColumnCheck.StateOf(Rows.Where(row => row.CanSelect && IsVisible(row)).Select(row => row.IsSelected));
        set => SelectAll(value == true || AllSelected is null); // misto: marca todos
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetField(ref _searchText, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(HasSearch));
                RefreshFilter();
            }
        }
    }

    public bool HasSearch => !string.IsNullOrEmpty(_searchText);

    /// <summary>Linha selecionada na tabela (origem do "Copiar para as marcadas").</summary>
    public RoomRow? CurrentRow
    {
        get => _currentRow;
        set
        {
            if (SetField(ref _currentRow, value))
            {
                OnPropertyChanged(nameof(CanCopy));
                OnPropertyChanged(nameof(CopyHint));
            }
        }
    }

    /// <summary>Linhas marcadas e visíveis no filtro atual.</summary>
    public IReadOnlyList<RoomRow> SelectedRows => Rows.Where(row => row.IsSelected && IsVisible(row)).ToList();

    public bool CanCreate
    {
        get
        {
            var selected = SelectedRows;
            return selected.Count > 0 && selected.All(row => row.HasAnyLayer && row.HeightError is null);
        }
    }

    public bool CanRemove => SelectedRows.Any(row => row.HasBohrerLayers);

    /// <summary>Uma linha sem nenhuma camada escolhida não é copiada (apagaria as escolhas das marcadas).</summary>
    public bool CanCopy => _currentRow is { HasAnyLayer: true } && SelectedRows.Any(row => row != _currentRow);

    /// <summary>Dica do botão de copiar: de qual linha e para quantas.</summary>
    public string CopyHint
    {
        get
        {
            if (_currentRow is not { } source)
                return "Clique em uma linha para escolher de onde copiar e marque as linhas que vão receber.";
            if (!source.HasAnyLayer)
                return $"A linha selecionada ({Describe(source)}) não tem camada escolhida.";

            var targets = SelectedRows.Count(row => row != source);
            return targets == 0
                ? $"Marque as linhas que vão receber as escolhas de {Describe(source)}."
                : $"Copia os tipos, as alturas e o \"até o forro\" de {Describe(source)} para {(targets == 1 ? "1 linha marcada" : $"{targets} linhas marcadas")}.";
        }
    }

    /// <summary>Padrão das Configurações (aba Camadas). Nulo: não configurado.</summary>
    public RoomRow? DefaultRow { get; }

    public bool CanApplyDefault => DefaultRow is { HasAnyLayer: true } && SelectedRows.Count > 0;

    public string ApplyDefaultHint
    {
        get
        {
            if (DefaultRow is not { HasAnyLayer: true } source)
                return "Nenhum padrão configurado: escolha o padrão em Configurações › Camadas.";

            var parts = new List<string>();
            if (!source.Plaster.IsNone)
                parts.Add($"reboco {source.Plaster.Name}" + (source.PlasterHeightCm is { } h ? $" até {h:0.##} cm" : string.Empty));
            if (!source.Paint.IsNone)
                parts.Add($"pintura {source.Paint.Name}" + (source.PaintToCeiling ? " até o forro" : string.Empty) +
                          (source.PaintHeightCm is { } p ? $" ({p:0.##} cm sem forro)" : string.Empty));
            if (!source.Baseboard.IsNone)
                parts.Add($"rodapé {source.Baseboard.Name}");

            var targets = SelectedRows.Count;
            var to = targets switch
            {
                0 => "Marque as linhas que vão receber o padrão",
                1 => "Substitui as escolhas de 1 linha marcada",
                _ => $"Substitui as escolhas de {targets} linhas marcadas",
            };
            return $"{to} pelo padrão: {string.Join("; ", parts)}.";
        }
    }

    /// <summary>Copia o padrão para as linhas marcadas, substituindo tudo. Retorna quantas mudaram.</summary>
    public int ApplyDefaultToSelected()
    {
        if (DefaultRow is not { HasAnyLayer: true } source)
            return 0;

        var targets = SelectedRows;
        foreach (var row in targets)
            row.CopyFrom(source);
        return targets.Count;
    }

    private static string Describe(RoomRow row) => string.IsNullOrWhiteSpace(row.Number) ? row.Name : $"{row.Number} {row.Name}";

    public string SelectionSummary
    {
        get
        {
            var selected = SelectedRows;
            var text = selected.Count switch
            {
                0 => "Nenhum ambiente marcado.",
                1 => "1 ambiente marcado.",
                _ => $"{selected.Count} ambientes marcados.",
            };

            var empty = selected.Count(row => !row.HasAnyLayer);
            if (empty > 0)
                text += $" Escolha ao menos uma camada em {empty} deles.";

            var invalid = selected.Count(row => row.HeightError is not null);
            if (invalid > 0)
                text += $" Corrija a altura em {invalid} deles (entre 1 e 2000 cm, ou vazia).";

            var replacing = selected.Count(row => row.HasBohrerLayers);
            if (replacing > 0)
                text += $" As camadas do Bohrer de {replacing} deles serão substituídas.";

            return text;
        }
    }

    public void SelectAll(bool selected)
    {
        foreach (var row in Rows.Where(IsVisible))
            row.IsSelected = selected;
    }

    /// <summary>Copia as escolhas da linha selecionada para as outras linhas marcadas. Retorna quantas mudaram.</summary>
    public int CopyCurrentToSelected()
    {
        if (_currentRow is not { HasAnyLayer: true } source)
            return 0;

        var targets = SelectedRows.Where(row => row != source).ToList();
        foreach (var row in targets)
            row.CopyFrom(source);
        return targets.Count;
    }

    private bool IsVisible(RoomRow row) => IsVisible(row, null);

    /// <summary>A linha passa pelo nível, pela busca e pelos filtros das colunas (menos o filtro <paramref name="except"/>).</summary>
    private bool IsVisible(RoomRow row, ColumnFilter? except)
    {
        if (_levelFilter != AllLevels && row.StoreyName != _levelFilter)
            return false;

        if (_optionFilter == MainModel && row.OptionName != MainModel ||
            _optionFilter != AllOptions && _optionFilter != MainModel && row.OptionName != _optionFilter && row.OptionName != MainModel)
            return false;

        if (Filters.Any(filter => filter != except && !filter.Accepts(row)))
            return false;

        if (string.IsNullOrWhiteSpace(_searchText))
            return true;

        var search = _searchText.Trim();
        return row.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
               || row.Number.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }

    private void RefreshFilter()
    {
        VisibleRows.Refresh();
        RaiseCommandStates();
    }

    private void RaiseCommandStates()
    {
        OnPropertyChanged(nameof(CanCreate));
        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(CanCopy));
        OnPropertyChanged(nameof(CopyHint));
        OnPropertyChanged(nameof(CanApplyDefault));
        OnPropertyChanged(nameof(ApplyDefaultHint));
        OnPropertyChanged(nameof(SelectionSummary));
        OnPropertyChanged(nameof(AllSelected));
    }
}
