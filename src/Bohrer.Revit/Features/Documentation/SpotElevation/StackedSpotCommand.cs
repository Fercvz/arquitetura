using System.Globalization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Core.Documentation;
using Bohrer.Core.Storeys;
using Bohrer.Revit.App;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Infrastructure.RevitUi;
using Bohrer.Revit.Infrastructure.Settings;
using Bohrer.Revit.Infrastructure.Storage;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.Documentation.SpotElevation;

[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.Documentation, "Cota de\nNível", IconKeys.SpotElevation,
    Order = 10,
    ToolTip = "Cota de nível com NA (topo do revestimento) e NO (base do contrapiso), onde os dois pisos estão modelados um sobre o outro.",
    Description = "Abre a cota de nível do próprio Revit, com a prévia de sempre: clique no piso, no cotovelo da chamada e no fim " +
                  "do ombro. Coloque quantas quiser; ao terminar (Esc), o Bohrer troca cada uma pela dupla NA/NO no mesmo lugar: " +
                  "acha o revestimento e o contrapiso empilhados no ponto (pelo nome do tipo, em Configurações › Cota de nível) " +
                  "e coloca duas cotas de nível do Revit, uma sobre a outra: NA no topo do revestimento e NO na base do " +
                  "contrapiso. Os valores se atualizam com o modelo.\n\n" +
                  "Onde há um piso só, a cota é retirada e o Bohrer avisa.",
    Availability = typeof(FloorPlanAvailability))]
