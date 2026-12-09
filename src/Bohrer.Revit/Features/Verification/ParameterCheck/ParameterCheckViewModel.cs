using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Verification.ParameterCheck;

/// <summary>Um parâmetro na lista da janela.</summary>
internal sealed class ParameterOption : ViewModelBase
{
    private bool _isSelected;

    public ParameterOption(CheckableParameter parameter, bool isSelected)
    {
        Parameter = parameter;
        _isSelected = isSelected;
    }

    public CheckableParameter Parameter { get; }

    public string Name => Parameter.Name;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }
}

internal sealed class ParameterCheckViewModel : ViewModelBase
{
    private string _searchText = string.Empty;

    /// <param name="missingDefaults">Parâmetros padrão que não existem no modelo.</param>
    public ParameterCheckViewModel(
        IReadOnlyList<CheckableParameter> parameters,
        IReadOnlyCollection<string> preselected,
        IReadOnlyCollection<string> missingDefaults)
    {
        var selected = new HashSet<string>(preselected, StringComparer.OrdinalIgnoreCase);
        Options = new ObservableCollection<ParameterOption>(parameters.Select(parameter => new ParameterOption(parameter, selected.Contains(parameter.Name))));

        MissingDefaults = missingDefaults.Count == 0 ? null : $"Não encontrados no modelo: {string.Join(", ", missingDefaults)}.";

        VisibleOptions = CollectionViewSource.GetDefaultView(Options);
        VisibleOptions.Filter = item => item is ParameterOption option && Matches(option);

        foreach (var option in Options)
            option.PropertyChanged += (_, _) => RaiseSelection();
    }

    public string? MissingDefaults { get; }

    public bool HasMissingDefaults => MissingDefaults is not null;

    public ObservableCollection<ParameterOption> Options { get; }

    public ICollectionView VisibleOptions { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetField(ref _searchText, value))
            {
                VisibleOptions.Refresh();
                OnPropertyChanged(nameof(HasSearch));
            }
        }
    }

    public bool HasSearch => _searchText.Length > 0;

    public IReadOnlyList<CheckableParameter> SelectedParameters =>
        Options.Where(option => option.IsSelected).Select(option => option.Parameter).ToList();

    public bool CanCreate => Options.Any(option => option.IsSelected);

    public string SelectionSummary
    {
        get
        {
            var count = Options.Count(option => option.IsSelected);
            return count switch
            {
                0 => "Nenhum parâmetro marcado.",
                1 => "1 parâmetro marcado: 1 vista.",
                _ => $"{count} parâmetros marcados: {count} vistas.",
            };
        }
    }

    public void SelectAllVisible(bool selected)
    {
        foreach (var option in Options.Where(Matches))
            option.IsSelected = selected;
    }

    private bool Matches(ParameterOption option) =>
        _searchText.Length == 0 || option.Name.Contains(_searchText.Trim(), StringComparison.CurrentCultureIgnoreCase);

    private void RaiseSelection()
    {
        OnPropertyChanged(nameof(CanCreate));
        OnPropertyChanged(nameof(SelectionSummary));
    }
}
