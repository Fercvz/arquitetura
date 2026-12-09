namespace Bohrer.Core.Storeys;

/// <summary>
/// Decide a qual pavimento cada elemento pertence. Cada elemento pertence a exatamente um pavimento,
/// então a soma das vistas de todos os pavimentos é o modelo inteiro, sem repetição.
/// </summary>
/// <remarks>
/// Regra, em ordem:
/// <list type="number">
/// <item>Se a caixa do elemento cabe inteira entre um pavimento e o pavimento de cima
/// (descontando a tolerância no topo), ele é desse pavimento. Ex.: cantoneira de forro vinculada ao nível de cima.</item>
/// <item>Senão, ele segue o nível ao qual está vinculado. Ex.: laje e vigas do pavimento de cima, prumadas.</item>
/// <item>Sem vínculo, vale o pavimento onde está a base do elemento.</item>
/// </list>
/// Somente os níveis marcados como "Pavimento da edificação" definem os pavimentos. Se nenhum estiver marcado,
/// todos os níveis são usados. Elementos vinculados a níveis auxiliares (ex.: "Forro Térreo") vão para o
/// pavimento logo abaixo desse nível.
/// </remarks>
public sealed class StoreyClassifier
{
    private readonly LevelInfo[] _storeys;
    private readonly Dictionary<long, LevelInfo> _levels;
    private readonly StoreyClassifierOptions _options;

    public StoreyClassifier(IEnumerable<LevelInfo> levels, StoreyClassifierOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(levels);

        var all = levels.ToList();
        if (all.Count == 0)
            throw new ArgumentException("O modelo não possui níveis.", nameof(levels));

        _levels = all.GroupBy(level => level.Id).ToDictionary(group => group.Key, group => group.First());

        var storeys = all.Where(level => level.IsStorey).ToList();
        UsingAllLevels = storeys.Count == 0;
        if (UsingAllLevels)
            storeys = all;

        _storeys = storeys.OrderBy(level => level.Elevation).ToArray();
        _options = options ?? new StoreyClassifierOptions();
    }

    /// <summary>Pavimentos em ordem crescente de elevação.</summary>
    public IReadOnlyList<LevelInfo> Storeys => _storeys;

    /// <summary>Verdadeiro quando nenhum nível está marcado como pavimento e todos foram usados.</summary>
    public bool UsingAllLevels { get; }

    /// <summary>Pavimento imediatamente acima do informado, ou null se for o último.</summary>
    public LevelInfo? GetUpperStorey(long storeyId)
    {
        var index = Array.FindIndex(_storeys, storey => storey.Id == storeyId);
        return index >= 0 && index + 1 < _storeys.Length ? _storeys[index + 1] : null;
    }

    public StoreyAssignment Classify(ElementInfo element)
    {
        ArgumentNullException.ThrowIfNull(element);

        if (!element.AssociationOnly && TryFindEnclosingStorey(element.MinZ, element.MaxZ, out var enclosing))
            return new StoreyAssignment(element.Id, enclosing.Id, AssignmentReason.Geometry);

        if (element.AssociatedLevelId is { } levelId && _levels.TryGetValue(levelId, out var level))
            return new StoreyAssignment(element.Id, StoreyAt(level.Elevation).Id, AssignmentReason.Association);

        return new StoreyAssignment(element.Id, StoreyAt(element.MinZ).Id, AssignmentReason.Base);
    }

    private bool TryFindEnclosingStorey(double minZ, double maxZ, out LevelInfo storey)
    {
        for (var i = 0; i < _storeys.Length; i++)
        {
            var bottom = _storeys[i].Elevation - _options.BottomTolerance;
            var top = i + 1 < _storeys.Length
                ? _storeys[i + 1].Elevation - _options.TopTolerance
                : double.PositiveInfinity;

            if (minZ >= bottom && maxZ <= top)
            {
                storey = _storeys[i];
                return true;
            }
        }

        storey = null!;
        return false;
    }

    /// <summary>Pavimento que contém a cota informada (o mais alto cuja elevação está abaixo dela).</summary>
    private LevelInfo StoreyAt(double z)
    {
        var result = _storeys[0];
        foreach (var storey in _storeys)
        {
            if (storey.Elevation <= z + _options.BottomTolerance)
                result = storey;
            else
                break;
        }

        return result;
    }
}