public sealed class StackedSpotCommand : BohrerCommand
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Valores do parâmetro "Display Elevations" da cota de nível.</summary>
    private const int DisplayTop = 1;
    private const int DisplayBottom = 2;

    /// <summary>Comprimento mínimo do ombro da chamada, no papel (10 mm).</summary>
    private const double ShoulderPaper = 0.01 / 0.3048;

    /// <summary>
    /// O texto fica no ombro, entre o símbolo e a dobra da chamada. Além da largura do texto, o ombro leva o símbolo
    /// (do centro dele ao começo do texto: 2,5 mm medidos no tipo padrão) e uma sobra antes da dobra, para a chamada
    /// não cortar as letras.
    /// </summary>
    private const double SymbolToTextPaper = 0.003 / 0.3048;
    private const double LeaderClearPaper = 0.0015 / 0.3048;

    /// <summary>3º clique a menos disso (no papel) do cotovelo não decide o lado: o ombro vai para fora da chamada.</summary>
    private const double MinClickedPaper = 0.001 / 0.3048;

    protected override Result Run(CommandContext context)
    {
        var document = context.Document;
        if (document.IsReadOnly)
            throw new UserMessageException("O arquivo está aberto somente para leitura.");
        if (context.ActiveView is not ViewPlan { IsTemplate: false } view || view.GenLevel is null)
            throw new UserMessageException("Abra uma planta de piso para colocar a cota de nível.");

        EnsureWorkPlane(document, view);

        // A ferramenta nativa mostra a prévia enquanto se clica; o Bohrer troca as cotas por NA/NO ao terminar.
        NativeSpotSession.Start(context.Application, document, view);
        return Result.Succeeded;
    }

    /// <summary>Palavras e folga: as do modelo (Configurações › Cota de nível) ou, sem elas, as do usuário.</summary>
    internal static SpotElevationSettings SettingsFor(Document document) =>
        ModelSettingsStorage.Load(document).SpotElevation ?? SettingsStore.Load().SpotElevation;

    internal static FloorStackRules RulesFor(SpotElevationSettings settings) =>
        new(settings.ScreedKeywords, settings.FinishKeywords, LengthUnits.FromCentimeters(settings.MaxGapCm));

    /// <summary>
    /// Acha o revestimento e o contrapiso no ponto do piso clicado e coloca a dupla NA/NO. Exige transação aberta.
    /// Devolve o motivo quando não dá (e não cria nada).
    /// </summary>
    internal static string? PlaceAt(Document document, ViewPlan view, Floor floor, XYZ point, XYZ bendPoint, XYZ shoulderPoint,
        SpotElevationSettings settings)
    {
        var hits = FloorProbe.At(document, view, point);
        if (hits.All(hit => hit.Floor.Id != floor.Id) && FloorProbe.Measure(floor, point) is { } own)
            hits.Add(own);

        var stack = FloorStack.Find(hits.Select(hit => hit.Slice).ToList(), floor.Id.Value, RulesFor(settings));
        if (!stack.Found)
            return Problem(stack, settings, view.GenLevel?.ProjectElevation ?? 0);

        var finish = hits.First(hit => hit.Slice.Id == stack.Finish!.Id);
        var screed = hits.First(hit => hit.Slice.Id == stack.Screed!.Id);
        Place(document, view, finish, screed, bendPoint, shoulderPoint, settings);
        return null;
    }

    /// <summary>
    /// Duas cotas de nível do Revit com a mesma chamada: a de cima (NA) no topo do revestimento e a de baixo (NO)
    /// apoiada no contrapiso, mostrando a base dele, com o texto espelhado para baixo da linha. O ombro vai do cotovelo
    /// até o 3º clique (só a distância na horizontal da vista conta), mas nunca fica menor que o texto.
    /// </summary>
    private static void Place(Document document, ViewPlan view, FloorHit finish, FloorHit screed, XYZ bendPoint, XYZ shoulderPoint,
        SpotElevationSettings settings)
    {
        var right = view.RightDirection;
        var up = view.UpDirection;
        var origin = finish.TopPoint;
        var bend = new XYZ(bendPoint.X, bendPoint.Y, origin.Z);
        var along = (shoulderPoint - bend).DotProduct(right);
        var clicked = Math.Abs(along) / view.Scale;
        var side = clicked >= MinClickedPaper ? Math.Sign(along) : (bend - origin).DotProduct(right) >= 0 ? 1 : -1;
        var lowerOrigin = screed.TopPoint;
        var lowerShift = new XYZ(0, 0, lowerOrigin.Z - origin.Z);

        (SpotDimension Upper, SpotDimension Lower, Element? Type) Create(double shoulderPaper)
        {
            var end = bend + right * (side * shoulderPaper * view.Scale);
            var upper = document.Create.NewSpotElevation(view, finish.TopFace, origin, bend, end, origin, true);
            var lower = document.Create.NewSpotElevation(view, screed.TopFace, lowerOrigin, bend + lowerShift, end + lowerShift, lowerOrigin, true);

            SetDisplay(upper, DisplayTop);
            SetDisplay(lower, DisplayBottom);
            var type = document.GetElement(upper.GetTypeId());
            SetPrefix(upper, type, BuiltInParameter.SPOT_ELEV_IND_TOP, settings.UpperPrefix);
            SetPrefix(lower, type, BuiltInParameter.SPOT_ELEV_IND_BOTTOM, settings.LowerPrefix);
            document.Regenerate();
            return (upper, lower, type);
        }

        // O valor mostrado só existe depois de criar: cria com o ombro clicado, mede o texto e, se não couber, refaz
        // as duas cotas com o ombro do tamanho do texto.
        var first = Math.Max(clicked, ShoulderPaper);
        var (upper, lower, type) = Create(first);
        var shoulder = Shoulder(document, type, upper, lower);
        if (shoulder > first + 1e-9)
        {
            document.Delete(new List<ElementId> { upper.Id, lower.Id });
            (upper, lower, type) = Create(shoulder);
        }

        Log.Info($"Cota: ombro clicado com {clicked * 304.8:0.#} mm, usado {Math.Max(first, shoulder) * 304.8:0.#} mm " +
                 $"(mínimo para o texto {shoulder * 304.8:0.#} mm), para a {(side > 0 ? "direita" : "esquerda")}.");

        MirrorTextBelow(lower, bend + lowerShift, up, TextHeight(type) * view.Scale);

        var upperValue = upper.get_Parameter(BuiltInParameter.SPOT_ELEV_SINGLE_OR_UPPER_VALUE)?.AsDouble();
        var lowerValue = lower.get_Parameter(BuiltInParameter.SPOT_ELEV_SINGLE_OR_UPPER_VALUE)?.AsDouble();
        Log.Info($"Cota NA/NO {upper.Id}/{lower.Id} (tipo {type?.Name}): NA no topo de \"{finish.Slice.TypeName}\" ({finish.Floor.Id}), " +
                 $"NO na base de \"{screed.Slice.TypeName}\" ({screed.Floor.Id}); mostra {Cm(upperValue)} e {Cm(lowerValue)} cm, " +
                 $"diferença {Cm(upperValue - lowerValue)} cm (esperado {Cm(finish.Slice.Top - screed.Slice.Bottom)}). " +
                 $"Exibição: {Display(upper)} / {Display(lower)}.");
    }

    /// <summary>
    /// Altura do desenho das letras em relação ao tamanho de texto do tipo: parênteses e acentos passam da altura
    /// nominal, e sem essa sobra o topo do texto de baixo encosta no ombro.
    /// </summary>
    private const double GlyphHeight = 1.3;

    /// <summary>
    /// O texto da cota de baixo nasce no mesmo lugar do de cima, apoiado sobre o ombro. A posição do texto é a base
    /// dele, então desce a folga duas vezes mais a altura das letras: fica logo abaixo da linha, com a mesma folga.
    /// </summary>
    private static void MirrorTextBelow(SpotDimension spot, XYZ onShoulder, XYZ up, double textHeight)
    {
        if (!spot.IsTextPositionAdjustable())
        {
            Log.Warn($"Cota {spot.Id}: o texto não pode ser movido; NO fica sobre o NA.");
            return;
        }

        var text = spot.TextPosition;
        var above = (text - onShoulder).DotProduct(up);
        Log.Info($"Cota {spot.Id}: texto a {above * 30.48:0.##} cm do ombro (modelo).");
        if (above > 1e-6)
            spot.TextPosition = text - up * (2 * above + textHeight * GlyphHeight);
    }

    /// <summary>
    /// Ombro (no papel) que cabe o maior dos dois textos: largura do texto na fonte e no tamanho do tipo, mais o símbolo
    /// e a sobra antes da dobra. Nunca menor que o mínimo.
    /// </summary>
    private static double Shoulder(Document document, Element? type, SpotDimension upper, SpotDimension lower)
    {
        var upperText = SpotText(document, type, upper, BuiltInParameter.SPOT_ELEV_IND_TOP);
        var lowerText = SpotText(document, type, lower, BuiltInParameter.SPOT_ELEV_IND_BOTTOM);
        var width = Math.Max(TextWidth(upperText, type), TextWidth(lowerText, type));
        var shoulder = Math.Max(ShoulderPaper, SymbolToTextPaper + width + LeaderClearPaper);
        Log.Info($"Cota: textos \"{upperText}\" e \"{lowerText}\" com {width * 304.8:0.#} mm no papel " +
                 $"(fonte {type?.get_Parameter(BuiltInParameter.TEXT_FONT)?.AsString() ?? "?"}, {TextHeight(type) * 304.8:0.##} mm); " +
                 $"ombro mínimo de {shoulder * 304.8:0.#} mm.");
        return shoulder;
    }

    /// <summary>O texto que a cota mostra: prefixo, valor nas unidades do tipo, indicador e sufixo.</summary>
    private static string SpotText(Document document, Element? type, SpotDimension spot, BuiltInParameter indicator)
    {
        var value = spot.get_Parameter(BuiltInParameter.SPOT_ELEV_SINGLE_OR_UPPER_VALUE)?.AsDouble() ?? 0;
        var options = new FormatValueOptions();
        if (type is DimensionType dimensionType && dimensionType.GetUnitsFormatOptions() is { UseDefault: false } format)
            options.SetFormatOptions(format);

        var number = UnitFormatUtils.Format(document.GetUnits(), SpecTypeId.Length, value, false, options);
        var parts = new[]
        {
            spot.get_Parameter(BuiltInParameter.SPOT_ELEV_SINGLE_OR_UPPER_PREFIX)?.AsString(),
            number,
            type?.get_Parameter(indicator)?.AsString(),
            spot.get_Parameter(BuiltInParameter.SPOT_ELEV_SINGLE_OR_UPPER_SUFFIX)?.AsString(),
        };
        return string.Join(" ", parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));
    }

    /// <summary>
    /// Largura do texto no papel, medida na fonte do tipo (com negrito e fator de largura). O tamanho de texto do Revit
    /// é a altura das maiúsculas, não o corpo da fonte: o corpo é o tamanho dividido pela altura das maiúsculas da fonte.
    /// </summary>
    private static double TextWidth(string text, Element? type)
    {
        var font = type?.get_Parameter(BuiltInParameter.TEXT_FONT)?.AsString();
        var bold = type?.get_Parameter(BuiltInParameter.TEXT_STYLE_BOLD)?.AsInteger() == 1;
        var widthFactor = type?.get_Parameter(BuiltInParameter.TEXT_WIDTH_SCALE)?.AsDouble() is > 0 and var factor ? factor : 1.0;
        var typeface = new System.Windows.Media.Typeface(
            new System.Windows.Media.FontFamily(string.IsNullOrWhiteSpace(font) ? "Arial" : font),
            System.Windows.FontStyles.Normal,
            bold ? System.Windows.FontWeights.Bold : System.Windows.FontWeights.Normal,
            System.Windows.FontStretches.Normal);

        // Mede com 100 de corpo e escala para o corpo que dá a altura de maiúsculas do tipo.
        var measured = new System.Windows.Media.FormattedText(text, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
            typeface, 100, System.Windows.Media.Brushes.Black, 1.0);
        var capsHeight = typeface.CapsHeight is > 0.3 and < 1 ? typeface.CapsHeight : 0.716;
        return measured.WidthIncludingTrailingWhitespace / 100 * TextHeight(type) / capsHeight * widthFactor;
    }

    /// <summary>Altura do texto no modelo, pelo tamanho de texto do tipo da cota (2,5 mm se o tipo não disser).</summary>
    private static double TextHeight(Element? type) =>
        type?.get_Parameter(BuiltInParameter.TEXT_SIZE)?.AsDouble() is > 0 and var size ? size : 0.0025 / 0.3048;

    private static void SetDisplay(SpotDimension spot, int value)
    {
        if (spot.get_Parameter(BuiltInParameter.SPOT_ELEV_DISPLAY_ELEVATIONS) is { IsReadOnly: false } parameter)
            parameter.Set(value);
    }

    private static string Display(SpotDimension spot) =>
        spot.get_Parameter(BuiltInParameter.SPOT_ELEV_DISPLAY_ELEVATIONS)?.AsValueString() ?? "?";

    /// <summary>Usa o prefixo só se o tipo da cota não tiver o indicador próprio (para não aparecer duas vezes).</summary>
    private static void SetPrefix(SpotDimension spot, Element? type, BuiltInParameter indicator, string prefix)
    {
        if (string.IsNullOrEmpty(prefix) || !string.IsNullOrWhiteSpace(type?.get_Parameter(indicator)?.AsString()))
            return;

        spot.get_Parameter(BuiltInParameter.SPOT_ELEV_SINGLE_OR_UPPER_PREFIX)?.Set(prefix);
    }

    /// <summary>O clique do texto precisa de um plano de trabalho; a planta usa o do próprio nível.</summary>
    private static void EnsureWorkPlane(Document document, ViewPlan view)
    {
        if (view.SketchPlane is not null)
            return;

        using var transaction = new Transaction(document, "Bohrer: Plano de trabalho da planta");
        transaction.Start();
        view.SketchPlane = SketchPlane.Create(document, view.GenLevel.Id);
        transaction.Commit();
    }

    /// <summary>Por que não dá para pôr a cota NA/NO no ponto, com os pisos achados (para o aviso).</summary>
    private static string Problem(FloorStackResult stack, SpotElevationSettings settings, double levelZ)
    {
        var floors = stack.Stack
            .OrderByDescending(slice => slice.Top)
            .Select(slice => $"{slice.TypeName} (de {Signed(slice.Bottom - levelZ)} a {Signed(slice.Top - levelZ)} cm do nível)")
            .ToList();

        var reason = stack.Problem switch
        {
            FloorStackProblem.SingleFloor =>
                "não há dois pisos encostados um sobre o outro (se o contrapiso existe, ele pode estar oculto na vista)",
            FloorStackProblem.NoScreed =>
                $"nenhum piso tem no tipo as palavras do contrapiso ({string.Join(", ", settings.ScreedKeywords)})",
            _ =>
                $"nenhum piso em cima do contrapiso tem no tipo as palavras do revestimento ({string.Join(", ", settings.FinishKeywords)})",
        };

        Log.Info($"Cota de nível não criada ({stack.Problem}): {string.Join("; ", floors)}");
        return floors.Count == 0 ? reason : $"{reason}. Pisos no ponto: {string.Join("; ", floors)}";
    }

    private static string Cm(double? feet) => feet is { } value ? (value * 30.48).ToString("0.##", PtBr) : "?";

    private static string Signed(double feet) => (feet * 30.48).ToString("+0.#;-0.#;0", PtBr);
}
