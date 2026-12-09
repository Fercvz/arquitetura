namespace Bohrer.Core.Storeys;

/// <summary>Motivo pelo qual o elemento foi atribuído a um pavimento.</summary>
public enum AssignmentReason
{
    /// <summary>O elemento cabe inteiro entre o pavimento e o pavimento de cima.</summary>
    Geometry,

    /// <summary>O elemento segue o nível ao qual está vinculado.</summary>
    Association,

    /// <summary>Sem vínculo: vale o pavimento onde está a base do elemento.</summary>
    Base,
}

/// <summary>Resultado da classificação de um elemento.</summary>
public sealed record StoreyAssignment(long ElementId, long StoreyId, AssignmentReason Reason);
