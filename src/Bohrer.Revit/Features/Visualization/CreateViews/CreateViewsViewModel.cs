using System.Collections.ObjectModel;
using Bohrer.Revit.Features.Visualization.IsolateStorey;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.Visualization.CreateViews;

/// <summary>Opção de um conjunto. <see cref="Id"/> nulo: só o modelo principal (nenhuma opção do conjunto).</summary>
internal sealed record OptionChoice(long? Id, string Label, string ShortName);

/// <summary>Um conjunto de Design Options do modelo e as escolhas possíveis.</summary>
internal sealed record OptionSetInfo(long Id, string Name, IReadOnlyList<OptionChoice> Choices, IReadOnlyList<long> OptionIds);

/// <summary>Modelo de vista. <see cref="Id"/> nulo: nenhum.</summary>
internal sealed record TemplateChoice(long? Id, string Name);

/// <summary>Um pavimento na lista de uma vista.</summary>
internal sealed class StoreyChoice : ViewModelBase
{
    private bool _isChecked;

    public StoreyChoice(StoreyOption storey) => Storey = storey;

    public StoreyOption Storey { get; }

    public long Id => Storey.Id;

    public string Name => Storey.Name;

    public string ElevationText => Storey.ElevationText;

    public bool IsChecked
    {
        get => _isChecked;
        set => SetField(ref _isChecked, value);
    }
}

/// <summary>A opção escolhida num conjunto, para uma vista.</summary>
internal sealed class OptionSetChoice : ViewModelBase
{
    private OptionChoice _selected;

    public OptionSetChoice(OptionSetInfo set)
    {
        Set = set;
        _selected = set.Choices[0];
    }

    public OptionSetInfo Set { get; }

    public string Name => Set.Name;

    public IReadOnlyList<OptionChoice> Choices => Set.Choices;

    public OptionChoice Selected
    {
        get => _selected;
        set => SetField(ref _selected, value);
    }
}

/// <summary>Uma vista a criar: nome, pavimentos, opções e modelo de vista.</summary>
internal sealed class ViewDraft : ViewModelBase
{
    private string _name;
    private TemplateChoice _template;
    private string? _error;

    public ViewDraft(string name, IEnumerable<StoreyOption> storeys, IEnumerable<OptionSetInfo> optionSets, TemplateChoice template)
    {
        _name = name;
        _template = template;
        Storeys = storeys.Select(storey => new StoreyChoice(storey)).ToList();
        OptionSets = optionSets.Select(set => new OptionSetChoice(set)).ToList();

        foreach (var storey in Storeys)
            storey.PropertyChanged += (_, _) => OnContentChanged();
        foreach (var set in OptionSets)
            set.PropertyChanged += (_, _) => OnContentChanged();
    }

    /// <summary>Avisa a janela para validar de novo (nome repetido, pavimento marcado...).</summary>
    public event Action? Changed;

    public string Name
    {
        get => _name;
        set
        {
            if (SetField(ref _name, value))
                OnContentChanged();
        }
    }

    public IReadOnlyList<StoreyChoice> Storeys { get; }

    public IReadOnlyList<OptionSetChoice> OptionSets { get; }

    public bool HasOptionSets => OptionSets.Count > 0;

    public TemplateChoice Template
    {
        get => _template;
        set
        {
            if (SetField(ref _template, value))
                OnContentChanged();
        }
    }

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "(sem nome)" : Name.Trim();

    /// <summary>Resumo para a lista da esquerda (ex.: "2º PAV TIPO, 3º PAV TIPO · OPC02").</summary>
    public string Summary
    {
        get
        {
            var storeys = CheckedStoreys.Select(storey => storey.Name).ToList();
            var parts = new List<string>
            {
                storeys.Count switch
                {
                    0 => "nenhum pavimento",
                    <= 2 => string.Join(", ", storeys),
                    _ => $"{storeys.Count} pavimentos",
                },
            };
            parts.AddRange(OptionSets.Where(set => set.Selected.Id is not null).Select(set => set.Selected.ShortName));
            if (Template.Id is not null)
                parts.Add(Template.Name);
            return string.Join(" · ", parts);
        }
    }

    public IReadOnlyList<StoreyChoice> CheckedStoreys => Storeys.Where(storey => storey.IsChecked).ToList();

