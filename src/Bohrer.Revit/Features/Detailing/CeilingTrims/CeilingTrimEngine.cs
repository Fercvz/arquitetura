using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Structure;
using Bohrer.Core.CeilingTrims;

namespace Bohrer.Revit.Features.Detailing.CeilingTrims;

/// <summary>Acabamento configurado, já resolvido no modelo (perfil, material e nomes).</summary>
internal sealed record TrimStyle(TrimFinish Finish, TrimFamilySpec Spec, string TypeName, ElementId MaterialId, string IfcPredefinedType);

/// <summary>O que fazer num forro: criar tabica, cantoneira ou só apagar as peças do Bohrer (<see cref="TrimFinish.None"/>).</summary>
internal sealed record TrimRequest(Ceiling Ceiling, TrimFinish Finish);

/// <summary>
/// Regras gerais: o que conta como sanca, os parâmetros copiados para as peças e se a borda sem parede (desnível sem
/// sanca modelada, borda livre) também recebe peça.
/// </summary>
internal sealed record TrimEngineOptions(
    IReadOnlyList<string> SancaKeywords, IReadOnlyList<string> CopyParameters, bool IncludeFreeEdges, double ContactToleranceCm = 3);

/// <summary>Resultado de um forro.</summary>
internal sealed record TrimCeilingResult(
    ElementId CeilingId,
    TrimFinish Finish,
    int Pieces,
    double Length,
    int Removed,
    string? Problem,
    string? RoomName,
    string LevelName)
{
    /// <summary>Forro deixado de lado (outra opção de projeto): as peças dele não foram mexidas.</summary>
    public bool Skipped { get; init; }
}

/// <summary>Resultado da execução inteira.</summary>
internal sealed class TrimRunResult
{
    public List<TrimCeilingResult> Ceilings { get; } = new();

    /// <summary>Parâmetros da lista que as peças não têm (não estão ligados à categoria Modelo Genérico).</summary>
    public SortedSet<string> MissingParameters { get; } = new(StringComparer.CurrentCultureIgnoreCase);

    public List<string> Families { get; } = new();
}

/// <summary>
/// Cria as tabicas e cantoneiras dos forros: acha os trechos da borda encostados em parede, pilar ou sanca e coloca
/// uma peça (família baseada em linha) por trecho reto, com os cantos em meia-esquadria.
/// </summary>
internal sealed class CeilingTrimEngine
{
    private const double Cm = 1 / 30.48;

    private readonly Document _document;
    private readonly TrimEngineOptions _options;
    private readonly Dictionary<ElementId, List<Triangle3>> _meshes = new();
    private readonly Dictionary<ElementId, CeilingShape?> _shapes = new();
    private RoomFinder? _rooms;

    public CeilingTrimEngine(Document document, TrimEngineOptions options)
    {
        _document = document;
        _options = options;
    }

