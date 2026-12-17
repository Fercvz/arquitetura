using System.ComponentModel;
using System.Windows.Data;
using Bohrer.Revit.Features.Detailing.FinishLayers;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Detailing.CeilingTrims;

/// <summary>Opção da coluna Acabamento.</summary>
internal sealed record FinishOption(TrimFinish Finish, string Display)
{
    public static IReadOnlyList<FinishOption> All { get; } = new[]
    {
        new FinishOption(TrimFinish.None, "Nenhum"),
        new FinishOption(TrimFinish.Tabica, "Tabica"),
        new FinishOption(TrimFinish.Cantoneira, "Cantoneira"),
    };

    public static FinishOption Of(TrimFinish finish) => All.First(option => option.Finish == finish);
}

/// <summary>Um forro na tabela do botão Tabicas e Cantoneiras.</summary>
internal sealed class CeilingRow : ViewModelBase
{
    private bool _isSelected;
    private FinishOption _finish;

    public CeilingRow(
        long ceilingId, string storeyName, double storeyElevation, string roomName, string typeName, double heightCm,
        TrimFinish currentFinish, TrimFinish suggested, string status, bool canSelect, bool hasProblem,
        string optionName = CeilingTrimsViewModel.MainModel)
    {
        OptionName = optionName;
        CeilingId = ceilingId;
        StoreyName = storeyName;
        StoreyElevation = storeyElevation;
        RoomName = roomName;
        TypeName = typeName;
        HeightCm = heightCm;
        HeightText = heightCm.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        CurrentFinish = currentFinish;
        _finish = FinishOption.Of(currentFinish != TrimFinish.None ? currentFinish : suggested);
        Status = status;
        CanSelect = canSelect;
        HasProblem = hasProblem;
    }

    public long CeilingId { get; }

    public string StoreyName { get; }

    public double StoreyElevation { get; }

    public string RoomName { get; }

    public string TypeName { get; }

    /// <summary>Design Option do forro ("Main Model" quando não está em nenhuma).</summary>
    public string OptionName { get; }

    /// <summary>Altura da face de baixo do forro acima do nível dele.</summary>
    public double HeightCm { get; }

    public string HeightText { get; }

    /// <summary>Acabamento das peças do Bohrer que o forro já tem (<see cref="TrimFinish.None"/> se não tem).</summary>
    public TrimFinish CurrentFinish { get; }

    public string Status { get; }

    /// <summary>Falso para forros de outra opção de projeto (ou inclinados): ficam só para consulta.</summary>
    public bool CanSelect { get; }

    /// <summary>Situação em destaque (peça feita à mão, forro mudou, outra opção).</summary>
    public bool HasProblem { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value && CanSelect);
    }

    /// <summary>Escolher o acabamento já marca a linha.</summary>
    public FinishOption Finish
    {
        get => _finish;
        set
        {
            if (value is null || !SetField(ref _finish, value))
                return;
            IsSelected = true;
        }
    }

    public void SetFinish(TrimFinish finish)
    {
        if (CanSelect)
            Finish = FinishOption.Of(finish);
    }
}

/// <summary>
/// Janela do botão Tabicas e Cantoneiras: a tabela dos forros com o acabamento de cada um. As linhas marcadas são as que
/// o Bohrer cria (ou apaga, com Nenhum).
/// </summary>
internal sealed class CeilingTrimsViewModel : ViewModelBase
{
    public const string AllLevels = "(todos)";
    public const string AllOptions = "Todas as opções";
    public const string MainModel = "Main Model";

    private string _levelFilter = AllLevels;
    private string _optionFilter = AllOptions;
    private string _searchText = string.Empty;