    /// <summary>O que impede criar esta vista, ou nulo.</summary>
    public string? Error
    {
        get => _error;
        set
        {
            if (SetField(ref _error, value))
                OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => _error is not null;

    private void OnContentChanged()
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(Summary));
        Changed?.Invoke();
    }
}

/// <summary>Janela Criar Vistas: lista de vistas à esquerda, campos da vista selecionada à direita.</summary>
internal sealed class CreateViewsViewModel : ViewModelBase
{
    private readonly IReadOnlyList<StoreyOption> _storeys;
    private readonly IReadOnlyList<OptionSetInfo> _optionSets;
    private readonly TemplateChoice _defaultTemplate;
    private readonly Func<string, bool> _viewExists;
    private ViewDraft? _selectedDraft;
    private string _folder;

    public CreateViewsViewModel(
        IReadOnlyList<StoreyOption> storeys,
        IReadOnlyList<OptionSetInfo> optionSets,
        IReadOnlyList<TemplateChoice> templates,
        TemplateChoice defaultTemplate,
        IReadOnlyList<string> folders,
        string folder,
        bool hasFolderParameter,
        Func<string, bool> viewExists)
    {
        _storeys = storeys;
        _optionSets = optionSets;
        _defaultTemplate = defaultTemplate;
        _viewExists = viewExists;
        _folder = folder;
        Templates = templates;
        Folders = folders;
        HasFolderParameter = hasFolderParameter;
        Add();
    }

    public ObservableCollection<ViewDraft> Drafts { get; } = new();

    public ViewDraft? SelectedDraft
    {
        get => _selectedDraft;
        set
        {
            if (SetField(ref _selectedDraft, value))
                OnPropertyChanged(nameof(HasSelection));
        }
    }

    public bool HasSelection => _selectedDraft is not null;

    public IReadOnlyList<TemplateChoice> Templates { get; }

    public IReadOnlyList<string> Folders { get; }

    public bool HasFolderParameter { get; }

    /// <summary>Valor do parâmetro de pasta (ex.: "00 - AUXILIAR") para todas as vistas criadas.</summary>
    public string Folder
    {
        get => _folder;
        set => SetField(ref _folder, value);
    }

    public bool CanRemove => Drafts.Count > 1;

    public bool CanCreate => Drafts.Count > 0 && Drafts.All(draft => !draft.HasError);

    public string CreateLabel => Drafts.Count == 1 ? "Criar vista" : $"Criar {Drafts.Count} vistas";

    /// <summary>Vista nova, com o nome começando em "3D-IFC-".</summary>
    public ViewDraft Add()
    {
        var draft = new ViewDraft(ViewNames.IfcPrefix, _storeys, _optionSets, _defaultTemplate);
        draft.Changed += Validate;
        Drafts.Add(draft);
        SelectedDraft = draft;
        Validate();
        return draft;
    }

    public void RemoveSelected()
    {
        if (_selectedDraft is not { } draft || Drafts.Count <= 1)
            return;

        var index = Drafts.IndexOf(draft);
        draft.Changed -= Validate;
        Drafts.Remove(draft);
        SelectedDraft = Drafts[Math.Min(index, Drafts.Count - 1)];
        Validate();
    }

    private void Validate()
    {
        var repeated = Drafts
            .GroupBy(draft => draft.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.CurrentCultureIgnoreCase);

        foreach (var draft in Drafts)
            draft.Error = ErrorOf(draft, repeated);

        OnPropertyChanged(nameof(CanCreate));
        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(CreateLabel));
    }

    private string? ErrorOf(ViewDraft draft, HashSet<string> repeated)
    {
        var name = draft.Name.Trim();
        if (name.Length == 0 || string.Equals(name, ViewNames.IfcPrefix, StringComparison.OrdinalIgnoreCase))
            return "Complete o nome da vista.";
        if (ViewNames.HasInvalidCharacters(name))
            return $"O nome não pode ter {ViewNames.InvalidText}";
        if (_viewExists(name))
            return "Já existe uma vista 3D com esse nome.";
        if (repeated.Contains(name))
            return "Nome repetido na lista.";
        if (draft.CheckedStoreys.Count == 0)
            return "Marque pelo menos um pavimento.";
        return null;
    }
}
