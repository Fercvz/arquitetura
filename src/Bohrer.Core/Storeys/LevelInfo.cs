namespace Bohrer.Core.Storeys;

/// <summary>
/// Nível do modelo. A elevação está em pés, no sistema de coordenadas interno do Revit
/// (o mesmo das caixas envolventes dos elementos).
/// </summary>
/// <param name="IsStorey">Verdadeiro quando o nível está marcado como "Pavimento da edificação".</param>
public sealed record LevelInfo(long Id, string Name, double Elevation, bool IsStorey);
