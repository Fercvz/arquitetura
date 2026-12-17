using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace Bohrer.Revit.Features.Detailing.CeilingTrims;

/// <summary>Como montar a família de uma peça (tabica ou cantoneira). Comprimentos em pés (unidade interna).</summary>
internal sealed record TrimFamilySpec(
    string FamilyName,
    FamilySymbol Profile,
    double HorizontalOffset,
    double VerticalOffset,
    double AngleDegrees,
    bool Flipped,
    string Subcategory)
{
    /// <summary>Muda quando muda a forma da peça: aí a família é refeita.</summary>
    public string Signature =>
        string.Join("|", "v2-meia-esquadria", Profile.Family.Name, Profile.Name, Round(HorizontalOffset), Round(VerticalOffset),
            Round(AngleDegrees), Flipped, Subcategory);

    private static string Round(double value) => Math.Round(value, 6).ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Cria a família baseada em linha (Modelo Genérico) de uma peça: o perfil do modelo extrudado ao longo da linha.
/// A linha fica na aresta de cima do forro, como o caminho do Sweep feito à mão; o eixo X do perfil aponta para
/// dentro do forro (lado esquerdo da linha) e o Y para cima. Os deslocamentos e o ângulo valem como no Sweep.
/// As pontas são cortadas em meia-esquadria pelos parâmetros de instância <see cref="StartAngleParameter"/> e
/// <see cref="EndAngleParameter"/> (0 = ponta reta): o sólido passa um pouco das pontas e um vazio em cada ponta corta
/// o que fica além do plano do corte. Cada vazio é uma mescla (blend) entre dois retângulos, um de cada lado da peça,
/// presos a planos de referência que andam com o ângulo; assim a face inclinada da mescla é o plano do corte.
/// </summary>
internal static class TrimFamilyBuilder
{
    private static readonly Guid SchemaGuid = new("8F3C2A71-5D94-4E1B-A6C8-0B7E2D9F4A13");
    private const string SchemaName = "BohrerTrimFamily";
    private const string SignatureField = "Signature";
    public const string MaterialParameter = "Material da peça";
    public const string StartAngleParameter = "Ângulo início";
    public const string EndAngleParameter = "Ângulo fim";

    /// <summary>Maior corte das pontas (canto de 120°). Igual ao padrão de <see cref="Bohrer.Core.CeilingTrims.TrimOptions"/>.</summary>
    public const double MaxMiterDegrees = 60;

    private const double Cm = 1 / 30.48;

    /// <summary>
    /// Família pronta no projeto, com a forma pedida. Refaz e recarrega a família só se a forma mudou.
    /// Não pode ser chamado com transação aberta (abre a família do perfil e grava a nova família).
    /// </summary>
    public static Family Ensure(Document document, TrimFamilySpec spec, out bool rebuilt)
    {
        // O nome vem do arquivo .rfa: caracteres que o Windows não aceita em arquivo (como "/") viram "_" no carregamento
        // e a família é renomeada depois para o nome pedido, se o Revit aceitar.
        var fileName = Sanitize(spec.FamilyName);
        var existing = FindFamily(document, spec.FamilyName) ?? FindFamily(document, fileName);
        if (existing != null && ReadSignature(existing) == spec.Signature)
        {
            rebuilt = false;
            return existing;
        }

        var loops = ReadProfile(document, spec.Profile);
        var folder = Path.Combine(Path.GetTempPath(), "Bohrer", "familias");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, fileName + ".rfa");
        Build(document.Application, spec, loops, path);

        Family? family = null;
        using (var transaction = new Transaction(document, "Bohrer: carregar família " + spec.FamilyName))
        {
            // Recarregar a família refaz as peças que já existem: avisos (como peças repetidas) não devem parar o comando.
            var options = transaction.GetFailureHandlingOptions();
            options.SetFailuresPreprocessor(new IgnoreWarnings());
            transaction.SetFailureHandlingOptions(options);
            transaction.Start();
            if (existing != null && existing.Name != fileName)
                existing.Name = fileName;
            if (!document.LoadFamily(path, new OverwriteOptions(), out family) || family == null)
                family = FindFamily(document, fileName) ?? throw new InvalidOperationException("A família da peça não foi carregada.");

            if (family.Name != spec.FamilyName)
            {
                try
                {
                    family.Name = spec.FamilyName;
                }
                catch (Autodesk.Revit.Exceptions.ArgumentException)
                {
                    // nome com caractere proibido pelo Revit: fica o nome do arquivo
                }
            }

            WriteSignature(family, spec.Signature);
            transaction.Commit();
        }

        rebuilt = true;
        return family;
    }

    private static Family? FindFamily(Document document, string name) =>
        new FilteredElementCollector(document).OfClass(typeof(Family)).Cast<Family>()
            .FirstOrDefault(f => f.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));

    private sealed class IgnoreWarnings : IFailuresPreprocessor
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

    /// <summary>Tipo da família com o nome dado (cria duplicando o primeiro). Exige transação aberta.</summary>
    public static FamilySymbol EnsureType(Document document, Family family, string typeName, ElementId materialId, string ifcPredefinedType)
    {
        var symbols = family.GetFamilySymbolIds().Select(document.GetElement).Cast<FamilySymbol>().ToList();
        var symbol = symbols.FirstOrDefault(s => s.Name == typeName)
                     ?? (FamilySymbol)symbols[0].Duplicate(UniqueTypeName(symbols, typeName));
        if (!symbol.IsActive)
            symbol.Activate();
        symbol.LookupParameter(MaterialParameter)?.Set(materialId);
        symbol.get_Parameter(BuiltInParameter.IFC_EXPORT_ELEMENT_TYPE_AS)?.Set("IfcCovering");
        symbol.get_Parameter(BuiltInParameter.IFC_EXPORT_PREDEFINEDTYPE_TYPE)?.Set(ifcPredefinedType);
        return symbol;
    }

    private static string UniqueTypeName(IEnumerable<FamilySymbol> symbols, string name)
    {
        var names = symbols.Select(s => s.Name).ToHashSet();
        var candidate = name;
        for (var i = 2; names.Contains(candidate); i++)
            candidate = $"{name} ({i})";
        return candidate;
    }

    /// <summary>Contornos fechados do perfil (coordenadas do perfil, em pés), no tipo escolhido.</summary>
    public static List<List<Curve>> ReadProfile(Document document, FamilySymbol profile)
    {
        var familyDocument = document.EditFamily(profile.Family);
        try
        {
            var curves = new List<Curve>();
            using (var transaction = new Transaction(familyDocument, "tipo"))
            {
                transaction.Start();
                var manager = familyDocument.FamilyManager;
                var type = manager.Types.Cast<FamilyType>().FirstOrDefault(t => t.Name == profile.Name);
                if (type != null)
                    manager.CurrentType = type;
                familyDocument.Regenerate();
                foreach (var element in new FilteredElementCollector(familyDocument).OfClass(typeof(CurveElement)).Cast<CurveElement>())
                {
                    if (element is ModelCurve { IsReferenceLine: true } || element.GeometryCurve is not { IsBound: true } curve)
                        continue;
                    if (element.LineStyle is GraphicsStyle style && style.Name.Contains("Invisible", StringComparison.OrdinalIgnoreCase))
                        continue;
                    curves.Add(curve.Clone());
                }

                transaction.RollBack();
            }

            var loops = ChainLoops(curves);
            if (loops.Count == 0)
                throw new InvalidOperationException($"O perfil \"{profile.Family.Name} : {profile.Name}\" não tem um contorno fechado.");
            return loops;
        }
        finally
        {
            familyDocument.Close(false);
        }
    }

    /// <summary>Liga as curvas soltas em contornos fechados (a ordem do arquivo do perfil é qualquer).</summary>
    public static List<List<Curve>> ChainLoops(List<Curve> curves)
    {
        const double tolerance = 1e-4;
        var pending = curves.ToList();
        var loops = new List<List<Curve>>();
        while (pending.Count > 0)
        {
            var loop = new List<Curve> { pending[0] };
            pending.RemoveAt(0);
            var start = loop[0].GetEndPoint(0);
            var end = loop[0].GetEndPoint(1);
            var progress = true;
            while (end.DistanceTo(start) > tolerance && progress)
            {
                progress = false;
                for (var i = 0; i < pending.Count; i++)
                {
                    var c = pending[i];
                    if (c.GetEndPoint(0).DistanceTo(end) < tolerance)
                    {
                        loop.Add(c);
                    }
                    else if (c.GetEndPoint(1).DistanceTo(end) < tolerance)
                    {
                        c = c.CreateReversed();
                        loop.Add(c);
                    }
                    else
                    {
                        continue;
                    }

                    end = c.GetEndPoint(1);
                    pending.RemoveAt(i);
                    progress = true;
                    break;
                }
            }

            if (end.DistanceTo(start) <= tolerance && loop.Count >= 2)
                loops.Add(loop);
        }

        return loops;
    }

    /// <summary>Ponto do perfil (x, y) já com espelho, ângulo e deslocamentos, como no Sweep.</summary>
    public static (double X, double Y) Place(double x, double y, TrimFamilySpec spec)
    {
        if (spec.Flipped)
            x = -x;
        var a = spec.AngleDegrees * Math.PI / 180;
        var rx = x * Math.Cos(a) - y * Math.Sin(a);
        var ry = x * Math.Sin(a) + y * Math.Cos(a);
        return (rx + spec.HorizontalOffset, ry + spec.VerticalOffset);
    }

    private static void Build(Autodesk.Revit.ApplicationServices.Application application, TrimFamilySpec spec, List<List<Curve>> loops, string path)
    {
        var template = FindTemplate(application)
                       ?? throw new InvalidOperationException("Não achei o modelo de família \"Generic Model line based.rft\" na pasta de modelos do Revit.");
        var family = application.NewFamilyDocument(template);
        try
        {
            using (var transaction = new Transaction(family, "Bohrer: peça"))
            {
                transaction.Start();
                BuildGeometry(family, spec, loops);
                transaction.Commit();
            }

            family.SaveAs(path, new SaveAsOptions { OverwriteExistingFile = true });
        }
        finally
        {
            family.Close(false);
        }
    }

    /// <summary>Monta a peça no documento da família (transação aberta). Público para o teste no Revit.</summary>
    public static void BuildGeometry(Document family, TrimFamilySpec spec, List<List<Curve>> loops)
    {
        var planes = new FilteredElementCollector(family).OfClass(typeof(ReferencePlane)).Cast<ReferencePlane>().ToList();
        var left = planes.First(p => p.Name == "Left");
        var right = planes.First(p => p.Name == "Right");
        var x0 = left.BubbleEnd.X;
        var x1 = right.BubbleEnd.X;
        var length = x1 - x0;
        var plan = new FilteredElementCollector(family).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
            .First(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan);
        var elevation = new FilteredElementCollector(family).OfClass(typeof(View)).Cast<View>()
            .First(v => !v.IsTemplate && v.ViewType == ViewType.Elevation && Math.Abs(v.ViewDirection.Y) > 0.99);

        var profile = new CurveArrArray();
        var points = new List<XYZ>();
        foreach (var loop in loops)
        {
            var array = new CurveArray();
            foreach (var curve in loop)
            {
                var mapped = ToFamily(curve, spec);
                array.Append(mapped);
                points.AddRange(mapped.Tessellate());
            }

            profile.Append(array);
        }

        // Medidas dos cortes: o perfil fica entre -half e +half (lado do forro = +Y); o sólido passa "extension" das
        // pontas, o bastante para o maior corte; os vazios vão até "reach".
        var half = points.Max(p => Math.Abs(p.Y)) + 1 * Cm;
        var extension = half * Math.Tan(MaxMiterDegrees * Math.PI / 180) + 0.5 * Cm;
        var reach = extension + 2 * Cm;
        var zLow = points.Min(p => p.Z) - 1 * Cm;
        var zHigh = points.Max(p => p.Z) + 1 * Cm;

        var sketchPlane = SketchPlane.Create(family, left.Id);
        var extrusion = family.FamilyCreate.NewExtrusion(true, profile, sketchPlane, length);
        var sign = sketchPlane.GetPlane().Normal.X < 0 ? -1 : 1;
        extrusion.get_Parameter(BuiltInParameter.EXTRUSION_START_PARAM).Set(-extension * sign);
        extrusion.get_Parameter(BuiltInParameter.EXTRUSION_END_PARAM).Set((length + extension) * sign);
        family.Regenerate();

        var manager = family.FamilyManager;
        var material = manager.AddParameter(MaterialParameter, GroupTypeId.Materials, SpecTypeId.Reference.Material, false);
        manager.AssociateElementParameterToFamilyParameter(extrusion.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM), material);

        // Planos: o fim do sólido acompanha a linha (Right) e cada ponta tem o plano do alcance e os dois planos do corte.
        var solidEnd = NewPlane(family, plan, x1 + extension, "Bohrer fim do sólido");
        Lock(family, plan, right, solidEnd);
        var endFace = FindFace(extrusion, XYZ.BasisX, x1 + extension);
        family.FamilyCreate.NewAlignment(plan, solidEnd.GetReference(), endFace).IsLocked = true;

        var reachParameter = manager.AddParameter("Alcance do corte", GroupTypeId.Geometry, SpecTypeId.Length, false);
        var halfParameter = manager.AddParameter("Meia largura do corte", GroupTypeId.Geometry, SpecTypeId.Length, false);
        manager.Set(reachParameter, reach);
        manager.Set(halfParameter, half);

        var startAngle = manager.AddParameter(StartAngleParameter, GroupTypeId.Geometry, SpecTypeId.Angle, true);
        var endAngle = manager.AddParameter(EndAngleParameter, GroupTypeId.Geometry, SpecTypeId.Angle, true);
        manager.Set(startAngle, 0.0);
        manager.Set(endAngle, 0.0);

        var cutStart = Cut(family, plan, elevation, left, x0, -1, reach, half, zLow, zHigh, "Corte início", startAngle);
        var cutEnd = Cut(family, plan, elevation, right, x1, 1, reach, half, zLow, zHigh, "Corte fim", endAngle);

        // Numa família comum o vazio criado pela API não corta o sólido sozinho: a combinação faz o corte.
        var members = new CombinableElementArray();
        members.Append(extrusion);
        members.Append(cutStart);
        members.Append(cutEnd);
        family.CombineElements(members);
        family.Regenerate();

        if (!string.IsNullOrWhiteSpace(spec.Subcategory))
        {
            var category = family.OwnerFamily.FamilyCategory;
            var sub = category.SubCategories.Cast<Category>().FirstOrDefault(c => c.Name == spec.Subcategory)
                      ?? family.Settings.Categories.NewSubcategory(category, spec.Subcategory);
            extrusion.Subcategory = sub;
        }

        family.OwnerFamily.get_Parameter(BuiltInParameter.FAMILY_ALWAYS_VERTICAL)?.Set(1);
    }

    /// <summary>
    /// Vazio de uma ponta (<paramref name="end"/>: o plano Left ou Right, em <paramref name="x"/>; <paramref name="side"/>
    /// = -1 no início, +1 no fim). O vazio vai do plano do corte até o alcance; o plano do corte cruza a linha da peça na
    /// ponta, inclinado pelo ângulo: em Y = -half fica a "A" e em Y = +half fica a "B" (distâncias medidas do alcance).
    /// </summary>
    private static GenericForm Cut(
        Document family, ViewPlan plan, View elevation, ReferencePlane end, double x, int side, double reach, double half, double zLow, double zHigh,
        string name, FamilyParameter angle)
    {
        var manager = family.FamilyManager;
        var far = NewPlane(family, plan, x + side * reach, $"Bohrer {name} alcance");
        Lock(family, plan, end, far);
        var planeA = NewPlane(family, plan, x, $"Bohrer {name} A");
        var planeB = NewPlane(family, plan, x, $"Bohrer {name} B");
        var parameterA = manager.AddParameter($"{name} A", GroupTypeId.Geometry, SpecTypeId.Length, true);
        var parameterB = manager.AddParameter($"{name} B", GroupTypeId.Geometry, SpecTypeId.Length, true);
        manager.Set(parameterA, reach);
        manager.Set(parameterB, reach);
        Dimension(family, plan, far, planeA).FamilyLabel = parameterA;
        Dimension(family, plan, far, planeB).FamilyLabel = parameterB;

        // No início o corte fica em x = u·tan(ângulo); no fim, em x = L − u·tan(ângulo). Nos dois casos, a distância do
        // alcance até o corte é alcance − half·tan em Y = −half e alcance + half·tan em Y = +half.
        manager.SetFormula(parameterA, $"Alcance do corte - Meia largura do corte * tan({angle.Definition.Name})");
        manager.SetFormula(parameterB, $"Alcance do corte + Meia largura do corte * tan({angle.Definition.Name})");

        // Os dois vazios com o contorno no mesmo sentido: com o sentido invertido o Revit vira a mescla do avesso e ela
        // não corta nada.
        var xMin = Math.Min(x, x + side * reach);
        var xMax = Math.Max(x, x + side * reach);
        CurveArray Rectangle(double y)
        {
            var a = new XYZ(xMax, y, zLow);
            var b = new XYZ(xMin, y, zLow);
            var c = new XYZ(xMin, y, zHigh);
            var d = new XYZ(xMax, y, zHigh);
            var array = new CurveArray();
            array.Append(Line.CreateBound(a, b));
            array.Append(Line.CreateBound(b, c));
            array.Append(Line.CreateBound(c, d));
            array.Append(Line.CreateBound(d, a));
            return array;
        }

        var basePlane = SketchPlane.Create(family, Plane.CreateByNormalAndOrigin(XYZ.BasisY, new XYZ(0, -half, 0)));
        var blend = family.FamilyCreate.NewBlend(false, Rectangle(half), Rectangle(-half), basePlane);
        family.Regenerate();

        LockSketchLine(family, elevation, blend.BottomSketch, x, planeA);
        LockSketchLine(family, elevation, blend.BottomSketch, x + side * reach, far);
        LockSketchLine(family, elevation, blend.TopSketch, x, planeB);
        LockSketchLine(family, elevation, blend.TopSketch, x + side * reach, far);
        family.Regenerate();
        return blend;
    }

    /// <summary>Prende ao plano a linha vertical do esboço que fica em <paramref name="x"/>.</summary>
    private static void LockSketchLine(Document family, View view, Sketch sketch, double x, ReferencePlane plane)
    {
        var line = sketch.GetAllElements().Select(family.GetElement).OfType<CurveElement>()
            .FirstOrDefault(e => e.GeometryCurve is Line l && Math.Abs(l.Direction.Z) > 0.999 && Math.Abs(l.GetEndPoint(0).X - x) < 1e-6)
            ?? throw new InvalidOperationException("Não achei a linha do esboço do corte da ponta.");
        family.FamilyCreate.NewAlignment(view, plane.GetReference(), line.GeometryCurve.Reference).IsLocked = true;
    }

    private static ReferencePlane NewPlane(Document family, View plan, double x, string name)
    {
        var plane = family.FamilyCreate.NewReferencePlane(new XYZ(x, -1, 0), new XYZ(x, 1, 0), XYZ.BasisZ, plan);
        plane.Name = name;
        family.Regenerate(); // sem isso o plano novo ainda não pode ser cotado
        return plane;
    }

    private static Dimension Dimension(Document family, View plan, ReferencePlane a, ReferencePlane b)
    {
        var references = new ReferenceArray();
        references.Append(a.GetReference());
        references.Append(b.GetReference());
        var line = Line.CreateBound(new XYZ(a.BubbleEnd.X, -1.5, 0), new XYZ(b.BubbleEnd.X, -1.5, 0));
        return family.FamilyCreate.NewLinearDimension(plan, line, references);
    }

    /// <summary>Distância fixa entre dois planos paralelos (cota travada).</summary>
    private static void Lock(Document family, View plan, ReferencePlane a, ReferencePlane b) => Dimension(family, plan, a, b).IsLocked = true;

    /// <summary>Do plano do perfil (x para dentro do forro, y para cima) para a família (Y à esquerda da linha, Z para cima).</summary>
    private static Curve ToFamily(Curve curve, TrimFamilySpec spec)
    {
        XYZ Map(XYZ p)
        {
            var (x, y) = Place(p.X, p.Y, spec);
            return new XYZ(0, x, y);
        }

        return curve switch
        {
            Line => Line.CreateBound(Map(curve.GetEndPoint(0)), Map(curve.GetEndPoint(1))),
            Arc arc => Arc.Create(Map(arc.GetEndPoint(0)), Map(arc.GetEndPoint(1)), Map(arc.Evaluate(0.5, true))),
            _ => throw new InvalidOperationException("O perfil tem uma curva que não é linha nem arco."),
        };
    }

    private static Reference FindFace(Extrusion extrusion, XYZ normal, double x)
    {
        var options = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true };
        foreach (var obj in extrusion.get_Geometry(options))
        {
            if (obj is not Solid solid)
                continue;
            foreach (Face face in solid.Faces)
            {
                if (face is PlanarFace planar && planar.FaceNormal.IsAlmostEqualTo(normal) && Math.Abs(planar.Origin.X - x) < 1e-6)
                    return planar.Reference;
            }
        }

        throw new InvalidOperationException("Não achei a face da ponta da peça.");
    }

    private static string? FindTemplate(Autodesk.Revit.ApplicationServices.Application application)
    {
        var root = application.FamilyTemplatePath;
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Autodesk", "RVT " + application.VersionNumber, "Family Templates");
        if (!Directory.Exists(root))
            return null;
        var files = Directory.EnumerateFiles(root, "*.rft", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f).Contains("Generic Model line based", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return files.FirstOrDefault(f => Path.GetFileName(f).StartsWith("Metric", StringComparison.OrdinalIgnoreCase)) ?? files.FirstOrDefault();
    }

    private static string Sanitize(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();

    private static Schema GetOrCreateSchema()
    {
        var schema = Schema.Lookup(SchemaGuid);
        if (schema != null)
            return schema;
        var builder = new SchemaBuilder(SchemaGuid);
        builder.SetSchemaName(SchemaName);
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Public);
        builder.AddSimpleField(SignatureField, typeof(string));
        return builder.Finish();
    }

    private static string? ReadSignature(Family family)
    {
        var schema = Schema.Lookup(SchemaGuid);
        if (schema == null)
            return null;
        var entity = family.GetEntity(schema);
        return entity.IsValid() ? entity.Get<string>(SignatureField) : null;
    }

    private static void WriteSignature(Family family, string signature)
    {
        var entity = new Entity(GetOrCreateSchema());
        entity.Set(SignatureField, signature);
        family.SetEntity(entity);
    }

    private sealed class OverwriteOptions : IFamilyLoadOptions
    {
        public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues)
        {
            overwriteParameterValues = false;
            return true;
        }

        public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
        {
            source = FamilySource.Family;
            overwriteParameterValues = false;
            return true;
        }
    }
}
