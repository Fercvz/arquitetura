using System.Globalization;
using Bohrer.Core.Storeys;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

/// <summary>Um pavimento na lista da janela.</summary>
public sealed class StoreyOption
{
    public StoreyOption(LevelInfo level, string elevationText, LevelInfo? upper)
    {
        Level = level;
        ElevationText = elevationText;
        Upper = upper;
    }

    public LevelInfo Level { get; }

    public LevelInfo? Upper { get; }

    public long Id => Level.Id;

    public string Name => Level.Name;

    public string ElevationText { get; }
}

public sealed class IsolateStoreyViewModel : ViewModelBase
{
    private const double MaxToleranceCm = 100;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private StoreyOption? _selectedStorey;
    private string _toleranceText;

    public IsolateStoreyViewModel(string viewName, IReadOnlyList<StoreyOption> storeys, bool usingAllLevels, double topToleranceCm, long? preselectedStoreyId)
    {
        ViewName = viewName;
        Storeys = storeys;
        UsingAllLevels = usingAllLevels;
        _toleranceText = topToleranceCm.ToString("0.##", PtBr);
        _selectedStorey = storeys.FirstOrDefault(storey => storey.Id == preselectedStoreyId) ?? StoreyNameMatcher.Guess(viewName, storeys);
    }

    public string ViewName { get; }

    public IReadOnlyList<StoreyOption> Storeys { get; }

    /// <summary>Nenhum nível marcado como "Pavimento da edificação": todos estão sendo usados.</summary>
    public bool UsingAllLevels { get; }

    public StoreyOption? SelectedStorey
    {
        get => _selectedStorey;
        set
        {
            if (SetField(ref _selectedStorey, value))
            {
                OnPropertyChanged(nameof(CanApply));
                OnPropertyChanged(nameof(RangeDescription));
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
                OnPropertyChanged(nameof(CanApply));
                OnPropertyChanged(nameof(ToleranceError));
                OnPropertyChanged(nameof(HasToleranceError));
            }
        }
    }

    public double TopToleranceCm => TryParseTolerance(_toleranceText, out var value) ? value : 0;

    public string? ToleranceError =>
        TryParseTolerance(_toleranceText, out _) ? null : $"Informe um valor entre 0 e {MaxToleranceCm:0} cm.";

    public bool HasToleranceError => ToleranceError is not null;

    public bool CanApply => SelectedStorey is not null && TryParseTolerance(_toleranceText, out _);

    public string RangeDescription => SelectedStorey switch
    {
        null => "Selecione um pavimento na lista.",
        { Upper: null } storey => $"Ficam visíveis os elementos de \"{storey.Name}\" e tudo o que está acima dele.",
        var storey => $"Ficam visíveis os elementos de \"{storey.Name}\" e tudo o que está entre ele e \"{storey.Upper!.Name}\".",
    };

    private static bool TryParseTolerance(string text, out double value)
    {
        var parsed = double.TryParse(text, NumberStyles.Float, PtBr, out value)
                     || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        return parsed && value >= 0 && value <= MaxToleranceCm;
    }
}

/// <summary>Pré-seleciona o pavimento pelo nome da vista (ex.: "3D-IFC - Térreo" ou "3D-IFC-PAV02").</summary>
internal static class StoreyNameMatcher
{
    public static StoreyOption? Guess(string viewName, IReadOnlyList<StoreyOption> storeys)
    {
        var index = ViewNameMatcher.FindStorey(viewName, storeys.Select(storey => storey.Name).ToList());
        return index < 0 ? null : storeys[index];
    }
}
