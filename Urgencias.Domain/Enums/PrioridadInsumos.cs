namespace Urgencias.Domain.Enums;

/// <summary>
/// Prioridad de una requisición a Almacén (CU21): NORMAL o URGENTE.
/// URGENTE: triage Rojo o Naranja, maniobras de estabilización o desabasto de un insumo crítico.
/// </summary>
public enum PrioridadInsumos
{
    Normal = 1,
    Urgente = 2
}
