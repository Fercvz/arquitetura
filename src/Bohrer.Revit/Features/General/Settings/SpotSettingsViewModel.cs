using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using Bohrer.Core.Documentation;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.General.Settings;

/// <summary>Um tipo de piso do modelo na aba Cota de nível: como as palavras o reconhecem.</summary>
internal sealed class FloorTypeRow : ViewModelBase
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public FloorTypeRow(string name, double thicknessCm, int count)
    {
        Name = name;
        ThicknessCm = thicknessCm;
        ThicknessText = thicknessCm.ToString("0.##", PtBr);
        Count = count;
    }

    public string Name { get; }

    public double ThicknessCm { get; }

    public string ThicknessText { get; }

    /// <summary>Quantos pisos do modelo usam o tipo.</summary>
    public int Count { get; }

    public string Role { get; private set; } = "—";

    public bool IsRecognized { get; private set; }

    public void Classify(FloorStackRules rules)
    {
        Role = rules.IsScreed(Name) ? "Contrapiso (NO na base)" : rules.IsFinish(Name) ? "Revestimento (NA no topo)" : "—";
        IsRecognized = Role != "—";
        OnPropertyChanged(string.Empty);
    }
}

/// <summary>
/// Aba Cota de nível: as palavras que reconhecem o contrapiso e o revestimento pelo nome do tipo de piso, a folga
/// entre eles e a lista dos tipos do modelo com o resultado, que muda enquanto se digita.
/// </summary>
internal sealed class SpotSettingsViewModel : ViewModelBase
{
    private const double MaxGapLimitCm = 50;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private string _screedText;
    private string _finishText;
    private string _maxGapText;
    private string _searchText = string.Empty;
    private bool _onlyUsed = true;

    public SpotSettingsViewModel(SpotElevationSettings settings, IReadOnlyList<FloorTypeRow> floors)
    {
        _screedText = string.Join(", ", settings.ScreedKeywords);
        _finishText = string.Join(", ", settings.FinishKeywords);
        _maxGapText = settings.MaxGapCm.ToString("0.##", PtBr);
        Floors = floors;
        VisibleFloors = new ListCollectionView(floors.ToList());
        VisibleFloors.Filter = item => item is FloorTypeRow row && Matches(row);
        Classify();
    }

    public IReadOnlyList<FloorTypeRow> Floors { get; }

    public ICollectionView VisibleFloors { get; }

    public string ScreedText
    {
        get => _screedText;
        set
        {
            if (SetField(ref _screedText, value ?? string.Empty))
                Changed();
        }
    }

    public string FinishText
    {
        get => _finishText;
        set
        {
            if (SetField(ref _finishText, value ?? string.Empty))
                Changed();
        }
    }

    public string MaxGapText
    {
        get => _maxGapText;
        set
        {
            if (SetField(ref _maxGapText, value ?? string.Empty))
                OnPropertyChanged(nameof(Error));
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetField(ref _searchText, value ?? string.Empty))
            {
                VisibleFloors.Refresh();
                OnPropertyChanged(nameof(HasSearch));
            }
        }
    }

    public bool HasSearch => _searchText.Length > 0;

    /// <summary>Mostra só os tipos com pisos no modelo.</summary>
    public bool OnlyUsed
    {
        get => _onlyUsed;
        set
        {
            if (SetField(ref _onlyUsed, value))
                VisibleFloors.Refresh();
        }
    }

    public string? Error
    {
        get
        {
            if (Words(_screedText).Count == 0)
                return "Escreva ao menos uma palavra do contrapiso.";
            if (Words(_finishText).Count == 0)
                return "Escreva ao menos uma palavra do revestimento.";
            if (ParseGap() is null)
                return $"Folga entre 0 e {MaxGapLimitCm:0} cm.";
            return null;
        }
    }

    public string Summary
    {
        get
        {
            var types = Floors.Count == 1 ? "1 tipo de piso" : $"{Floors.Count} tipos de piso";
            var screeds = Floors.Count(row => row.Role.StartsWith("Contrapiso", StringComparison.Ordinal));
            var finishes = Floors.Count(row => row.Role.StartsWith("Revestimento", StringComparison.Ordinal));
            return $"{types} · {screeds} reconhecidos como contrapiso · {finishes} como revestimento · gravado no modelo";
        }
    }

    /// <summary>As configurações a gravar; os prefixos (sem tela) vêm de <paramref name="basis"/>.</summary>
    public SpotElevationSettings ToSettings(SpotElevationSettings basis) => new()
    {
        ScreedKeywords = Words(_screedText),
        FinishKeywords = Words(_finishText),
        MaxGapCm = ParseGap() ?? basis.MaxGapCm,
        UpperPrefix = basis.UpperPrefix,
        LowerPrefix = basis.LowerPrefix,
    };

    /// <summary>Palavras separadas por vírgula ou ponto e vírgula, sem repetir.</summary>
    public static List<string> Words(string text) =>
        text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private double? ParseGap()
    {
        var parsed = double.TryParse(_maxGapText, NumberStyles.Float, PtBr, out var value)
                     || double.TryParse(_maxGapText, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        return parsed && value >= 0 && value <= MaxGapLimitCm ? value : null;
    }

    private void Changed()
    {
        Classify();
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(Summary));
    }

    private void Classify()
    {
        var rules = new FloorStackRules(Words(_screedText), Words(_finishText), 0);
        foreach (var row in Floors)
            row.Classify(rules);
    }

    private bool Matches(FloorTypeRow row) =>
        (!_onlyUsed || row.Count > 0) &&
        (_searchText.Length == 0 || row.Name.Contains(_searchText.Trim(), StringComparison.CurrentCultureIgnoreCase));
}