    /// <summary>
    /// Executa os pedidos. Não pode haver transação aberta (a família da peça pode ser montada e carregada antes);
    /// use dentro de um TransactionGroup para desfazer tudo com um Ctrl+Z.
    /// </summary>
    public TrimRunResult Run(IReadOnlyList<TrimRequest> requests, IReadOnlyDictionary<TrimFinish, TrimStyle> styles)
    {
        var result = new TrimRunResult();
        var families = new Dictionary<TrimFinish, Family>();
        foreach (var finish in requests.Select(r => r.Finish).Where(f => f != TrimFinish.None).Distinct())
        {
            var style = styles[finish];
            var family = TrimFamilyBuilder.Ensure(_document, style.Spec, out var rebuilt);
            families[finish] = family;
            result.Families.Add($"{family.Name}{(rebuilt ? " (montada agora)" : string.Empty)}");
        }

        var existing = TrimStorage.FindByCeiling(_document);
        using var transaction = new Transaction(_document, "Bohrer: Tabicas e Cantoneiras");
        var failureOptions = transaction.GetFailureHandlingOptions();
        failureOptions.SetFailuresPreprocessor(new WarningSwallower());
        transaction.SetFailureHandlingOptions(failureOptions);
        transaction.Start();

        var symbols = new Dictionary<TrimFinish, FamilySymbol>();
        foreach (var (finish, family) in families)
        {
            var style = styles[finish];
            symbols[finish] = TrimFamilyBuilder.EnsureType(_document, family, style.TypeName, style.MaterialId, style.IfcPredefinedType);
        }

        // O Revit cria os elementos na opção de projeto ativa: só dá para criar as peças dos forros dessa opção
        // (ou do modelo principal, com o modelo principal ativo).
        var activeOption = DesignOption.GetActiveDesignOptionId(_document);
        foreach (var request in requests)
        {
            var ceiling = request.Ceiling;
            var levelName = (_document.GetElement(ceiling.LevelId) as Level)?.Name ?? string.Empty;
            var ceilingOption = ceiling.DesignOption?.Id ?? ElementId.InvalidElementId;
            if (ceilingOption != activeOption)
            {
                var where = ceiling.DesignOption?.Name.Replace("<primary>", string.Empty).Trim() is { } option
                    ? $"está na opção de projeto \"{option}\": ative essa opção e rode de novo"
                    : "está no Main Model: ative o Main Model e rode de novo";
                result.Ceilings.Add(new TrimCeilingResult(ceiling.Id, request.Finish, 0, 0, 0, where, null, levelName) { Skipped = true });
                continue;
            }

            var removed = 0;
            if (existing.TryGetValue(ceiling.UniqueId, out var old))
            {
                var ids = old.Select(m => m.PieceId).Where(id => _document.GetElement(id) != null).ToList();
                if (ids.Count > 0)
                    _document.Delete(ids);
                removed = ids.Count;
            }

            if (request.Finish == TrimFinish.None)
            {
                result.Ceilings.Add(new TrimCeilingResult(ceiling.Id, TrimFinish.None, 0, 0, removed, null, null, levelName));
                continue;
            }

            try
            {
                var shape = Shape(ceiling);
                if (shape == null)
                {
                    result.Ceilings.Add(new TrimCeilingResult(ceiling.Id, request.Finish, 0, 0, removed, "forro inclinado ou sem face horizontal: ignorado", null, levelName));
                    continue;
                }

                var room = shape.FindRoom(_rooms ??= new RoomFinder(_document));
                var options = new TrimOptions(_options.ContactToleranceCm * Cm, GapFill: 2 * Cm, MinLength: 2 * Cm,
                    IncludeFreeEdges: _options.IncludeFreeEdges, MaxMiterDegrees: TrimFamilyBuilder.MaxMiterDegrees);
                var pieces = TrimLayout.Layout(shape.Loops, FindClosures(shape), options, _options.IncludeFreeEdges ? Neighbours(shape) : null);
                var level = (Level)_document.GetElement(ceiling.LevelId);
                var symbol = symbols[request.Finish];
                var length = 0.0;
                foreach (var piece in pieces)
                {
                    var line = Line.CreateBound(new XYZ(piece.Start.X, piece.Start.Y, shape.TopZ), new XYZ(piece.End.X, piece.End.Y, shape.TopZ));
                    var instance = _document.Create.NewFamilyInstance(line, symbol, level, StructuralType.NonStructural);
                    instance.get_Parameter(BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM)?.Set(shape.TopZ - level.ProjectElevation);
                    instance.LookupParameter(TrimFamilyBuilder.StartAngleParameter)?.Set(piece.StartMiter);
                    instance.LookupParameter(TrimFamilyBuilder.EndAngleParameter)?.Set(piece.EndMiter);
                    CopyParameters(instance, ceiling, room, result.MissingParameters);
                    TrimStorage.Mark(instance, ceiling.UniqueId, request.Finish, shape.Fingerprint);
                    length += piece.Length;
                }

                var problem = pieces.Count == 0 ? "nenhum trecho encostado em parede, pilar ou sanca" : null;
                result.Ceilings.Add(new TrimCeilingResult(ceiling.Id, request.Finish, pieces.Count, length, removed, problem, RoomName(room), levelName));
            }
            catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException or ArgumentException)
            {
                result.Ceilings.Add(new TrimCeilingResult(ceiling.Id, request.Finish, 0, 0, removed, "erro: " + ex.Message, null, levelName));
            }
        }

