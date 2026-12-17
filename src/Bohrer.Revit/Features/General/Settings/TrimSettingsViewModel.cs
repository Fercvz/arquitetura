using System.Globalization;
using Bohrer.Revit.Features.Detailing.CeilingTrims;
using Bohrer.Revit.Shared.UI;

namespace Bohrer.Revit.Features.General.Settings;

/// <summary>Uma família de perfil do modelo e os tipos dela (subperfis).</summary>
internal sealed record ProfileOption(string Family, IReadOnlyList<string> Types);

/// <summary>Uma peça na aba Tabicas e Cantoneiras: nome, perfil, subperfil, material, subcategoria e posição do perfil.</summary>
internal sealed class TrimStyleEditor : ViewModelBase
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly IReadOnlyList<ProfileOption> _profiles;
    private string _name;
    private string? _profileFamily;
    private string? _profileType;
    private string _material;
    private string _subcategory;
    private string _horizontalText;
    private string _verticalText;
    private string _angleText;
    private bool _flipped;

    public TrimStyleEditor(
        string title, TrimStyleSettings style, IReadOnlyList<ProfileOption> profiles, IReadOnlyList<string> materials, IReadOnlyList<string> subcategories)
    {
        Title = title;
        Materials = materials;
        Subcategories = subcategories;
        _profiles = profiles;
        _name = style.Name;
        _profileFamily = profiles.FirstOrDefault(p => string.Equals(p.Family, style.ProfileFamily, StringComparison.CurrentCultureIgnoreCase))?.Family
                         ?? (style.ProfileFamily.Length > 0 ? style.ProfileFamily : null);
        _profileType = ProfileTypes.FirstOrDefault(t => string.Equals(t, style.ProfileType, StringComparison.CurrentCultureIgnoreCase))
                       ?? ProfileTypes.FirstOrDefault();
        _material = style.Material;
        _subcategory = style.Subcategory;
        _horizontalText = style.HorizontalOffsetCm.ToString("0.##", PtBr);
        _verticalText = style.VerticalOffsetCm.ToString("0.##", PtBr);
        _angleText = style.AngleDegrees.ToString("0.##", PtBr);
        _flipped = style.Flipped;
    }

    public string Title { get; }

    public IReadOnlyList<string> Materials { get; }

    public IReadOnlyList<string> Subcategories { get; }

    public IReadOnlyList<string> ProfileFamilies => _profiles.Select(p => p.Family).ToList();

    public IReadOnlyList<string> ProfileTypes =>
        _profiles.FirstOrDefault(p => p.Family == _profileFamily)?.Types ?? Array.Empty<string>();

    public string Name
    {
        get => _name;
        set
        {
            if (SetField(ref _name, value ?? string.Empty))
                OnPropertyChanged(nameof(Error));
        }
    }

    public string? ProfileFamily
    {
        get => _profileFamily;
        set
        {
            if (!SetField(ref _profileFamily, value))
                return;
            OnPropertyChanged(nameof(ProfileTypes));
            ProfileType = ProfileTypes.FirstOrDefault();
            OnPropertyChanged(nameof(Error));
        }
    }

    public string? ProfileType
    {
        get => _profileType;
        set => SetField(ref _profileType, value);
    }

    public string Material
    {
        get => _material;
        set => SetField(ref _material, value ?? string.Empty);
    }

    public string Subcategory
    {
        get => _subcategory;
        set => SetField(ref _subcategory, value ?? string.Empty);
    }

    public string HorizontalText
    {
        get => _horizontalText;
        set
        {
            if (SetField(ref _horizontalText, value ?? string.Empty))
                OnPropertyChanged(nameof(Error));
        }
    }

    public string VerticalText
    {
        get => _verticalText;
        set
        {
            if (SetField(ref _verticalText, value ?? string.Empty))
                OnPropertyChanged(nameof(Error));
        }
    }

    public string AngleText
    {
        get => _angleText;
        set
        {
            if (SetField(ref _angleText, value ?? string.Empty))
                OnPropertyChanged(nameof(Error));
        }
    }

    public bool Flipped
    {
        get => _flipped;
        set => SetField(ref _flipped, value);
    }

    public string? Error
    {
        get
        {
            var label = Title.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(_name))
                return $"Dê um nome à {label}.";
            if (_name.IndexOfAny(new[] { '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~' }) >= 0)
                return $"O nome da {label} tem um caractere que o Revit não aceita (\\ : {{ }} [ ] | ; < > ? ` ~).";
            if (string.IsNullOrWhiteSpace(_profileFamily))
                return $"Escolha o perfil da {label}.";
            if (Parse(_horizontalText) is null || Parse(_verticalText) is null)
                return $"Deslocamentos da {label} em cm (ex.: 2,2 ou -5).";
            if (Parse(_angleText) is null)
                return $"Ângulo da {label} em graus.";
            return null;
        }
    }

    public TrimStyleSettings ToSettings() => new()
    {
        Name = _name.Trim(),
        ProfileFamily = _profileFamily ?? string.Empty,
        ProfileType = _profileType ?? string.Empty,
        Material = _material,
        Subcategory = _subcategory.Trim(),
        HorizontalOffsetCm = Parse(_horizontalText) ?? 0,
        VerticalOffsetCm = Parse(_verticalText) ?? 0,
        AngleDegrees = Parse(_angleText) ?? 0,
        Flipped = _flipped,
    };

    private static double? Parse(string text) =>
        double.TryParse(text, NumberStyles.Float, PtBr, out var value) || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            ? value
            : null;
}