    public CeilingTrimsViewModel(
        IReadOnlyList<CeilingRow> rows, string explanation, string? warning, IReadOnlyList<string>? designOptions = null, string? activeOption = null)
    {
        Rows = rows;
        // Como no botão Camadas: escolher uma opção mostra os forros dela e os do Main Model (que valem em todas).
        Options = new[] { AllOptions, MainModel }
            .Concat((designOptions ?? Array.Empty<string>()).Concat(rows.Select(row => row.OptionName)).Where(name => name != MainModel).Distinct())
            .ToList();
        HasOptions = Options.Count > 2;
        ActiveOptionText = activeOption is null
            ? "Cria no Main Model (opção ativa)."
            : $"Cria na opção {activeOption} (a ativa no Revit).";
        Explanation = explanation;
        Warning = warning;
        foreach (var row in rows)
            row.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(CeilingRow.IsSelected) or nameof(CeilingRow.Finish))
                    SelectionChanged();
            };

        Levels = new[] { AllLevels }
            .Concat(rows.OrderBy(row => row.StoreyElevation).Select(row => row.StoreyName).Distinct())
            .ToList();
        Filters = new[]
        {
            ColumnFilter.For<CeilingRow>("Pavimento", row => row.StoreyName, Refresh, row => row.StoreyElevation),
            ColumnFilter.For<CeilingRow>("Ambiente", row => row.RoomName, Refresh),
            ColumnFilter.For<CeilingRow>("Tipo de forro", row => row.TypeName, Refresh),
            ColumnFilter.For<CeilingRow>("Altura (cm)", row => row.HeightText, Refresh, row => row.HeightCm),
            ColumnFilter.For<CeilingRow>("Acabamento", row => row.Finish.Display, Refresh),
            ColumnFilter.For<CeilingRow>("Situação", row => row.Status, Refresh),
        };
        VisibleRows = new ListCollectionView(rows.ToList());
        VisibleRows.Filter = item => item is CeilingRow row && IsVisible(row, null);
    }

    public IReadOnlyList<CeilingRow> Rows { get; }

    public ICollectionView VisibleRows { get; }

    public IReadOnlyList<ColumnFilter> Filters { get; }

    public IReadOnlyList<FinishOption> FinishOptions => FinishOption.All;

    public IReadOnlyList<string> Levels { get; }

    /// <summary>Filtro de Design Option: todas, só o Main Model ou uma opção (com os forros do Main, que valem em todas).</summary>
    public IReadOnlyList<string> Options { get; }

    /// <summary>O modelo tem Design Options: mostra o filtro.</summary>
    public bool HasOptions { get; }

    /// <summary>Onde as peças vão nascer: a opção ativa no Revit.</summary>
    public string ActiveOptionText { get; }

    public string Explanation { get; }

    /// <summary>Aviso no alto da janela (ex.: forros com peça feita à mão). Nulo: sem aviso.</summary>
    public string? Warning { get; }

    public bool HasWarning => Warning is not null;

    public string LevelFilter
    {
        get => _levelFilter;
        set
        {
            if (SetField(ref _levelFilter, value ?? AllLevels))
                Refresh();
        }
    }

    public string OptionFilter
    {
        get => _optionFilter;
        set
        {
            if (SetField(ref _optionFilter, value ?? AllOptions))
                Refresh();
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetField(ref _searchText, value ?? string.Empty))
            {
                Refresh();
                OnPropertyChanged(nameof(HasSearch));
            }
        }
    }

    public bool HasSearch => _searchText.Length > 0;

    /// <summary>Marca todas as linhas visíveis; se já estão todas marcadas, desmarca.</summary>
    public bool? AllSelected
    {
        get => ColumnCheck.StateOf(Visible().Where(row => row.CanSelect).Select(row => row.IsSelected));
        set
        {
            var visible = Visible().Where(row => row.CanSelect).ToList();
            var select = visible.Any(row => !row.IsSelected);
            foreach (var row in visible)
                row.IsSelected = select;
        }
    }

    public IReadOnlyList<CeilingRow> SelectedRows => Rows.Where(row => row.IsSelected).ToList();

    public bool CanRun => Rows.Any(row => row.IsSelected);

    public string Summary
    {
        get
        {
            var selected = Rows.Count(row => row.IsSelected);
            var tabica = Rows.Count(row => row.IsSelected && row.Finish.Finish == TrimFinish.Tabica);
            var cantoneira = Rows.Count(row => row.IsSelected && row.Finish.Finish == TrimFinish.Cantoneira);
            var none = selected - tabica - cantoneira;
            var text = $"{Rows.Count} forros · {selected} marcados";
            if (selected > 0)
                text += $" ({tabica} tabica, {cantoneira} cantoneira, {none} nenhum)";
            return text;
        }
    }

    public void LoadFilter(ColumnFilter filter) => filter.Load(Rows.Where(row => IsVisible(row, filter)));

    /// <summary>Muda o acabamento das linhas marcadas que aparecem na tabela.</summary>
    public void ApplyToSelected(TrimFinish finish)
    {
        foreach (var row in Visible().Where(row => row.IsSelected))
            row.SetFinish(finish);
        Refresh();
    }

    private IEnumerable<CeilingRow> Visible() => VisibleRows.Cast<CeilingRow>();

    private bool IsVisible(CeilingRow row, ColumnFilter? except)
    {
        if (_levelFilter != AllLevels && row.StoreyName != _levelFilter)
            return false;
        if (_optionFilter == MainModel && row.OptionName != MainModel
            || _optionFilter != AllOptions && _optionFilter != MainModel && row.OptionName != _optionFilter && row.OptionName != MainModel)
            return false;
        var search = _searchText.Trim();
        if (search.Length > 0
            && !row.RoomName.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            && !row.TypeName.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            && !row.CeilingId.ToString().Contains(search, StringComparison.Ordinal))
            return false;
        return Filters.All(filter => filter == except || filter.Accepts(row));
    }

    private void Refresh()
    {
        VisibleRows.Refresh();
        SelectionChanged();
    }

    private void SelectionChanged()
    {
        OnPropertyChanged(nameof(AllSelected));
        OnPropertyChanged(nameof(CanRun));
        OnPropertyChanged(nameof(Summary));
    }
}