        transaction.Commit();
        return result;
    }

    /// <summary>
    /// Faces de paredes, pilares e sancas perto da borda do forro: o contorno delas logo acima, no meio e logo abaixo da
    /// espessura do forro (assim valem a parede que passa do forro, a que para nele e a sanca dos desníveis).
    /// </summary>
    private List<Segment2> FindClosures(CeilingShape shape)
    {
        var xs = shape.Loops.SelectMany(l => l).Select(p => p.X).ToList();
        var ys = shape.Loops.SelectMany(l => l).Select(p => p.Y).ToList();
        var margin = 10 * Cm;
        var outline = new Outline(
            new XYZ(xs.Min() - margin, ys.Min() - margin, shape.BottomZ - 5 * Cm),
            new XYZ(xs.Max() + margin, ys.Max() + margin, shape.TopZ + 5 * Cm));
        var categories = new ElementMulticategoryFilter(new[]
        {
            BuiltInCategory.OST_Walls, BuiltInCategory.OST_Columns, BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_GenericModel,
        });
        var candidates = new FilteredElementCollector(_document)
            .WherePasses(categories)
            .WherePasses(new BoundingBoxIntersectsFilter(outline))
            .WhereElementIsNotElementType()
            .Where(e => e.Id != shape.Ceiling.Id && IsClosure(e) && SameOption(e, shape.Ceiling))
            .ToList();

        var heights = new[] { shape.TopZ + 1 * Cm, (shape.TopZ + shape.BottomZ) / 2, shape.BottomZ - 1 * Cm };
        var segments = new List<Segment2>();
        foreach (var element in candidates)
        {
            var mesh = Mesh(element);
            foreach (var z in heights)
                segments.AddRange(MeshSlicer.Slice(mesh, z));
        }

        return segments;
    }

    private CeilingShape? Shape(Ceiling ceiling)
    {
        if (!_shapes.TryGetValue(ceiling.Id, out var shape))
            _shapes[ceiling.Id] = shape = CeilingShape.Read(ceiling);
        return shape;
    }

    /// <summary>Bordas dos outros forros na mesma altura (até 2 cm de diferença na face de baixo), perto deste.</summary>
    private List<Segment2> Neighbours(CeilingShape shape)
    {
        var xs = shape.Loops.SelectMany(l => l).Select(p => p.X).ToList();
        var ys = shape.Loops.SelectMany(l => l).Select(p => p.Y).ToList();
        var margin = 10 * Cm;
        var outline = new Outline(
            new XYZ(xs.Min() - margin, ys.Min() - margin, shape.BottomZ - 5 * Cm),
            new XYZ(xs.Max() + margin, ys.Max() + margin, shape.TopZ + 5 * Cm));
        var segments = new List<Segment2>();
        foreach (var other in new FilteredElementCollector(_document).OfClass(typeof(Ceiling)).WherePasses(new BoundingBoxIntersectsFilter(outline)).Cast<Ceiling>())
        {
            if (other.Id == shape.Ceiling.Id || !SameOption(other, shape.Ceiling) || Shape(other) is not { } otherShape)
                continue;
            if (Math.Abs(otherShape.BottomZ - shape.BottomZ) > 2 * Cm)
                continue;
            foreach (var loop in otherShape.Loops)
            {
                for (var i = 0; i < loop.Count; i++)
                    segments.Add(new Segment2(loop[i], loop[(i + 1) % loop.Count]));
            }
        }

        return segments;
    }

    private bool IsClosure(Element element)
    {
        if (element.Category?.Id.Value != (long)BuiltInCategory.OST_GenericModel)
            return true;
        if (element is not FamilyInstance instance)
            return false;
        var names = instance.Symbol.Family.Name + " " + instance.Symbol.Name;
        return _options.SancaKeywords.Any(k => !string.IsNullOrWhiteSpace(k) && names.Contains(k.Trim(), StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Elementos do modelo principal, da mesma opção do forro e (forro no principal) das opções principais.</summary>
    private static bool SameOption(Element element, Element ceiling)
    {
        var option = element.DesignOption;
        if (option == null)
            return true;
        if (ceiling.DesignOption != null)
            return option.Id == ceiling.DesignOption.Id;
        return option.IsPrimary;
    }

    private List<Triangle3> Mesh(Element element)
    {
        if (_meshes.TryGetValue(element.Id, out var cached))
            return cached;
        var triangles = new List<Triangle3>();
        foreach (var solid in CeilingShape.Solids(element.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine })))
        {
            foreach (Face face in solid.Faces)
            {
                if (face is PlanarFace { FaceNormal.Z: > 0.9999 or < -0.9999 })
                    continue;
                var mesh = face.Triangulate(0.5);
                for (var i = 0; i < mesh.NumTriangles; i++)
                {
                    var t = mesh.get_Triangle(i);
                    triangles.Add(new Triangle3(V(t.get_Vertex(0)), V(t.get_Vertex(1)), V(t.get_Vertex(2))));
                }
            }
        }

        _meshes[element.Id] = triangles;
        return triangles;
    }

    private static Vec3 V(XYZ p) => new(p.X, p.Y, p.Z);

    private void CopyParameters(FamilyInstance piece, Ceiling ceiling, Room? room, ISet<string> missing)
    {
        foreach (var name in _options.CopyParameters)
        {
            if (string.IsNullOrWhiteSpace(name))
                continue;
            var target = piece.LookupParameter(name);
            if (target == null)
            {
                missing.Add(name);
                continue;
            }

            if (target.IsReadOnly)
                continue;
            var source = HasValue(ceiling.LookupParameter(name)) ? ceiling.LookupParameter(name) : room?.LookupParameter(name);
            if (HasValue(source) && source!.StorageType == target.StorageType)
            {
                switch (source.StorageType)
                {
                    case StorageType.String:
                        target.Set(source.AsString());
                        break;
                    case StorageType.Integer:
                        target.Set(source.AsInteger());
                        break;
                    case StorageType.Double:
                        target.Set(source.AsDouble());
                        break;
                    case StorageType.ElementId:
                        target.Set(source.AsElementId());
                        break;
                }
            }
            else if (name.Contains("AMBIENTE", StringComparison.CurrentCultureIgnoreCase) && target.StorageType == StorageType.String && RoomName(room) is { } roomName)
            {
                target.Set(roomName);
            }
        }
    }

    private static bool HasValue(Parameter? parameter) =>
        parameter is { HasValue: true } && (parameter.StorageType != StorageType.String || !string.IsNullOrWhiteSpace(parameter.AsString()));

    private static string? RoomName(Room? room) => room?.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString();

    /// <summary>Aceita os avisos do Revit sem mostrar janela (a criação segue).</summary>
    private sealed class WarningSwallower : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor accessor)
        {
            foreach (var failure in accessor.GetFailureMessages())
            {
                if (failure.GetSeverity() == FailureSeverity.Warning)
                    accessor.DeleteWarning(failure);
            }

            return FailureProcessingResult.Continue;
        }
    }
}
