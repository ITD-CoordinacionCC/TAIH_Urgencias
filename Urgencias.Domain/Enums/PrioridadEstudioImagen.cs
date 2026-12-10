namespace Urgencias.Domain.Enums;

/// <summary>
/// Prioridad de Imagenología: NORMAL, URGENTE o CRITICA.
/// Ojo: CRITICA no está en el catálogo común del hospital, solo en el de Imagenología.
/// </summary>
public enum PrioridadEstudioImagen
{
    Normal = 1,
    Urgente = 2,
    Critica = 3
}
