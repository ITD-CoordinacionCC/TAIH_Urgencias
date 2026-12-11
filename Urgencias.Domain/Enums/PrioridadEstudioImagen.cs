namespace Urgencias.Domain.Enums;

/// <summary>
/// Prioridad de un estudio de Imagenología. Urgencias solo usa NORMAL o URGENTE
/// (Imagenología también acepta CRITICA, pero acordamos no usarla).
/// </summary>
public enum PrioridadEstudioImagen
{
    Normal = 1,
    Urgente = 2
}