/// <summary>
/// Aba Tabicas e Cantoneiras: as duas peças (tabica e cantoneira), as palavras que reconhecem as sancas, as bordas livres e os
/// parâmetros copiados para as peças.
/// </summary>
internal sealed class TrimSettingsViewModel : ViewModelBase
{
    private string _sancaText;
    private string _parametersText;
    private bool _freeEdges;

    public TrimSettingsViewModel(CeilingTrimSettings settings, IReadOnlyList<ProfileOption> profiles, IReadOnlyList<string> materials, IReadOnlyList<string> subcategories)
    {
        Basis = settings;
        Materials = new[] { string.Empty }.Concat(materials).ToList();
        Subcategories = subcategories;
        HasProfiles = profiles.Count > 0;
        Tabica = new TrimStyleEditor("Tabica", settings.Tabica, profiles, Materials, subcategories);
        Cantoneira = new TrimStyleEditor("Cantoneira", settings.Cantoneira, profiles, Materials, subcategories);
        _sancaText = string.Join(", ", settings.SancaKeywords);
        _parametersText = string.Join(", ", settings.CopyParameters);
        _freeEdges = settings.FreeEdges;
        foreach (var editor in new[] { Tabica, Cantoneira })
            editor.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(TrimStyleEditor.Error) or nameof(TrimStyleEditor.Name))
                    OnPropertyChanged(nameof(Error));
            };
    }

    /// <summary>As configurações gravadas (as escolhas por tipo de forro passam adiante sem mudar).</summary>
    public CeilingTrimSettings Basis { get; }

    public TrimStyleEditor Tabica { get; }

    public TrimStyleEditor Cantoneira { get; }

    public IReadOnlyList<string> Materials { get; }

    public IReadOnlyList<string> Subcategories { get; }

    public bool HasProfiles { get; }

    public bool NoProfiles => !HasProfiles;

    public string SancaText
    {
        get => _sancaText;
        set => SetField(ref _sancaText, value ?? string.Empty);
    }

    public string ParametersText
    {
        get => _parametersText;
        set => SetField(ref _parametersText, value ?? string.Empty);
    }

    public bool FreeEdges
    {
        get => _freeEdges;
        set => SetField(ref _freeEdges, value);
    }

    public string? Error =>
        Tabica.Error ?? Cantoneira.Error
        ?? (string.Equals(Tabica.Name.Trim(), Cantoneira.Name.Trim(), StringComparison.CurrentCultureIgnoreCase)
            ? "A tabica e a cantoneira precisam de nomes diferentes (cada uma é uma família)."
            : null);

    public CeilingTrimSettings ToSettings() => new()
    {
        Tabica = Tabica.ToSettings(),
        Cantoneira = Cantoneira.ToSettings(),
        SancaKeywords = SpotSettingsViewModel.Words(_sancaText),
        CopyParameters = SpotSettingsViewModel.Words(_parametersText),
        FreeEdges = _freeEdges,
        FinishByCeilingType = Basis.FinishByCeilingType,
    };
}
