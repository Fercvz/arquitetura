namespace Bohrer.Core.Storeys;

/// <summary>Tolerâncias da regra geométrica. Valores em pés.</summary>
public sealed class StoreyClassifierOptions
{
    /// <summary>
    /// Para contar como "entre os pavimentos", o elemento precisa terminar pelo menos
    /// esta distância abaixo do pavimento de cima. Padrão: 10 cm.
    /// </summary>
    public double TopTolerance { get; init; } = LengthUnits.FromCentimeters(10);

    /// <summary>Folga aceita abaixo da cota do pavimento. Padrão: 1 cm.</summary>
    public double BottomTolerance { get; init; } = LengthUnits.FromCentimeters(1);

    /// <summary>
    /// Um nível marcado como pavimento até esta distância acima de outro pavimento é auxiliar dele (ex.: o nível da
    /// escada 2,5 cm acima do piso). Padrão: 10 cm, menos que a laje entre um forro e o piso de cima (que continuam
    /// separados).
    /// </summary>
    public double MergeDistance { get; init; } = LengthUnits.FromCentimeters(10);
}

/// <summary>Conversões entre centímetros e pés (unidade interna do Revit).</summary>
public static class LengthUnits
{
    private const double CentimetersPerFoot = 30.48;

    public static double FromCentimeters(double centimeters) => centimeters / CentimetersPerFoot;

    public static double ToCentimeters(double feet) => feet * CentimetersPerFoot;
}
