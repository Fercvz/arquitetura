namespace Bohrer.Core.Storeys;

/// <summary>Dados mínimos de um elemento para decidir a qual pavimento ele pertence.</summary>
/// <param name="Id">Id do elemento no Revit.</param>
/// <param name="MinZ">Cota mais baixa da caixa envolvente, em pés.</param>
/// <param name="MaxZ">Cota mais alta da caixa envolvente, em pés.</param>
/// <param name="AssociatedLevelId">Nível ao qual o elemento está vinculado, ou null se não houver.</param>
/// <param name="AssociationOnly">
/// Verdadeiro para categorias que seguem somente o vínculo e ignoram a posição
/// (ex.: lajes e vigas do pavimento de cima, que ficam fisicamente "entre" os níveis).
/// </param>
public sealed record ElementInfo(long Id, double MinZ, double MaxZ, long? AssociatedLevelId, bool AssociationOnly);
